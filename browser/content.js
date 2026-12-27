(() => {
  if (window.top !== window) return;
  if (globalThis.untypoReady) return globalThis.untypoReady();
  const { origin } = location;
  const { createEditor, typedBoundary, codeWidth } = untypoEngine;
  const { safeField, apply, canUndo, reverse } = untypoFields;
  let edit, undo, generation = 0;
  // Only explicit undos contribute. Keep words in this document, never in site storage.
  const declined = new Map();

  function supported(field) {
    return field?.isContentEditable || field?.localName === "textarea" ||
      (field?.localName === "input" && (field.type === "text" || field.type === "search"));
  }

  function readable(field, kind) {
    if (field.getAttribute("role") === "code" || field.getAttribute("data-private") != null ||
        field.getAttribute("data-sensitive") != null || field.getAttribute("aria-readonly") === "true" ||
        field.getAttribute("aria-disabled") === "true") return false;
    const linked = field.getAttribute("aria-labelledby")?.trim().split(/\s+/) || [];
    const metadata = ["id", "name", "placeholder", "title", "aria-label", "data-testid"]
      .map(key => field.getAttribute(key)).join(" ") + " " +
      Array.from(field.labels || [], label => label.textContent).join(" ") + " " +
      linked.map(id => document.getElementById(id)?.textContent).join(" ");
    const mask = getComputedStyle(field).webkitTextSecurity;
    return safeField({ kind, type: field.type, masked: mask && mask !== "none",
      autocomplete: field.getAttribute("autocomplete"), inputMode: field.inputMode, metadata });
  }

  // Accept a single layer of browser-created lines. Never serialize the host,
  // split a token across text nodes or write to a sibling paragraph.
  function plainSnapshot(field) {
    const selection = window.getSelection();
    const node = selection?.anchorNode;
    if (!selection?.isCollapsed || selection.rangeCount !== 1 || node?.nodeType !== Node.TEXT_NODE) return null;
    const previous = [];
    let found = false;
    function inspect(parent) {
      let adjacent = false;
      for (const child of parent.childNodes) {
        if (child.nodeType === Node.TEXT_NODE) {
          if (adjacent) return false;
          if (child === node) found = true;
          else if (!found) previous.push(child);
          adjacent = true;
          continue;
        }
        adjacent = false;
        if (child.localName === "br") continue;
        if (parent !== field || !["div", "p"].includes(child.localName) ||
            child.hasAttribute("contenteditable") || !readable(child, "plain") || !inspect(child)) return false;
      }
      return true;
    }
    if (!inspect(field) || !found) return null;
    const previousWidth = previous.reduce((width, line) => codeWidth(line.data, width), 0);
    return { field, node, parent: node.parentElement, previousWidth,
      text: node.data, caret: selection.anchorOffset, maxLength: -1 };
  }

  function snapshot(field) {
    if (!supported(field) || !field.isConnected || field !== document.activeElement || field.disabled || field.readOnly) return null;
    const form = field.form || field.closest("form");
    if (field.closest('pre,code,[role="code"],[data-private],[data-sensitive],[aria-readonly=true],[aria-disabled=true],.CodeMirror,.monaco-editor,.ProseMirror,[data-lexical-editor],[data-slate-editor]') ||
        form?.querySelector('input[type=password], [autocomplete*="cc-"], [autocomplete*="one-time-code"]')) return null;
    const kind = field.isContentEditable ? "plain" : field.localName;
    if (!readable(field, kind)) return null;
    if (kind === "plain") return plainSnapshot(field);
    if (field.selectionStart == null || field.selectionStart !== field.selectionEnd) return null;
    return { field, text: field.value, caret: field.selectionStart, maxLength: field.maxLength };
  }

  function replace(state, change) {
    const { field, node } = state;
    const options = { bubbles: true, composed: true, data: change.text, inputType: "insertReplacementText" };
    if (!field.dispatchEvent(new InputEvent("beforeinput", { ...options, cancelable: true }))) return false;
    // A page can move focus or re-render the field during beforeinput.
    const fresh = snapshot(field);
    if (!fresh || fresh.text !== state.text || fresh.caret !== state.caret ||
        fresh.maxLength !== state.maxLength || fresh.node !== node || fresh.parent !== state.parent ||
        fresh.previousWidth !== state.previousWidth) return false;
    if (node) {
      node.replaceData(change.start, change.end - change.start, change.text);
      window.getSelection().collapse(node, change.caret);
    } else {
      field.setRangeText(change.text, change.start, change.end, "preserve");
      field.setSelectionRange(change.caret, change.caret);
    }
    field.dispatchEvent(new InputEvent("input", options));
    return true;
  }

  function onInput(e) {
    undo = null;
    if (!chrome.runtime?.id || !edit || !supported(e.target) || !typedBoundary(e)) return;
    const state = snapshot(e.target);
    if (!state) return;
    const change = edit(state.text, state.caret, state.previousWidth);
    if (change && declined.get(change.before.toLowerCase()) !== 2)
      undo = apply(state, change, patch => replace(state, patch));
  }

  chrome.runtime.onMessage.addListener((action, sender, reply) => {
    if (sender.id !== chrome.runtime.id || !["undo", "status"].includes(action)) return;
    const state = undo ? snapshot(undo.field) : null;
    if (action === "status") {
      reply({ origin, active: !!edit, canUndo: canUndo(state, undo) });
      return;
    }
    const saved = undo;
    undo = null;
    const restored = reverse(state, saved, change => replace(state, change));
    if (restored && saved.before.length <= 64 && !saved.before.startsWith("/")) {
      const word = saved.before.toLowerCase();
      declined.set(word, (declined.get(word) || 0) + 1);
    }
    reply(restored);
  });

  function onFocus(event) {
    if (undo && undo.field !== event.target) undo = null;
  }

  async function configure() {
    const request = ++generation;
    edit = undo = null;
    document.removeEventListener("input", onInput);
    document.removeEventListener("focusin", onFocus);
    const settings = (await chrome.storage.local.get(origin))[origin];
    if (!settings) return;
    const dictionary = await chrome.runtime.sendMessage("dictionary");
    if (!dictionary || request !== generation) return;
    edit = createEditor(dictionary, settings);
    document.addEventListener("input", onInput);
    document.addEventListener("focusin", onFocus);
  }

  globalThis.untypoReady = () => edit ? undefined : configure().catch(() => {});
  chrome.storage.onChanged.addListener((changes, area) => {
    if (area !== "local" || !changes[origin]) return;
    if (!changes[origin].newValue) declined.clear();
    configure().catch(() => {});
  });
  return configure().catch(() => {});
})();
