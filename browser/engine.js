(() => {
  const english = "`qwertyuiop[]asdfghjkl;'zxcvbnm,.";
  const russian = "ёйцукенгшщзхъфывапролджэячсмитьбю";
  const from = english + russian;
  const to = russian + english;
  const boundary = /^[\s!?.,:;…]$/u;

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
      const match = line.trim().match(/^(\/[а-яёa-z0-9_-]{1,32}|[а-яёa-z]{1,40})\s*=\s*(.+)$/i);
      if (!match || !match[2].trim()) throw new Error("Введите слово=замена или /команда=текст.");
      if (snippets.has(match[1].toLowerCase())) throw new Error("Повторяется замена " + match[1]);
      snippets.set(match[1].toLowerCase(), match[2].trim());
    }
    return snippets;
  }

  // A closing run must match the opening run. A single tick inside a code
  // fence cannot accidentally switch correction back on.
  function codeWidth(text, width = 0) {
    for (const run of text.matchAll(/`+/g)) {
      if (text[run.index - 1] === "\\" && !width) continue;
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

  function createEditor(rules, settings = {}) {
    const layout = new Set(settings.layout === false ? [] : rules.layout);
    const ignored = new Set((settings.ignored || "").toLowerCase().split(/[\s,]+/));
    const snippets = parseSnippets(settings.snippets || "");
    const typos = new Map(Object.entries(rules.typos));

    const known = new Set([...rules.layout, ...typos.values()]);

    function replacement(word) {
      const lower = word.toLowerCase();
      if (ignored.has(lower)) return null;
      if (lower.startsWith("/") || snippets.has(lower)) return snippets.get(lower);
      let corrected = typos.get(lower);
      if (/^\p{Ll}\p{Lu}{3,}$/u.test(word) && known.has(corrected || lower)) {
        const fixed = corrected || lower;
        return fixed[0].toUpperCase() + fixed.slice(1);
      }
      if (!corrected && layout.size && /^(?:[a-z\[\];',.`]+|[а-яё]+)$/.test(lower)) {
        const switched = Array.from(lower, ch => to[from.indexOf(ch)]).join("");
        if (layout.has(switched)) corrected = switched;
      }
      if (!corrected) return null;
      if (word === lower) return corrected;
      if (word === word.toUpperCase()) return corrected.toUpperCase();
      if (word.slice(1) === lower.slice(1)) return corrected[0].toUpperCase() + corrected.slice(1);
      return null;
    }

    return function edit(text, caret = text.length, previousWidth = 0) {
      if (!boundary.test(text[caret - 1]) || (!/\s/.test(text[caret - 1]) && /[\p{L}\d_@/]/u.test(text[caret] || ""))) return null;
      const tail = text.slice(Math.max(0, caret - 100), caret - 1);
      const match = tail.match(/(?:^|[\s«“„"])(\/[а-яёa-z0-9_-]{1,32}|[а-яёa-z\[\];',.`]{1,40})$/i);
      if (!match) return null;
      let before = match[1];
      const phrase = tail.match(/(?:^|[\s«“„"])([а-яёa-z]{1,40} [а-яёa-z]{1,40})$/i)?.[1];
      if (phrase && typos.has(phrase.toLowerCase())) {
        if (phrase.toLowerCase().split(" ").some(word => ignored.has(word))) return null;
        before = phrase;
      }
      const after = replacement(before);
      if (!after || after === before) return null;
      const start = caret - 1 - before.length;
      return protectedContext(text, start, previousWidth) ? null : { start, before, after };
    };
  }

  const api = { createEditor, siteInfo, typedBoundary, parseSnippets, codeWidth };
  if (typeof module !== "undefined" && module.exports) module.exports = api;
  else globalThis.untypoEngine = api;
})();
