(() => {
  // Keep this decision independent of field contents.
  function safeField({ kind, type, privateContext, masked, autocomplete, inputMode, metadata }) {
    if (privateContext || masked || !["input", "textarea", "plain"].includes(kind)) return false;
    if (kind === "input" && type !== "text" && type !== "search") return false;
    if (inputMode && !/^(text|search)$/i.test(inputMode)) return false;
    if (autocomplete && !/^(on|off)$/i.test(autocomplete)) return false;
    return !/pass(word|wd|code)?|credentials?|secret|token|api[ _-]?key|recovery|seed|mnemonic|private[ _-]?key|otp|two[ _-]?factor|2fa|verification|security|credit|debit|card|cc[ _-]|сvv|cv[cv]|csc|iban|pin\b|pin[ _-]?code|login|username|email|парол|секрет|ключ|код|сч[её]т|карт[ауы]|почт|логин|токен/i.test(metadata);
  }

  function apply(state, edit, write) {
    const { field, text, caret, maxLength } = state;
    const { start, before, after } = edit;
    const end = start + before.length;
    const delta = after.length - before.length;
    const length = text.length + delta;
    if (start < 0 || end !== caret - 1 || text.slice(start, end) !== before) return null;
    if (maxLength >= 0 && length > maxLength) return null;
    if (write({ start, end, text: after, caret: caret + delta }) === false) return null;
    // Hold just the replacement and separator until the next edit.
    return { field, node: state.node, parent: state.parent, previousWidth: state.previousWidth,
      start, before, after, separator: text[end], length, caret: caret + delta };
  }

  function canUndo(state, undo) {
    if (!undo || !state || state.field !== undo.field || state.caret !== undo.caret + (undo.tail || 0) ||
        state.node !== undo.node || state.parent !== undo.parent || state.previousWidth !== undo.previousWidth) return false;
    return state.text.length === undo.length + (undo.tail || 0) &&
      state.text.slice(undo.start, undo.caret) === undo.after + undo.separator;
  }

  function reverse(state, undo, write) {
    if (!canUndo(state, undo)) return false;
    const delta = undo.before.length - undo.after.length;
    if (state.maxLength >= 0 && state.text.length + delta > state.maxLength) return false;
    return write({ start:undo.start, end:undo.start + undo.after.length,
      text:undo.before, caret:state.caret + delta }) !== false;
  }

  function review(text, edit) {
    // Give the final word a boundary. Keep the original context for code fences,
    // URLs, exceptions and phrase rules. Never expand a slash command in bulk.
    const source = text + " ";
    const rows = [];
    let next = 0;
    for (const word of text.matchAll(/\S+/gu)) {
      const token = word[0];
      if (/[/\\@#_=`]|[.:][\p{L}\p{N}]/u.test(token)) continue;
      const end = word.index + token.length;
      const plainEnd = end - (token.match(/[.,!?;:…)"»”\]}]+$/u)?.[0].length || 0);
      if (plainEnd === word.index) continue;
      let change = edit(source, end + 1) ||
        (plainEnd < end && edit(source, plainEnd + 1)) ||
        edit.hint(source, plainEnd + 1);
      if (!change && token.includes(",")) {
        const before = source.slice(word.index,plainEnd);
        const pair = /^([a-zа-яё]{1,40}),([a-zа-яё]{1,40})$/iu.exec(before);
        if (pair && edit.proseComma(source,word.index,pair[1],pair[2])) {
          // A virtual gap preserves every original offset, even after a growing replacement.
          const comma = word.index + pair[1].length;
          const scan = source.slice(0,comma) + " " + source.slice(comma+1);
          const left = edit(scan,comma+1), right = edit(scan,plainEnd+1);
          const first = left?.start === word.index ? left.after : pair[1];
          const second = right?.start === comma+1 ? right.after : pair[2];
          change = {start:word.index,before,after:first+", "+second};
        }
      }
      if (!change || change.start < next || change.before.startsWith("/") ||
          change.before === change.after) continue;
      rows.push(change);
      next = change.start + change.before.length;
    }
    return rows;
  }

  function preview(text, rows) {
    let result = "", start = 0;
    for (const row of rows) {
      result += text.slice(start,row.start) + row.after;
      start = row.start + row.before.length;
    }
    return result + text.slice(start);
  }

  const api = { safeField, apply, canUndo, reverse, review, preview };
  if (typeof module !== "undefined" && module.exports) module.exports = api;
  else globalThis.untypoFields = api;
})();
