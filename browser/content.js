(() => {
  if (window.top !== window) return;
  if (globalThis.untypoReady) return globalThis.untypoReady();
  const { origin } = location;
  const { createEditor, typedBoundary, codeWidth } = untypoEngine;
  const { safeField, apply, canUndo, reverse, review, preview } = untypoFields;
  const countKey = "counts:"+origin;
  let profile, latest = "none";
  let edit, undo, generation = 0, hintsEnabled = true, russian = false;
  let dismiss = () => {}, composing = false;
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
    const style = getComputedStyle(field);
    if (style.display === "none" || style.visibility === "hidden" ||
        style.opacity === "0" || style.contentVisibility === "hidden") return false;
    const mask = style.webkitTextSecurity;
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
    if (field.closest('pre,code,[role="code"],[hidden],[inert],[aria-hidden=true],[data-private],[data-sensitive],[aria-readonly=true],[aria-disabled=true],.CodeMirror,.monaco-editor,[data-lexical-editor],[data-slate-editor]') ||
        form?.querySelector('input[type=password], [autocomplete*="cc-"], [autocomplete*="one-time-code"]')) return null;
    const kind = field.isContentEditable ? "plain" : field.localName;
    if (!readable(field, kind)) return null;
    if (kind === "plain") return plainSnapshot(field);
    if (field.selectionStart == null || field.selectionStart !== field.selectionEnd) return null;
    return { field, text: field.value, caret: field.selectionStart, maxLength: field.maxLength };
  }

  // A single text node, optionally in one plain paragraph. Never flatten a
  // rich editor or treat just the current paragraph as the whole message.
  function messageSnapshot(field) {
    const state = snapshot(field);
    if (!state || !state.node) return state;
    if (field.childNodes.length !== 1 || state.parent.childNodes.length !== 1) return null;
    return state;
  }

  function replace(state, change, read = snapshot) {
    const { field, node } = state;
    const options = { bubbles: true, composed: true, data: change.text, inputType: "insertReplacementText" };
    if (!field.dispatchEvent(new InputEvent("beforeinput", { ...options, cancelable: true }))) return false;
    // A page can move focus or re-render the field during beforeinput.
    const fresh = read(field);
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

  function reviewMessage() {
    if (!edit || composing || !document.hasFocus() || !chrome.runtime?.id) return false;
    const state = messageSnapshot(document.activeElement);
    if (!state) { latest = "unsupported"; return false; }
    dismiss();
    const ticket = generation;
    const tr = (ru,en) => russian ? ru : en;
    const tooLong = state.text.length > 6000;
    const rows = tooLong ? [] : review(state.text,edit)
      .filter(row => declined.get(row.before.toLowerCase()) !== 2);
    latest = tooLong ? "tooLong" : rows.length ? "suggested" : "skipped";

    const host = document.createElement("div");
    host.style.cssText = "all:initial!important;position:fixed!important;top:0!important;left:0!important";
    const root = host.attachShadow({mode:"closed"});
    const sheet = new CSSStyleSheet();
    sheet.replaceSync(`
      dialog { color-scheme:dark; --line:#3e3e45; --muted:#bdbdc7; --accent:#95e5c5;
        position:fixed; inset:auto; margin:0; box-sizing:border-box; width:min(438px,100vw - 16px);
        max-height:calc(100vh - 16px); max-width:none; overflow:auto; overscroll-behavior:contain;
        background:#1b1b1f; color:#f6f6f8; border:1px solid #505058; border-radius:14px;
        padding:0; box-shadow:0 14px 44px #0006; font:14px/1.45 "Segoe UI",system-ui,sans-serif;
        text-align:left; overflow-wrap:anywhere; accent-color:var(--accent); }
      dialog::backdrop { background:#10101538 }
      header,footer,label { display:flex; align-items:center; gap:10px; padding:0 16px }
      header,footer { justify-content:space-between; flex-wrap:wrap; padding-block:12px }
      header { border-bottom:1px solid var(--line) }
      h2 { font-size:17px; margin:0; font-weight:600 }
      small,output { color:var(--muted); font-size:13px }
      section,p { overflow:auto; overscroll-behavior:contain; margin:0 }
      section { max-height:min(228px,34vh) }
      label { min-height:40px; cursor:pointer; padding-block:2px }
      label:hover,button:hover { background:#303036 }
      input { width:17px; height:17px; margin:0; flex:none; cursor:pointer }
      .all { border-bottom:1px solid var(--line); font-weight:600 }
      output { margin-left:auto; font-weight:400; font-variant-numeric:tabular-nums }
      del { color:#f1b9ae; text-decoration-color:#df9786 }
      strong { color:var(--accent); font-weight:600 }
      span { white-space:pre-wrap; min-width:0 }
      p { background:#131316; padding:12px 16px; max-height:min(120px,17vh); white-space:pre-wrap;
        border-block:1px solid var(--line); user-select:text; line-height:1.55 }
      footer { justify-content:flex-end }
      button { cursor:pointer; font:inherit; font-weight:600; color:inherit; background:transparent;
        border:1px solid #55555f; border-radius:8px; padding:8px 14px; min-height:38px }
      .primary { color:#151518; background:#f2f2f5; border-color:transparent }
      .primary:hover { background:white }
      button:active { filter:brightness(.86) }
      button:disabled { pointer-events:none; opacity:.5 }
      :focus-visible { outline:2px solid var(--accent); outline-offset:3px }
      p:focus-visible { outline-offset:-3px }
      @media (max-height:420px) { section { max-height:max(52px,100vh - 264px) } }
      @media (pointer:coarse) { button { min-height:44px } }
    `);
    root.adoptedStyleSheets = [sheet];
    function add(parent,tag,text) {
      const el = document.createElement(tag);
      if (text != null) el.textContent = text;
      parent.append(el);
      return el;
    }
    const dialog = add(root,"dialog");
    dialog.lang = russian ? "ru" : "en";
    dialog.dir = "ltr";
    dialog.setAttribute("aria-labelledby","title");
    const header = add(dialog,"header");
    add(header,"h2",tr("Проверка сообщения","Message review")).id = "title";
    add(header,"small","untypo");
    const choices = [];
    function checkbox(label) {
      const box = add(label,"input");
      box.type = "checkbox";
      box.checked = true;
      return box;
    }
    let all, count;
    if (rows.length) {
      const label = add(dialog,"label");
      label.className = "all";
      all = checkbox(label);
      add(label,"span",tr("Выбрать все","Select all"));
      count = add(label,"output");
      const list = add(dialog,"section");
      for (const row of rows) {
        const option = add(list,"label");
        const box = checkbox(option);
        choices.push(box);
        const pair = add(option,"span");
        add(pair,"del",row.before);
        pair.append("  →  ");
        add(pair,"strong",row.after);
      }
    }
    const result = add(dialog,"p");
    result.setAttribute("role","region");
    result.setAttribute("aria-label",tr("Итоговый текст","Preview"));
    const footer = add(dialog,"footer");
    const cancel = add(footer,"button",rows.length ? tr("Отмена","Cancel") : tr("Закрыть","Close"));
    const selected = () => rows.filter((_,i) => choices[i].checked);
    if (rows.length) {
      const confirm = add(footer,"button",tr("Применить","Apply"));
      confirm.className = "primary";
      function refresh() {
        const active = selected();
        const text = preview(state.text,active);
        const overflow = state.maxLength >= 0 && text.length > state.maxLength;
        all.checked = active.length === rows.length;
        all.indeterminate = !all.checked && !!active.length;
        count.textContent = overflow ? tr("Текст слишком длинный","Text too long") :
          tr("Выбрано ","Selected ") + active.length + " / " + rows.length;
        result.textContent = text;
        confirm.disabled = overflow || !active.length;
      }
      // Keep panel input events out of the page's own correction listener.
      dialog.addEventListener("input",event => {
        event.stopPropagation();
        if (event.target === all) for (const box of choices) box.checked = all.checked;
        refresh();
      });
      refresh();
      confirm.onclick = event => {
        if (!event.isTrusted || confirm.disabled || !host.isConnected) return;
        const text = preview(state.text,selected());
        // Closing a native dialog may restore the old selection automatically.
        const moved = !state.node && (state.field.selectionStart !== state.caret ||
          state.field.selectionEnd !== state.caret);
        hide();
        const now = messageSnapshot(state.field);
        if (moved || !edit || !chrome.runtime?.id || ticket !== generation || !document.hasFocus() ||
            !now || now.text !== state.text || now.caret !== state.caret || now.node !== state.node || now.parent !== state.parent ||
            now.maxLength !== state.maxLength || (now.maxLength >= 0 && text.length > now.maxLength)) {
          latest = "changed";
          return;
        }
        undo = null;
        latest = replace(now,{start:0,end:now.text.length,text,caret:text.length},messageSnapshot)
          ? "reviewed" : "changed";
      };
    } else {
      result.textContent = tooLong ? tr("Можно проверить до 6 000 символов за раз.","Review up to 6,000 characters at a time.") :
        tr("Нет предложений для этого текста.","No suggestions for this text.");
    }
    function hide() {
      if (dismiss !== hide) return;
      dismiss = () => {};
      window.removeEventListener("pagehide",hide);
      window.removeEventListener("resize",position);
      dialog.close();
      host.remove();
    }
    function position() {
      const anchor = state.field.getBoundingClientRect();
      const box = dialog.getBoundingClientRect();
      const top = anchor.bottom + box.height + 16 <= innerHeight ? anchor.bottom + 8 :
        anchor.top >= box.height + 16 ? anchor.top - box.height - 8 : (innerHeight - box.height) / 2;
      dialog.style.left = Math.max(8, Math.min(innerWidth - box.width - 8,anchor.left))+"px";
      dialog.style.top = Math.max(8,top)+"px";
    }
    dismiss = hide;
    cancel.onclick = hide;
    dialog.addEventListener("keydown",event => {
      // Chromium otherwise sends Shift+Tab on the first checkbox to the address bar.
      if (event.key !== "Tab" || event.altKey || event.ctrlKey || event.metaKey) return;
      const first = all || cancel;
      const last = footer.lastChild.disabled ? cancel : footer.lastChild;
      if (event.target === (event.shiftKey ? first : last)) {
        event.preventDefault();
        (event.shiftKey ? last : first).focus();
      }
    });
    dialog.addEventListener("cancel",hide);
    window.addEventListener("pagehide",hide);
    window.addEventListener("resize",position);
    document.documentElement.append(host);
    dialog.showModal();
    position();
    return true;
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
    if (sender.id !== chrome.runtime.id || !["undo", "status","review"].includes(action)) return;
    if (action === "review") { reply(reviewMessage()); return; }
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
    composing = false;
    claim(event.target);
    if (undo && undo.field !== event.target) undo = null;
  }

  function onComposition(event) {
    if (event.isTrusted) composing = event.type === "compositionstart";
  }

  async function configure() {
    dismiss();
    const request = ++generation;
    edit = undo = profile = null;
    release();
    document.removeEventListener("focusout", release);
    document.removeEventListener("input", onInput);
    document.removeEventListener("focusin", onFocus);
    document.removeEventListener("compositionstart",onComposition);
    document.removeEventListener("compositionend",onComposition);
    composing = false;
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
    document.addEventListener("compositionstart",onComposition);
    document.addEventListener("compositionend",onComposition);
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
