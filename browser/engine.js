(() => {
  const en = "`qwertyuiop[]asdfghjkl;'zxcvbnm,.~QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>";
  const ru = "ёйцукенгшщзхъфывапролджэячсмитьбюЁЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ";
  const opening = new Set(Array.from('([{«„“"—'));
  const closing = new Set(Array.from('.,!?;:…)]}»”"'));
  const boundary = /^[\s.,!?;:…)\]}»”"]$/u;
  const tokenChar = /^[\p{L}\p{N}_-]$/u;
  const letter = /^\p{L}$/u;
  const lu = /^\p{Lu}$/u;
  const ll = /^\p{Ll}$/u;
  const layoutPunct = new Set(Array.from("`,.;[]'"));

  const isWs = ch => typeof ch === "string" && ch !== "" && /\s/u.test(ch);

  function switchLayout(text) {
    let out = "";
    for (const ch of text) {
      const i = en.indexOf(ch);
      const j = i < 0 ? ru.indexOf(ch) : -1;
      out += i >= 0 ? ru[i] : j >= 0 ? en[j] : ch;
    }
    return out;
  }

  function canStart(text, start) {
    return start === 0 || isWs(text[start - 1]) || opening.has(text[start - 1]);
  }

  function typedBoundary(e) {
    return e.isTrusted && e.inputType === "insertText" && !e.isComposing &&
      typeof e.data === "string" && boundary.test(e.data);
  }

  function siteInfo(url) {
    try {
      const { protocol, hostname, origin } = new URL(url);
      if (protocol !== "https:" && protocol !== "http:") return null;
      const pattern = protocol + "//" + hostname + "/*";
      return { origin, pattern, id: "site-" + btoa(pattern).replaceAll("/", "_").replaceAll("+", "-").replaceAll("=", "") };
    } catch {
      return null;
    }
  }

  function parseSnippets(source) {
    const snippets = new Map();
    for (const line of source.split(/\r?\n/)) {
      if (!line.trim()) continue;
      const match = line.trim().match(/^(\/[\p{L}0-9_-]{1,50}|[\p{L}]{1,40})\s*=\s*(.+)$/u);
      const value = match ? match[2].trim() : "";
      if (!match || !value || value.length > 2000) throw new Error("Введите слово=замена или /команда=текст.");
      if (snippets.has(match[1].toLowerCase())) throw new Error("Повторяется замена " + match[1]);
      snippets.set(match[1].toLowerCase(), value);
    }
    return snippets;
  }

  function escaped(text, index) {
    let backslashes = 0;
    for (let i = index - 1; i >= 0 && text[i] === "\\"; i--) backslashes++;
    return backslashes % 2 === 1;
  }

  // Mirrors Untypo.Rules.CorrectionEngine.CodeWidth.
  function codeWidth(text, width = 0) {
    for (const run of text.matchAll(/`+/g)) {
      if (!width && escaped(text, run.index)) continue;
      if (!width) width = run[0].length;
      else if (run[0].length === width || (width >= 3 && run[0].length > width)) width = 0;
    }
    return width;
  }

  function protectedContext(text, start, previousWidth) {
    const prefix = text.slice(0, start);
    if (/\S[«“„"]$/u.test(prefix)) return true;
    const tag = prefix.lastIndexOf("<");
    if (tag > prefix.lastIndexOf(">") && /^<\/?[a-z!?]/i.test(prefix.slice(tag))) return true;
    return codeWidth(prefix, previousWidth) !== 0;
  }

  function withCase(start, before, after) {
    if (before === before.toUpperCase()) after = after.toUpperCase();
    else if (lu.test(before[0]) && before.slice(1) === before.slice(1).toLowerCase())
      after = after[0].toUpperCase() + after.slice(1);
    else if (before !== before.toLowerCase()) return null;
    return { start, before, after };
  }

  function createEditor(rules, settings = {}) {
    const layoutEnabled = settings.layout !== false;
    const typos = new Map(Object.entries(rules.typos));
    const known = new Set([...(rules.layout || []), ...typos.values()]);
    const phraseEnds = new Set([...typos.keys()].filter(k => k.includes(" ")).map(k => k.slice(k.lastIndexOf(" ") + 1)));
    const wrongLayout = new Map();
    for (const word of rules.layout || []) wrongLayout.set(switchLayout(word), word);
    const ignored = new Set((settings.ignored || "").toLowerCase().split(/[\s,;]+/));
    const parsed = parseSnippets(settings.snippets || "");
    const personal = new Map(), commands = new Map();
    for (const [key, value] of parsed)
      (key.startsWith("/") ? commands : personal).set(key, value);

    function endingAt(text, end, copied) {
      if (end <= copied) return null;
      if (end < text.length && !isWs(text[end])) {
        if (!closing.has(text[end])) return null;
        if (end + 1 < text.length && !isWs(text[end + 1]) && !closing.has(text[end + 1])) return null;
      }

      let start = end;
      while (start > copied && end - start < 96 && tokenChar.test(text[start - 1])) start--;

      if (layoutEnabled && start > copied && layoutPunct.has(text[start - 1])) {
        let full = start;
        while (full > copied && end - full < 96 && (letter.test(text[full - 1]) || layoutPunct.has(text[full - 1]))) full--;
        const candidate = text.slice(full, end).toLowerCase();
        if (canStart(text, full) && !ignored.has(candidate) && wrongLayout.has(candidate)) {
          const after = withCase(full, text.slice(full, end), wrongLayout.get(candidate));
          if (after) return after;
        }
      }

      if (start > copied && text[start - 1] === "/") start--;
      if (start === end || !canStart(text, start)) return null;

      const before = text.slice(start, end);
      const lower = before.toLowerCase();
      if (ignored.has(lower)) return null;

      if (personal.has(lower)) {
        const custom = personal.get(lower);
        return !custom.trim() || custom === before ? null : { start, before, after: custom };
      }
      if (before[0] === "/") {
        if (before.length > 1 && (commands.has(lower) || commands.has(lower.slice(1)))) {
          const value = commands.get(lower) ?? commands.get(lower.slice(1));
          return value.trim() && value !== before ? { start, before, after: value } : null;
        }
        return null;
      }

      if (before.length >= 4 && ll.test(before[0]) && lu.test(before[1]) && Array.from(before.slice(1)).every(ch => lu.test(ch))) {
        const normalized = typos.get(lower) || lower;
        if (known.has(normalized)) return { start, before, after: normalized[0].toUpperCase() + normalized.slice(1) };
      }

      if (start > copied && text[start - 1] === " " && phraseEnds.has(lower)) {
        let prev = start - 1;
        while (prev > copied && start - prev < 48 && letter.test(text[prev - 1])) prev--;
        const phraseLower = text.slice(prev, end).toLowerCase();
        if (prev < start - 1 && canStart(text, prev) && typos.has(phraseLower) &&
            !ignored.has(text.slice(prev, start - 1).toLowerCase()) && !ignored.has(phraseLower))
          return withCase(prev, text.slice(prev, end), typos.get(phraseLower));
      }

      const replacement = typos.get(lower) ?? (layoutEnabled ? wrongLayout.get(lower) : undefined);
      return replacement ? withCase(start, before, replacement) : null;
    }

    return function edit(text, caret = text.length, previousWidth = 0) {
      if (caret <= 0 || caret > text.length) return null;
      let end = caret - 1;
      if (text[end] === "\n" && end > 0 && text[end - 1] === "\r") end--;
      const found = endingAt(text, end, 0);
      return !found || !found.after || found.after === found.before || protectedContext(text, found.start, previousWidth)
        ? null : found;
    };
  }

  const api = { createEditor, siteInfo, typedBoundary, parseSnippets, codeWidth };
  if (typeof module !== "undefined" && module.exports) module.exports = api;
  else globalThis.untypoEngine = api;
})();
