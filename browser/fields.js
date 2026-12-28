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

  const api = { safeField, apply, canUndo, reverse };
  if (typeof module !== "undefined" && module.exports) module.exports = api;
  else globalThis.untypoFields = api;
})();
