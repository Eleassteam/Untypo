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
  const layoutBoundaries = new Set(",.;]");

  function layoutPrefixes(words) {
    const keys = new Set();
    for (const word of words) {
      for (let i = 1; i < word.length; i++)
        if ("бюжъ".includes(word[i])) keys.add(switchLayout(word.slice(0, i + 1)));
    }
    return keys;
  }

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


  function hash32(str, seed) {
    let h = (2166136261 ^ seed) >>> 0;
    for (let i = 0; i < str.length; i++) h = Math.imul(h ^ str.charCodeAt(i), 16777619) >>> 0;
    h ^= (h >>> 16); h = Math.imul(h, 0x85EBCA6B) >>> 0;
    h ^= (h >>> 13); h = Math.imul(h, 0xC2B2AE35) >>> 0;
    h ^= (h >>> 16);
    return h >>> 0;
  }

  function makeAdjacency(isRu) {
    const rows = isRu ? ["йцукенгшщзхъ", "фывапролджэ", "ячсмитьбю"] : ["qwertyuiop", "asdfghjkl", "zxcvbnm"];
    const offsets = [0, 1, 4];
    const pos = new Map();
    for (let r = 0; r < rows.length; r++)
      for (let c = 0; c < rows[r].length; c++) pos.set(rows[r][c], [r, c * 4 + offsets[r]]);
    const adj = new Map();
    for (const [ch, [r1, x1]] of pos) {
      const set = new Set();
      for (const [ch2, [r2, x2]] of pos)
        if (ch2 !== ch && Math.abs(r1 - r2) <= 1 && Math.abs(x1 - x2) <= 4) set.add(ch2);
      adj.set(ch, set);
    }
    return adj;
  }

  const EN_SUFFIXES = ["es", "s", "ed", "ing"];
  const genericCache = typeof WeakMap !== "undefined" ? new WeakMap() : null;

  function makeGenericSide(isRu, lexData) {
    const p = lexData.params;
    const cand = (isRu ? lexData.candRu : lexData.candEn).split("\n");
    const rank = new Map();
    for (let i = 0; i < cand.length; i++) rank.set(cand[i], i);
    const b64 = isRu ? lexData.knownRuBloom : lexData.knownEnBloom;
    const rawBytes = typeof Buffer !== "undefined" ? new Uint8Array(Buffer.from(b64, "base64")) :
      Uint8Array.from(atob(b64), ch => ch.charCodeAt(0));
    const alpha = isRu ? "абвгдежзийклмнопрстуфхцчшщъыьэюя" : "abcdefghijklmnopqrstuvwxyz";
    return {
      isRu,
      cand,
      rank,
      layoutSet: new Set(cand.slice(0, Math.min(p.layoutCap, cand.length))),
      bloomBytes: rawBytes,
      bloomBits: isRu ? lexData.bloomBitsRu : lexData.bloomBitsEn,
      never: new Set((isRu ? lexData.neverRu : lexData.neverEn).split("\n").filter(Boolean)),
      adj: makeAdjacency(isRu),
      alpha
    };
  }

  function sideInBloom(side, k, w) {
    const h1 = hash32(w, 0), h2 = hash32(w, 0x9E3779B9) || 1;
    for (let i = 0; i < k; i++) {
      const pos = ((h1 + Math.imul(i, h2)) >>> 0) % side.bloomBits;
      if ((side.bloomBytes[pos >> 3] & (1 << (pos & 7))) === 0) return false;
    }
    return true;
  }

  function buildGeneric(lexData) {
    if (!lexData || lexData.format !== 1 || !lexData.params) return null;
    if (genericCache && genericCache.has(lexData)) return genericCache.get(lexData);
    const p = lexData.params;
    const k = lexData.bloomK;
    const ru = makeGenericSide(true, lexData), en = makeGenericSide(false, lexData);
    const isKnown = (side, w) => side.rank.has(w) || sideInBloom(side, k, w);
    const isAllLatin = s => { if (!s.length) return false; for (let i = 0; i < s.length; i++) if (s.charCodeAt(i) < 97 || s.charCodeAt(i) > 122) return false; return true; };
    const isAllRuCanon = s => { if (!s.length) return false; for (let i = 0; i < s.length; i++) { const c = s.charCodeAt(i); if (c < 0x430 || c > 0x44F) return false; } return true; };

    function suggest(side, wIn) {
      const w = wIn.replaceAll("ё", "е");
      const n = w.length;
      if (n < p.minLen || n > p.maxLen || side.never.has(w) || isKnown(side, w)) return null;
      if (!side.isRu) {
        for (const suf of EN_SUFFIXES) {
          if (w.endsWith(suf) && n - suf.length >= 4 && isKnown(side, w.slice(0, n - suf.length))) return null;
        }
      }
      const found = new Map();
      const add = (c, ec) => {
        const r = side.rank.get(c);
        if (r === undefined || r >= p.candCap) return;
        const prev = found.get(c);
        if (prev === undefined || ec < prev) found.set(c, ec);
      };
      for (let i = 0; i < n; i++) add(w.slice(0, i) + w.slice(i + 1), p.cDel);
      for (let i = 0; i < n - 1; i++) {
        if (w[i] !== w[i + 1]) {
          const chars = w.split("");
          [chars[i], chars[i + 1]] = [chars[i + 1], chars[i]];
          add(chars.join(""), p.cTrans);
        }
      }
      for (let i = 0; i < n; i++) {
        const orig = w[i], prefix = w.slice(0, i), suffix = w.slice(i + 1);
        const neighbors = side.adj.get(orig);
        if (neighbors) for (const ch of neighbors) add(prefix + ch + suffix, p.cSubk);
        if (side.isRu) {
          const group = orig === "а" || orig === "о" ? ["а", "о"] : (orig === "е" || orig === "и" || orig === "ы" ? ["е", "и", "ы"] : []);
          for (const ch of group) if (ch !== orig) add(prefix + ch + suffix, p.cSubv);
        }
      }
      for (let i = 0; i <= n; i++) {
        const prevChar = i > 0 ? w[i - 1] : "", nextChar = i < n ? w[i] : "";
        const prevAdj = i > 0 ? side.adj.get(prevChar) : undefined;
        const nextAdj = i < n ? side.adj.get(nextChar) : undefined;
        for (let a = 0; a < side.alpha.length; a++) {
          const ch = side.alpha[a];
          const keyAdj = (prevAdj && prevAdj.has(ch)) || (nextAdj && nextAdj.has(ch));
          let ec = keyAdj ? p.cInsk : p.cInsn;
          if (ch === prevChar || ch === nextChar) ec += p.dupInsPenalty;
          add(w.slice(0, i) + ch + w.slice(i), ec);
        }
      }
      if (!found.size) return null;
      const arr = [];
      for (const [c, ec] of found) arr.push([ec, side.rank.get(c), c]);
      arr.sort((a, b) => a[0] - b[0] || a[1] - b[1] || (a[2] < b[2] ? -1 : a[2] > b[2] ? 1 : 0));
      const bestScore = arr[0][0], secondScore = arr.length > 1 ? arr[1][0] : 1073741823;
      if (bestScore > p.maxScore || secondScore - bestScore < p.margin) return null;
      // An intact name with an extra prefix/suffix is a weak spelling signal.
      const best = arr[0][2];
      if (best.length !== n && (n <= 4 || best.startsWith(w) || best.endsWith(w) ||
          w.endsWith(best) || (w.startsWith(best) && w[n - 1] !== w[n - 2]))) return null;
      return best;
    }

    function tryLayoutFull(fullLower) {
      for (const seg of fullLower.split("."))
        if (seg.length >= 3 && isAllLatin(seg) && isKnown(en, seg)) return null;
      const sw = switchLayout(fullLower).replaceAll("ё", "е");
      if (sw.length < 3 || sw.length > 24 || !isAllRuCanon(sw) || !ru.layoutSet.has(sw)) return null;
      return sw;
    }

    function tryEnding(text, start, end, layoutEnabled, ignored, dictionaryOnly) {
      const before = text.slice(start, end);
      const lower = before.toLowerCase();
      const lowerCanon = lower.replaceAll("ё", "е");
      const isRu = isAllRuCanon(lowerCanon), isEn = isAllLatin(lower);
      if (!isRu && !isEn) return null;

      if (layoutEnabled) {
        if (isEn && lower.length >= 3 && !isKnown(en, lower) && !en.never.has(lower)) {
          const sw = switchLayout(lower);
          if (isAllRuCanon(sw) && ru.layoutSet.has(sw) && !ignored.has(sw)) {
            const e = withCase(start, before, sw);
            if (e) return e;
          }
        } else if (isRu && lower.length >= 3 && !isKnown(ru, lowerCanon) && !ru.never.has(lowerCanon)) {
          const sw = switchLayout(lowerCanon).toLowerCase();
          if (isAllLatin(sw) && en.layoutSet.has(sw) && !ignored.has(sw)) {
            const e = withCase(start, before, sw);
            if (e) return e;
          }
        }
      }

      let j = start;
      while (j > 0 && (text[j - 1] === " " || text[j - 1] === "\t")) j--;
      const atSentenceStart = j === 0 || text[j - 1] === "\n" || text[j - 1] === "\r" || text[j - 1] === "." || text[j - 1] === "!" || text[j - 1] === "?";
      if (dictionaryOnly || (lu.test(before[0]) && !atSentenceStart)) return null;
      const best = suggest(isRu ? ru : en, isRu ? lowerCanon : lower);
      if (!best || ignored.has(best)) return null;
      return withCase(start, before, best);
    }

    const built = { ru, en, suggest, tryLayoutFull, tryEnding, prefixes: layoutPrefixes(ru.layoutSet) };
    if (genericCache) genericCache.set(lexData, built);
    return built;
  }

  function createEditor(rules, settings = {}) {
    const layoutEnabled = settings.layout !== false;
    const generic = buildGeneric(rules.lexicon);
    const typos = new Map(Object.entries(rules.typos));
    const known = new Set([...(rules.layout || []), ...typos.values()]);
    const phraseEnds = new Set([...typos.keys()].filter(k => k.includes(" ")).map(k => k.slice(k.lastIndexOf(" ") + 1)));
    const wrongLayout = new Map();
    for (const word of rules.layout || []) wrongLayout.set(switchLayout(word), word);
    const prefixes = layoutPrefixes(rules.layout || []);
    const exceptions = (settings.ignored || "").toLowerCase();
    const ignored = new Set([...exceptions.split(/[\s,;]+/), ...exceptions.split(/\s+/)]);
    const parsed = parseSnippets(settings.snippets || "");
    const personal = new Map(), commands = new Map();
    for (const [key, value] of parsed)
      (key.startsWith("/") ? commands : personal).set(key, value);

    function matchWord(text, end, copied) {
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
        if (generic && canStart(text, full) && !ignored.has(candidate)) {
          const candidateWord = generic.tryLayoutFull(candidate);
          if (candidateWord) {
            const layoutEdit = withCase(full, text.slice(full, end), candidateWord);
            if (layoutEdit) return layoutEdit;
          }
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
      if (replacement) return withCase(start, before, replacement);
      return generic ? generic.tryEnding(text, start, end, layoutEnabled, ignored, settings.dictionaryOnly) : null;
    }

    // Comma, period, semicolon and ] can still be letters in a Russian word.
    function pending(item, mark) {
      if (!layoutBoundaries.has(mark) || personal.has(item.before.toLowerCase())) return false;
      const keys = item.before.toLowerCase() + mark;
      return prefixes.has(keys) || generic?.prefixes.has(keys);
    }

    function endingAt(text, end) {
      const edit = matchWord(text, end, 0);
      if (!layoutEnabled || end <= 0) return edit;
      if (edit) return pending(edit, text[end]) ? null : edit;
      const previous = text[end - 1];
      if (!layoutBoundaries.has(previous) ||
          (end < text.length && !isWs(text[end]) && !closing.has(text[end]))) return null;
      const shorter = matchWord(text, end - 1, 0);
      if (!shorter || !pending(shorter, previous) || ignored.has(shorter.before.toLowerCase() + previous)) return null;
      return { start: shorter.start, before: shorter.before + previous, after: shorter.after + previous };
    }

    return function edit(text, caret = text.length, previousWidth = 0) {
      if (caret <= 0 || caret > text.length) return null;
      let end = caret - 1;
      if (text[end] === "\n" && end > 0 && text[end - 1] === "\r") end--;
      const found = endingAt(text, end);
      return !found || !found.after || found.after === found.before || protectedContext(text, found.start, previousWidth)
        ? null : found;
    };
  }

  const api = { createEditor, siteInfo, typedBoundary, parseSnippets, codeWidth };
  if (typeof module !== "undefined" && module.exports) module.exports = api;
  else globalThis.untypoEngine = api;
})();
