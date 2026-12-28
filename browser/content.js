(() => {
  if (window.top !== window) return;
  if (globalThis.untypoReady) return globalThis.untypoReady();
  const { origin } = location;
  const { createEditor, typedBoundary, codeWidth } = untypoEngine;
  const { safeField, apply, canUndo, reverse } = untypoFields;
  const countKey = "counts:"+origin;
  let profile, latest = "none";
  let edit, undo, generation = 0, hintsEnabled = true, russian = false;
  let dismiss = () => {};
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
    const pm = field.closest(".ProseMirror");
    // Admit only a focused editable root. plainSnapshot still requires plain
    // text/paragraphs, rejecting marks, nested editors, code and embedded objects.
    if (pm && (pm !== field || !field.isContentEditable ||
        field.getAttribute("contenteditable") !== "true")) return null;
    if (field.closest('pre,code,[role="code"],[data-private],[data-sensitive],[aria-readonly=true],[aria-disabled=true],.CodeMirror,.monaco-editor,[data-lexical-editor],[data-slate-editor]') ||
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

  function caretBox(state, root) {
    const {field, node, caret, text} = state;
    const rect = field.getBoundingClientRect();
    if (node) {
      const range = document.createRange();
      range.setStart(node, caret);
      range.collapse(true);
      const anchor = range.getBoundingClientRect();
      if (anchor.height) return anchor;
      return rect;
    }
    // Temporary mirror inside the closed shadow root. It is gone before paint.
    const mirror = document.createElement("div"), style = getComputedStyle(field);
    mirror.style.cssText = "position:fixed;visibility:hidden;pointer-events:none;box-sizing:border-box;left:0;top:0;";
    for (const name of ["font","lineHeight","letterSpacing","padding","wordSpacing","tabSize","textIndent","direction","textAlign","textTransform"])
      mirror.style[name] = style[name];
    mirror.style.width = field.clientWidth + "px";
    mirror.style.whiteSpace = field.localName === "input" || field.wrap === "off" ? "pre" : "pre-wrap";
    mirror.style.overflowWrap = "break-word";
    const marker = document.createElement("span");
    marker.textContent = "\u200b";
    mirror.append(text.slice(0,caret),marker, text.slice(caret));
    root.append(mirror);
    const mark = marker.getBoundingClientRect();
    mirror.remove();
    const x = rect.left + field.clientLeft + mark.left - field.scrollLeft;
    const y = field.localName === "input" ? rect.top + (rect.height - mark.height)/2 :
      rect.top + field.clientTop + mark.top - field.scrollTop;
    return {left:x,top:y,bottom:y+mark.height};
  }

  // No field contents are persisted. Save only the single explicitly accepted word.
  async function exclude(word) {
    const ticket = generation;
    const current = (await chrome.storage.local.get(origin))[origin];
    if (!edit || ticket !== generation || !current || !/^[a-zа-яё]{1,40}$/iu.test(word)) return;
    const ignored = ((current.ignored || "") + " " + word).trim();
    if (ignored.length <= 2500) await chrome.storage.local.set({[origin]:{...current,ignored}});
  }

  function restore(state) {
    dismiss();
    const saved = undo;
    undo = null;
    const restored = reverse(state,saved,change => replace(state,change));
    if (restored && saved.before.length <= 64 && !saved.before.startsWith("/")) {
      const word = saved.before.toLowerCase();
      if (declined.size >= 128 && !declined.has(word)) declined.clear();
      declined.set(word, (declined.get(word) || 0) + 1);
      if (declined.get(word) === 2 && hintsEnabled && /^[a-zа-яё]{1,40}$/iu.test(word)) {
        const fresh = snapshot(state.field);
        if (fresh) suggest(fresh,saved,"exception");
      }
    }
    if (restored) latest="undone";
    return restored;
  }

  function receipt(saved) {
    if (!document.documentElement || !hintsEnabled || !saved || !/^[a-zа-яё]{1,40}$/iu.test(saved.before) ||
        !/^[a-zа-яё ]{1,40}$/iu.test(saved.after)) return;
    // Avoid flashing feedback while the next word is already being typed.
    const timer = setTimeout(() => {
      if (!edit || saved !== undo) return;
      const now = snapshot(saved.field);
      if (canUndo(now,saved)) suggest(now,saved,"undo");
    },270);
    dismiss = () => clearTimeout(timer);
  }

  function suggest(state, change, action = "accept") {
    if (!document.documentElement || !document.hasFocus() || state.text.length > 12000) return;
    const host = document.createElement("div");
    host.style.cssText = "all:initial!important;position:fixed!important;z-index:2147483647!important;visibility:hidden!important;left:0!important;top:0!important";
    const root = host.attachShadow({mode:"closed"});
    const wrap = document.createElement("div"), applyBtn = document.createElement("button"),
      close = document.createElement("button"), badge = document.createElement("kbd");
    wrap.style.cssText = "display:flex;align-items:center;gap:10px;box-sizing:border-box;max-width:min(440px,calc(100vw - 16px));padding:7px 10px 7px 15px;background:#1e1e22;color:#f7f7fa;border:1px solid #494950;border-radius:11px;box-shadow:0 6px 22px #0003;font:14px/1.4 Segoe UI,system-ui,sans-serif;color-scheme:dark";
    wrap.setAttribute("role","status");
    applyBtn.textContent = action === "undo" ? change.before + " → " + change.after :
      action === "exception" ? change.before : change.after;
    close.textContent = "×";
    badge.textContent = action === "undo" ? (russian ? "Отменить" : "Undo") :
      action === "exception" ? (russian ? "В исключения" : "Always keep") : "Tab";
    badge.style.cssText = "padding:2px 7px;border:1px solid #56565d;border-radius:5px;color:#d9d9de;font:12px Segoe UI,sans-serif;cursor:pointer";
    for (const btn of [applyBtn,close]) {
      btn.type = "button";
      btn.tabIndex = -1;
      btn.style.cssText = "background:none;color:inherit;border:0;cursor:pointer;font:600 15px/1.4 Segoe UI,system-ui,sans-serif;padding:5px 1px;overflow-wrap:anywhere;text-align:left";
    }
    close.setAttribute("aria-label",russian ? "Закрыть (Esc)" : "Close (Esc)");
    close.style.cssText += ";font:20px/1 Segoe UI;color:#b8b8c2;padding:4px;flex:none";
    wrap.append(applyBtn,badge,close);
    root.append(wrap);
    document.documentElement.append(host);
    const anchor = caretBox(state, root), size = wrap.getBoundingClientRect();
    const left = Math.min(innerWidth-size.width-8, Math.max(8,anchor.left-15));
    const top = anchor.bottom+size.height+12 < innerHeight ? anchor.bottom+6 : anchor.top-size.height-6;
    if (top < 0 || top+size.height > innerHeight || left < 0) { host.remove(); return; }
    host.style.setProperty("left",left+"px","important");
    host.style.setProperty("top",top+"px","important");
    host.style.setProperty("visibility","visible","important");
    const controller = new AbortController(), signal = controller.signal;
    const timer = setTimeout(hide,action === "undo" ? 3000 : 15000);
    function hide() {
      clearTimeout(timer);
      controller.abort();
      host.remove();
      if (dismiss === hide) dismiss = () => {};
    }
    dismiss = hide;
    function valid() {
      const now = snapshot(state.field);
      return edit && host.isConnected && now && now.node === state.node && now.parent === state.parent &&
        now.text === state.text && now.caret === state.caret && now.previousWidth === state.previousWidth &&
        now.maxLength === state.maxLength && document.hasFocus();
    }
    function accept() {
      const current = valid();
      hide();
      if (!current) return;
      if (action === "undo" && undo === change) restore(state);
      else if (action === "exception") exclude(change.before).catch(() => {});
      else if (action === "accept") {
        undo = apply(state,change,patch => replace(state,patch));
        latest = undo ? "corrected" : "changed";
        if (profile && undo && canUndo(snapshot(state.field),undo)) {
          const code = untypoProfile.classify(change.before,change.after);
          if (code) chrome.runtime.sendMessage({type:"learn",code}).catch(()=>{});
        }
      }
    }
    wrap.addEventListener("mousedown", e => e.preventDefault());
    wrap.addEventListener("click", e => {
      if (!e.isTrusted) return;
      if (e.target === close) hide(); else accept();
    });
    state.field.addEventListener("keydown", e => {
      if (!e.isTrusted) return;
      // An undo receipt or permanent choice must never consume Tab.
      if (action !== "accept") return hide();
      if (e.isComposing || e.altKey || e.ctrlKey || e.metaKey || e.shiftKey ||
        !["Tab","Escape"].includes(e.key) || !valid()) return hide();
      e.preventDefault();
      e.stopImmediatePropagation();
      if (e.key === "Tab") accept(); else hide();
    }, {capture:true,signal});
    for (const type of ["blur","compositionstart","pointerdown"])
      state.field.addEventListener(type, hide, {signal});
    for (const type of ["blur","resize","scroll","pagehide"])
      window.addEventListener(type,hide,{capture:true,signal});
    document.addEventListener("selectionchange", () => { if (!valid()) hide(); }, {signal});
  }

  function onInput(e) {
    dismiss();
    if (e.isTrusted) claim(e.target);
    const last = undo;
    undo = null;
    if (!chrome.runtime?.id || !edit || !supported(e.target)) return;
    if (last && last.field === e.target && e.isTrusted && !e.isComposing &&
        e.inputType === "insertText" && e.data?.length === 1 && (last.tail || 0) < 48) {
      const current = snapshot(e.target), next = {...last,tail:(last.tail || 0)+1};
      if (canUndo(current,next) && current.text[current.caret-1] === e.data) undo = next;
    }
    if (!typedBoundary(e)) return;
    const state = snapshot(e.target);
    if (!state) { latest = "unsupported"; return; }
    latest = "skipped";
    const change = edit(state.text, state.caret, state.previousWidth);
    if (change && declined.get(change.before.toLowerCase()) !== 2) {
      undo = apply(state, change, patch => replace(state, patch));
      latest = undo ? "corrected" : "changed";
      receipt(undo);
      return;
    }
    if (change || ![" ","\u00a0",".","!","?",","].includes(e.data)) return;
    const hint = edit.hint(state.text,state.caret,state.previousWidth);
    if (hint && declined.get(hint.before.toLowerCase()) !== 2 &&
        (state.maxLength < 0 || state.text.length + hint.after.length - hint.before.length <= state.maxLength))
      {
        latest = hintsEnabled ? "suggested" : "hidden";
        suggest(state,hint);
      }
  }

  chrome.runtime.onMessage.addListener((action, sender, reply) => {
    if (sender.id !== chrome.runtime.id || !["undo", "status"].includes(action)) return;
    const state = undo ? snapshot(undo.field) : null;
    if (action === "status") {
      reply({ origin, latest, active: !!edit, canUndo: canUndo(state, undo) });
      return;
    }
    reply(restore(state));
  });

  // The Windows adapter reads this class via UI Automation. No site,
  // origin, message or identifier needs to be shared between processes.
  const marker = "untypo-extension-active";
  let owner;
  function release() {
    owner?.classList?.remove(marker);
    owner = null;
  }
  function claim(field) {
    if (field !== owner) release();
    if (!edit || !chrome.runtime?.id || !supported(field) || !field.isConnected) return;
    owner = field;
    if (!owner.classList?.contains?.(marker)) owner.classList?.add(marker);
  }
  function onFocus(event) {
    claim(event.target);
    if (undo && undo.field !== event.target) undo = null;
  }

  async function configure() {
    dismiss();
    const request = ++generation;
    edit = undo = profile = null;
    release();
    document.removeEventListener("focusout", release);
    document.removeEventListener("input", onInput);
    document.removeEventListener("focusin", onFocus);
    const settings = (await chrome.storage.local.get(origin))[origin];
    if (!settings) return;
    const dictionary = await chrome.runtime.sendMessage("dictionary");
    if (!dictionary || request !== generation) return;
    hintsEnabled = settings.hints !== false;
    russian = (settings.language || chrome.i18n?.getUILanguage?.() || "en").startsWith("ru");
    const protectedTerms = settings.topics
      ? untypoTopics.words(dictionary.topics,settings.topics,settings.customTopic) : [];
    const counts = settings.learn ? (await chrome.storage.local.get(countKey))[countKey] : null;
    if (request !== generation) return;
    profile = settings.learn ? untypoProfile.create(counts) : null;
    edit = createEditor(dictionary, {...settings, protectedTerms, profile});
    document.addEventListener("input", onInput);
    document.addEventListener("focusin", onFocus);
    document.addEventListener("focusout", release);
    claim(document.activeElement);
  }

  globalThis.untypoReady = () => edit ? undefined : configure().catch(() => {});
  chrome.storage.onChanged.addListener((changes, area) => {
    if (area !== "local") return;
    if (profile && changes[countKey]) profile.reload(changes[countKey].newValue);
    if (!changes[origin]) return;
    if (!changes[origin].newValue) declined.clear();
    configure().catch(() => {});
  });
  return configure().catch(() => {});
})();
