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

  const commandLine = /^(?:(?:[$>]\s*)?(?:git|gh|npm|npx|pnpm|yarn|bun|dotnet|docker|kubectl|pip3?|python3?|node|go\s+(?:run|mod|build|test)|cargo|rustup|curl|wget|ssh|sudo|chmod|echo|mkdir|powershell|pwsh|bash|cmd|winget|brew|apt|npmx|yarnpkg|cd|rm|cp|mv|\/[A-Za-zА-Яа-яЁё0-9_-]+)(?:\s|$)|(?:let|var|const|def|class|import|using|function|return|public|private|export|async|throw|SELECT|INSERT|UPDATE|DELETE)\s+[\w$]+(?:[ \t]*(?:[=({.;:]|from\s|=>)|\s+(?:FROM|INTO|SET|function)\s)|(?:[A-Za-z_$][\w$.]*(?:\(|[ \t]*=>|[ \t]*:=|[ \t]+=[ \t]*["'{\[]))|(?:[A-Za-z]:[\\\/]|\\\\|\.{1,2}[\\\/])|(?:~~~|\/\/|#!))/i;
  function precedingWord(text,start) {
    if (start < 2 || ![" ","\u00a0"].includes(text[start-1])) return "";
    let i = start-1;
    while (i && start-i <= 24 && letter.test(text[i-1])) i--;
    return canStart(text,i) ? text.slice(i,start-1).toLowerCase() : "";
  }

  function protectedContext(text, start, previousWidth) {
    const prefix = text.slice(0, start);
    const line = prefix.slice(Math.max(prefix.lastIndexOf("\r"),prefix.lastIndexOf("\n"))+1).trimStart();
    if (["ник","никнейм","логин","юзернейм","никнеймом","никнейма","username","nickname","handle"].includes(precedingWord(text,start))) return true;
    if (commandLine.test(line) || /\s\/[A-Za-zА-Яа-яЁё0-9_-]+[ \t]+$/.test(line) || line.lastIndexOf("](") > line.lastIndexOf(")")) return true;
    if (/\S[«“„"]$/u.test(prefix)) return true;
    const tag = prefix.lastIndexOf("<");
    if (tag > prefix.lastIndexOf(">") && /^<\/?[a-z!?]/i.test(prefix.slice(tag))) return true;
    return codeWidth(prefix, previousWidth) !== 0;
  }

  function weakForm(text,start,word,candidate) {
    if (word.length < 4 || word.length > 6 || !/[еу]$/.test(word) || start < 2 ||
        (word[0] === candidate[0] && word.at(-1) === candidate.at(-1))) return false;
    const gap = start-1;
    if (![" ","\u00a0"].includes(text[gap])) return false;
    let i = gap;
    while (i > 0 && gap-i <= 3 && letter.test(text[i-1])) i--;
    return canStart(text,i) && ["в","на","об","о","при"].includes(text.slice(i,gap).toLowerCase());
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
    const byEdges = new Map();
    for (const word of cand.slice(0,p.candCap)) {
      if (word.length < 8 || word.length > 17) continue;
      const key = word.length + word[0] + word.at(-1);
      if (!byEdges.has(key)) byEdges.set(key,[]);
      byEdges.get(key).push(word);
    }
    const b64 = isRu ? lexData.knownRuBloom : lexData.knownEnBloom;
    const rawBytes = typeof Buffer !== "undefined" ? new Uint8Array(Buffer.from(b64, "base64")) :
      Uint8Array.from(atob(b64), ch => ch.charCodeAt(0));
    const alpha = isRu ? "абвгдежзийклмнопрстуфхцчшщъыьэюя" : "abcdefghijklmnopqrstuvwxyz";
    return {
      isRu,
      cand,
      rank,
      byEdges,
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

    function extraAndNeighbor(side, word, found, forHint = false) {
      if (word.length < 7) return found;
      const cap = !forHint && word.length === 7 ? Math.min(10000,p.candCap) : p.candCap;
      let match = null;
      for (let i = 1; i < word.length-1; i++) {
        const near = side.adj.get(word[i]);
        if (!near || !(near.has(word[i-1]) || near.has(word[i+1]))) continue;
        const rest = word.slice(0,i) + word.slice(i+1);
        for (let j = 1; j < rest.length-1; j++) {
          if (j === i-1 || j === i) continue;
          for (const letter of side.adj.get(rest[j]) || []) {
            const candidate = rest.slice(0,j) + letter + rest.slice(j+1);
            if (!side.rank.has(candidate)) continue;
            if (match && match !== candidate) return null;
            match = candidate;
          }
        }
      }
      if (!match) return found;
      if (found) return match === found ? found : null;
      return side.rank.get(match) < cap ? match : null;
    }

    // Same bounded two-slip search as the desktop. Ambiguity cancels the edit.
    function twoSlips(side, word, vocabulary) {
      if (word.length < 6 || word.length > 16) return null;
      let found = null;
      const chars = word.split("");
      const key = (word.length + 1) + word[0] + word.at(-1);
      const longer = [...(side.byEdges.get(key) || [])];
      if (word.length >= 7) for (const w of vocabulary) {
        if (w.length === word.length+1 && w[0] === word[0] && w.at(-1) === word.at(-1))
          longer.push(w);
      }
      function swap(i) { [chars[i], chars[i + 1]] = [chars[i + 1], chars[i]]; }
      for (let i = 0; i < chars.length - 1; i++) {
        if (chars[i] === chars[i + 1]) continue;
        swap(i);
        if (i > 0 && i + 2 < chars.length) {
          for (const candidate of longer) {
            let j = 1;
            while (j < chars.length && chars[j] === candidate[j]) j++;
            if (j === chars.length && candidate.at(-1) !== candidate.at(-2)) continue;
            while (j < chars.length && chars[j] === candidate[j+1]) j++;
            if (j !== chars.length) continue;
            if (found && found !== candidate) return null;
            found = candidate;
          }
        }
        for (let j = 0; j < chars.length - 1; j++) {
          if (Math.abs(i - j) < 2) continue;
          let candidate;
          if (chars[j] === chars[j + 1]) {
            if (word.length < 7 || chars[j - 1] === chars[j] || chars[j + 2] === chars[j]) continue;
            candidate = chars.slice(0, j).concat(chars.slice(j + 1)).join("");
          } else {
            if (j < i) continue;
            swap(j);
            candidate = chars.join("");
            swap(j);
          }
          if (!(side.rank.get(candidate) < p.candCap)) continue;
          if (found && found !== candidate) return null;
          found = candidate;
        }
        swap(i);
      }
      return extraAndNeighbor(side,word,found);
    }

    function suggest(side, wIn, vocabulary, hintOnly = false, mode, profile) {
      const cautious = mode === "cautious", aggressive = mode === "aggressive";
      const w = wIn.replaceAll("ё", "е");
      const n = w.length;
      if (n < p.minLen || n > p.maxLen || side.never.has(w) || isKnown(side, w) || vocabulary.has(w)) return null;
      if (side.isRu && n >= 6 && /[еи]ш$/.test(w) && isKnown(side, w + "ь")) return hintOnly ? null : w + "ь";
      if (!side.isRu) {
        for (const suf of EN_SUFFIXES) {
          if (w.endsWith(suf) && n - suf.length >= 4 && isKnown(side, w.slice(0, n - suf.length))) return null;
        }
      }
      const found = new Map();
      let rare = null, multipleRare = false;
      const add = (c, ec) => {
        const r = side.rank.get(c);
        if (ec === p.cSubk && n >= 7 && c[0] === w[0] && c.at(-1) === w.at(-1) && r >= p.candCap) {
          if (rare && rare !== c) multipleRare = true;
          rare = c;
        }
        if ((r === undefined || r >= p.candCap) &&
            !(side.isRu && c[0] === w[0] && c.at(-1) === w.at(-1) && vocabulary.has(c))) return;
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
      if (!found.size) {
        if (multipleRare) return null;
        if (rare) {
          const contested = extraAndNeighbor(side,w,null) !== null;
          return (contested || cautious) === hintOnly ? rare : null;
        }
        if (hintOnly === cautious) return twoSlips(side, w, vocabulary);
        return hintOnly && n === 7 ? extraAndNeighbor(side,w,null,true) : null;
      }
      const arr = [];
      for (const [c, ec] of found) arr.push([ec, side.rank.get(c) ?? 2147483647, c]);
      arr.sort((a, b) => a[0] - b[0] || a[1] - b[1] || (a[2] < b[2] ? -1 : a[2] > b[2] ? 1 : 0));
      const bestScore = arr[0][0], secondScore = arr.length > 1 ? arr[1][0] : 1073741823;
      if (!cautious && !hintOnly && side.isRu && n >= 6 && arr.length >= 2 && bestScore === p.cSubk &&
          arr[0][1] < 1000 && arr.every(([,rank,c]) => c.startsWith(w.slice(0,-1)) &&
            c.length <= n && (rank === arr[0][1] || rank >= 10000))) return arr[0][2];
      if (bestScore > p.maxScore) return null;
      const preferred = hintOnly && profile?.choose(w,arr);
      if (preferred) return preferred;
      if (secondScore - bestScore < p.margin) {
        // A transposed ending can also look like a shorter word plus one stray key.
        // Require a single competing deletion and a more frequent target.
        if (side.isRu && n >= 5 && arr.length === 2 && bestScore === p.cTrans &&
            secondScore === p.cDel && arr[0][1] < 1500 && arr[0][1] < arr[1][1] &&
            arr[0][2].startsWith(w.slice(0,-2)))
          return hintOnly === cautious ? arr[0][2] : null;
        if (!hintOnly || n < 5) return null;
        if (n >= 7) {
          // For suggestions favour an interior repair, avoiding an arbitrary
          // new prefix or suffix and keeping a doubled key as a plausible slip.
          const interior = arr.filter(([, , c]) => c[0] === w[0] && c.at(-1) === w.at(-1));
          const pick = interior.find(([score]) => score === p.cTrans)
            ?? interior.find(([score, , c]) => score === p.cDel && /(.)\1/.test(w) && c === w.replace(/(.)\1/, "$1"))
            ?? interior.find(([, , c]) => c.length > n)
            ?? interior[0];
          if (pick) return pick[2];
        }
        return arr[0][1] < 3000 && arr[1][1] > 4 * arr[0][1] ? arr[0][2] : null;
      }
      // An intact name with an extra prefix/suffix is a weak spelling signal.
      const best = arr[0][2];
      const repeated = n >= 9 && w[0] === w[1] && w[1] !== w[2] && w.slice(1) === best;
      if (best.length !== n && !repeated && ((n <= 4 && !aggressive) || best.startsWith(w) || best.endsWith(w) ||
          w.endsWith(best) || (w.startsWith(best) && w[n - 1] !== w[n - 2]))) return null;
      if (bestScore === p.cTrans && n >= 7 && n <= 16) {
        for (const longer of side.byEdges.get((n+1) + best[0] + best.at(-1)) || []) {
          const common = side.rank.get(longer) < arr[0][1];
          if (aggressive && !common) continue;
          let j = 1;
          while (j < n && best[j] === longer[j]) j++;
          if (j < n && best.slice(j) === longer.slice(j+1)) return hintOnly ? (common ? longer : best) : null;
        }
      } else if (!repeated && n >= 7 && n <= 16) {
        const alt = twoSlips(side,w,vocabulary);
        if (alt && alt !== best) {
          if (alt.length === best.length && !aggressive && side.rank.get(alt) < arr[0][1] && !/(.)\1/.test(w))
            return hintOnly ? alt : null;
          const common = side.rank.get(alt) < arr[0][1];
          if (alt.length === n+1 && best.length <= n && (common || !aggressive) ||
              !aggressive && alt.length === n-1 && best.length === n && common)
            return hintOnly ? (alt.length > n ? alt : best) : null;
        }
      }
      // A changed initial on a four-letter word often points to a different name or noun.
      if (n === 4 && bestScore === p.cSubk && w[0] !== best[0]) return hintOnly ? best : null;
      const medium = cautious && bestScore !== p.cTrans && !repeated || !aggressive && n <= 5 && bestScore === p.cSubv;
      return hintOnly === medium ? best : null;
    }

    function tryLayoutFull(fullLower) {
      for (const seg of fullLower.split("."))
        if (seg.length >= 3 && isAllLatin(seg) && isKnown(en, seg)) return null;
      const sw = switchLayout(fullLower).replaceAll("ё", "е");
      if (sw.length < 3 || sw.length > 24 || !isAllRuCanon(sw) || !ru.layoutSet.has(sw)) return null;
      return sw;
    }

    // Only a unique interior omission or swap in a familiar phrase is safe.
    function matchFollower(side, candidates, word, vocabulary, known) {
      if (!candidates || word.length < (side.isRu ? 3 : 4) || word.length > 9 ||
          isKnown(side,word) || side.never.has(word) || vocabulary.has(word) || known.has(word)) return null;
      let found = null;
      for (const candidate of candidates) {
        if (word[0] !== candidate[0] || word.at(-1) !== candidate.at(-1)) continue;
        let i = 1;
        while (i < word.length && word[i] === candidate[i]) i++;
        if (candidate.length === word.length + 1) {
          if (i === word.length || (word.length === 3 && !"аеёиоуыэюя".includes(candidate[i])) ||
              word.slice(i) !== candidate.slice(i+1)) continue;
        } else if (candidate.length !== word.length || i+2 >= word.length ||
            word[i] !== candidate[i+1] || word[i+1] !== candidate[i] ||
            word.slice(i+2) !== candidate.slice(i+2)) continue;
        if (found && found !== candidate) return null;
        found = candidate;
      }
      return found;
    }

    // A lone foreign letter may be a lookalike or a keyboard slip.
    function singleForeignLetter(word) {
      if (!/^[a-zа-яё]+$/.test(word)) return null;
      const count = word.match(/[a-z]/g)?.length || 0;
      if (count !== 1 && count !== word.length - 1) return null;
      const toRu = count === 1, at = word.search(toRu ? /[a-z]/ : /[а-яё]/);
      const side = toRu ? ru : en;
      const latin = "aceopxy", russian = "асеорху";
      const replace = ch => word.slice(0,at) + ch + word.slice(at+1);
      const common = w => side.rank.get(w.replaceAll("ё","е")) < p.candCap;
      const key = replace(switchLayout(word[at]));
      const found = common(key) ? key : null;
      const glyph = (toRu ? latin : russian).indexOf(word[at]);
      if (glyph < 0) return found;
      const visual = replace((toRu ? russian : latin)[glyph]);
      return !common(visual) ? found : !found || found === visual ? visual : null;
    }

    function tryEnding(text, start, end, layoutEnabled, ignored, dictionaryOnly, vocabulary, typos, preserve, mode, infinitiveAfter, followers, known) {
      const before = text.slice(start, end);
      const lower = before.toLowerCase();
      const lowerCanon = lower.replaceAll("ё", "е");
      const isRu = isAllRuCanon(lowerCanon), isEn = isAllLatin(lower);
      if (!isRu && !isEn) return null;

      function layoutWord(target, sw) {
        if (ignored.has(sw)) return null;
        if (target.layoutSet.has(sw)) return sw;
        if (dictionaryOnly || sw.length < 5 || target.rank.has(sw) || target.never.has(sw) || preserve.has(sw)) return null;
        const fix = typos.get(sw);
        return target.layoutSet.has(fix) && !ignored.has(fix) ? fix : null;
      }
      if (layoutEnabled) {
        if (isEn && lower.length >= 3 && !isKnown(en, lower) && !en.never.has(lower)) {
          const sw = switchLayout(lower);
          const fixed = isAllRuCanon(sw) && layoutWord(ru,sw);
          if (fixed) {
            const e = withCase(start, before, fixed);
            if (e) return e;
          }
        } else if (isRu && lower.length >= 3 && !isKnown(ru, lowerCanon) && !ru.never.has(lowerCanon)) {
          const sw = switchLayout(lowerCanon).toLowerCase();
          const fixed = isAllLatin(sw) && layoutWord(en,sw);
          if (fixed) {
            const e = withCase(start, before, fixed);
            if (e) return e;
          }
        }
      }

      let j = start;
      while (j > 0 && (text[j - 1] === " " || text[j - 1] === "\t")) j--;
      const atSentenceStart = j === 0 || text[j - 1] === "\n" || text[j - 1] === "\r" || text[j - 1] === "." || text[j - 1] === "!" || text[j - 1] === "?";
      if (dictionaryOnly || (lu.test(before[0]) && !atSentenceStart)) return null;
      const side = isRu ? ru : en;
      const left = precedingWord(text,start);
      if (mode !== "cautious" && before === lower && left &&
          !ignored.has(left) && !ignored.has(left+" "+lower)) {
        const word = matchFollower(side,followers.get(left),lower,vocabulary,known);
        if (word) return ignored.has(word) ? null : {start,before,after:word};
      }
      if (isRu && !ignored.has(left) && !ignored.has(left+" "+lower) &&
          infinitiveAfter?.includes(left)) {
        const infinitive = lower.endsWith("ч") ? lower+"ь" :
          /[аяеи]тся$/.test(lower) ? lower.slice(0,-2)+"ься" : "";
        if (infinitive && (ru.rank.has(infinitive) || vocabulary.has(infinitive)) && !ignored.has(infinitive))
          return withCase(start,before,infinitive);
      }

      const best = suggest(isRu ? ru : en, isRu ? lowerCanon : lower, vocabulary,false,mode);
      if (!best || ignored.has(best) || (isRu && weakForm(text,start,lower,best))) return null;
      return withCase(start, before, best);
    }

    const built = { ru, en, suggest, tryLayoutFull, tryEnding, singleForeignLetter, prefixes: layoutPrefixes(ru.layoutSet) };
    if (genericCache) genericCache.set(lexData, built);
    return built;
  }

  function createEditor(rules, settings = {}) {
    const layoutEnabled = settings.layout !== false;
    const generic = buildGeneric(rules.lexicon);
    const typos = new Map(Object.entries(rules.typos));
    const context = new Map(Object.entries(rules.context || {}));
    const vocabulary = new Set(rules.vocabulary || []);
    const preserve = new Set(rules.preserve || []);
    const joined = new Map();
    for (const group of rules.joined || [])
      for (const left of group.left)
        for (const right of group.right)
          joined.set(left + right, [left, right]);
    const followers = new Map();
    for (const group of [...(rules.joined || []), ...(rules.collocations || [])])
      for (const left of group.left)
        followers.set(left,[...(followers.get(left) || []), ...group.right]);
    const translit = new Map(Object.entries(rules.translit || {}));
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
    const protectedTerms = new Set((settings.protectedTerms || []).map(term => term.toLowerCase()));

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

      if (preserve.has(lower) || protectedTerms.has(lower)) return null;
      if (before.length >= 4 && ll.test(before[0]) && lu.test(before[1]) && Array.from(before.slice(1)).every(ch => lu.test(ch))) {
        const normalized = (layoutEnabled && wrongLayout.get(lower)) || typos.get(lower) || lower;
        if (known.has(normalized) || generic?.ru.rank.get(normalized) < 3000 || generic?.en.rank.get(normalized) < 3000) return { start, before, after: normalized[0].toUpperCase() + normalized.slice(1) };
      }

      if (start > copied && text[start - 1] === " " && phraseEnds.has(lower)) {
        let prev = start - 1;
        while (prev > copied && start - prev < 48 && letter.test(text[prev - 1])) prev--;
        const phraseLower = text.slice(prev, end).toLowerCase();
        const first = text.slice(prev, start - 1).toLowerCase();
        if (prev < start - 1 && canStart(text, prev) && typos.has(phraseLower) &&
            !protectedTerms.has(first) && !ignored.has(first) && !ignored.has(phraseLower))
          return withCase(prev, text.slice(prev, end), typos.get(phraseLower));
      }

      const replacement = typos.get(lower) ?? (layoutEnabled ? wrongLayout.get(lower) : undefined);
      if (replacement) return withCase(start, before, replacement);
      if (context.has(lower)) {
        if (settings.dictionaryOnly || start < 2 || before !== lower || ![" ","\u00a0"].includes(text[start - 1])) return null;
        let prev = start - 1;
        while (prev > 0 && start - prev < 48 && letter.test(text[prev - 1])) prev--;
        if (prev === start - 1 || !canStart(text, prev)) return null;
        const left = text.slice(prev, start - 1).toLowerCase();
        if (ignored.has(left) || ignored.has(text.slice(prev, end).toLowerCase())) return null;
        const pairs = context.get(lower);
        let j = prev;
        while (j && (text[j-1] === " " || text[j-1] === "\t")) j--;
        const initial = j === 0 || "\n\r.!?".includes(text[j-1]);
        const value = pairs[left] ?? (initial ? pairs["^" + left] : null);
        return typeof value === "string" && !ignored.has(value) ? { start, before, after: value } : null;
      }
      if (generic && !settings.dictionaryOnly && before === lower) {
        const pair = joined.get(lower);
        if (pair) {
          const result = pair.join(" ");
          return ignored.has(result) || pair.some(w => ignored.has(w)) ? null : {start,before,after:result};
        }
        // Keep ambiguous transliterations as hints unless preceded by a speech verb.
        const spoken = translit.get(lower);
        if (spoken) {
          const left = precedingWord(text,start);
          return !generic.en.rank.has(lower) && !ignored.has(spoken) && !ignored.has(left) && !ignored.has(left+" "+lower) &&
            rules.speechVerbs?.includes(left)
            ? {start,before,after:spoken} : null;
        }
        // A single mid-word layout change, with at least two letters on either side.
        if (layoutEnabled && lower.length >= 5 && lower.length <= 24) {
          if (settings.mode !== "cautious" && /[a-z]/.test(lower) && /[а-яё]/.test(lower)) {
            const restored = generic.singleForeignLetter(lower);
            if (restored) return ignored.has(restored) ? null : {start,before,after:restored};
          }
          const mixed = /^([a-z]{2,})([а-я]{2,})$|^([а-я]{2,})([a-z]{2,})$/.exec(lower);
          if (mixed) {
            const a = mixed[1] || mixed[3], b = mixed[2] || mixed[4];
            const keepFirst = a + switchLayout(b), keepLast = switchLayout(a) + b;
            const firstKnown = (mixed[1] ? generic.en : generic.ru).rank.get(keepFirst) < 3000;
            const lastKnown = (mixed[1] ? generic.ru : generic.en).rank.get(keepLast) < 3000;
            const result = firstKnown ? keepFirst : keepLast;
            return firstKnown === lastKnown || ignored.has(result) ? null : {start,before,after:result};
          }
        }
      }
      return generic ? generic.tryEnding(text, start, end, layoutEnabled, ignored, settings.dictionaryOnly, vocabulary, typos, preserve,settings.mode,rules.infinitiveAfter,followers,known) : null;
    }

    // Comma, period, semicolon and ] can still be letters in a Russian word.
    function pending(item, mark) {
      if (mark === "." || mark === ":") return true;
      if (!layoutEnabled || !layoutBoundaries.has(mark) || personal.has(item.before.toLowerCase())) return false;
      const keys = item.before.toLowerCase() + mark;
      return prefixes.has(keys) || generic?.prefixes.has(keys);
    }

    function endingAt(text, end) {
      // The next keystroke disambiguates prose from domains, filenames and ports.
      if (end <= 0 || text[end] === "." || text[end] === ":") return null;
      const edit = matchWord(text, end, 0);
      if (edit) return pending(edit, text[end]) ? null : edit;
      const previous = text[end - 1];
      if ((previous !== ":" && !layoutBoundaries.has(previous)) ||
          (end < text.length && !isWs(text[end]) && !closing.has(text[end]))) return null;
      let cut = end - 1;
      if (previous === ".") while (cut && end - cut < 3 && text[cut - 1] === ".") cut--;
      const shorter = matchWord(text, cut, 0);
      const marks = text.slice(cut,end);
      if (!shorter || !pending(shorter, previous) || ignored.has(shorter.before.toLowerCase() + marks)) return null;
      return { start: shorter.start, before: shorter.before + marks, after: shorter.after + marks };
    }

    function edit(text, caret = text.length, previousWidth = 0) {
      if (caret <= 0 || caret > text.length) return null;
      let end = caret - 1;
      if (text[end] === "\n" && end > 0 && text[end - 1] === "\r") end--;
      const found = endingAt(text, end);
      return !found || !found.after || found.after === found.before || protectedContext(text, found.start, previousWidth)
        ? null : found;
    }

    edit.hint = (text, caret = text.length, previousWidth = 0) => {
      if (settings.hints === false || settings.dictionaryOnly || caret < 2 || caret > text.length) return null;
      let end = caret - 1;
      if (!isWs(text[end]) && !closing.has(text[end])) return null;
      if (text[end] === "\n" && text[end - 1] === "\r") end--;
      let pos = end, right, result = null;
      for (let count = 1; count <= 4; count++) {
        const finish = pos;
        while (pos > 0 && finish - pos < 40 && letter.test(text[pos-1])) pos--;
        if (count === 1 && finish-pos === 1 && pos >= 2 && /[tT]/.test(text[pos]) &&
            /['’]/.test(text[pos-1]) && /[nN]/.test(text[pos-2])) {
          pos--;
          while (pos > 0 && finish-pos < 40 && letter.test(text[pos-1])) pos--;
        }
        if (finish === pos || !canStart(text,pos)) break;
        const word = text.slice(pos,finish).toLowerCase();
        if (protectedTerms.has(word) || ignored.has(word) ||
            ignored.has(word.replaceAll("’","'")) || personal.has(word)) break;
        if (count === 1) {
          right = word;
          if (generic && word.length >= 4 && word.length <= 24 && !typos.has(word) &&
              !preserve.has(word) && !context.has(word)) {
            const side = /^[а-я]+$/.test(word) ? generic.ru : /^[a-z]+$/.test(word) ? generic.en : null;
            let j = pos;
            while (j && (text[j-1] === " " || text[j-1] === "\t")) j--;
            if (side && (!lu.test(text[pos]) || j === 0 || "\n\r.!?".includes(text[j-1]))) {
              let value = translit.get(word) ?? generic.suggest(side,word,vocabulary,true,settings.mode,settings.profile);
              if (!value && side.isRu && word.length <= 6 && /[еу]$/.test(word)) {
                const auto = generic.suggest(side,word,vocabulary,false,settings.mode);
                if (auto && weakForm(text,pos,word,auto)) value = auto;
              }
              if (value && !ignored.has(value)) result = withCase(pos,text.slice(pos,end),value);
            }
          }
        }
        else {
          const phrase = text.slice(pos,end);
          let value = rules.review?.[phrase.replaceAll("\u00a0"," ").replaceAll("’","'").toLowerCase()];
          if (typeof value === "string" && phrase.includes("’")) value = value.replaceAll("'","’");
          if (typeof value === "string" && phrase.includes("\u00a0")) {
            const spaces = phrase.match(/[ \u00a0]/g);
            value = value.replaceAll(" ", () => spaces.shift() ?? " ");
          }
          if (count === 2 && word === right && (word.length > 2 || word === "is") &&
              !["had","that","очень","very","быстро","чуть","еле"].includes(word)) value = word;
          if (typeof value === "string" && !ignored.has(value) && !ignored.has(phrase.toLowerCase()))
            result = withCase(pos,phrase,value) ?? result;
        }
        if (pos < 2 || ![" ","\u00a0"].includes(text[pos-1])) break;
        pos--;
      }
      return result && !protectedContext(text,result.start,previousWidth) ? result : null;
    };
    return edit;
  }

  const api = { createEditor, siteInfo, typedBoundary, parseSnippets, codeWidth };
  if (typeof module !== "undefined" && module.exports) module.exports = api;
  else globalThis.untypoEngine = api;
})();
