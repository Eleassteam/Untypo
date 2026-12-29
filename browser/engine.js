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

  function sentenceStart(text,start) {
    while (start && (text[start-1] === " " || text[start-1] === "\t")) start--;
    return start === 0 || "\n\r.!?".includes(text[start-1]);
  }

  function protectedContext(text, start, previousWidth) {
    const prefix = text.slice(0, start);
    const line = prefix.slice(Math.max(prefix.lastIndexOf("\r"),prefix.lastIndexOf("\n"))+1).trimStart();
    if (["ник","никнейм","логин","юзернейм","никнеймом","никнейма","username","nickname","nick","handle"].includes(precedingWord(text,start))) return true;
    // At the first space after an identifier its operator hasn't been typed yet.
    if (/^(?:let|var|const|class|def|function|import|export|interface|enum|struct)[ \t]+$/i.test(line)) return true;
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
    const forms = (isRu ? lexData.formsRu : lexData.formsEn) || [];
    const dotted = new Map();
    if (isRu && lexData.dottedRu)
      for (const word of lexData.dottedRu.split("\n")) dotted.set(word.replaceAll("ё","е"), word);
    // Fixed-width, ordinally sorted blocks avoid a large Set in each tab.
    function rare(word, short=false) {
      const n = word.length, block = forms[n];
      if (n < (short ? 3 : 4) || !block) return null;
      let lo = 0, hi = block.length / n;
      while (lo < hi) {
        const mid = (lo + hi) >>> 1, key = block.slice(mid*n,(mid+1)*n);
        if (key < word) lo = mid+1;
        else if (key > word) hi = mid;
        else return dotted.get(word) ?? word;
      }
      return null;
    }
    return {
      isRu,
      rare,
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

    function extraAndNeighbor(side, word, found, forHint = false, recover = false) {
      if (word.length < 7) return found ?? (recover ? recoverRare(side,word) : null);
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
      if (!match) return found ?? (recover ? recoverRare(side,word) : null);
      if (found) return match === found ? found : null;
      return side.rank.get(match) < cap ? match : null;
    }

    // Same bounded two-slip search as the desktop. Ambiguity cancels the edit.
    function twoSlips(side, word, vocabulary, recover = false) {
      if (word.length < 6 || word.length > 16) return recover ? recoverRare(side,word) : null;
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
      return extraAndNeighbor(side,word,found,false,recover);
    }

    // Frequency only breaks a tie after excluding new prefixes, suffixes and
    // other edits too likely to replace a name. A swap or repeated key costs less.
    function resolveTie(side,w,arr,prose) {
      const n = w.length;
      if (side.isRu && (/тся$/.test(w) || n === 4 && /[еу]$/.test(w))) return null;
      const dup = w.replace(/(.)\1/,"$1");
      const ranked = [];
      for (const [score,rank,c] of arr) {
        if (rank >= p.candCap || c.length < n && c !== dup) continue;
        const inside = c[0] === w[0] && c.at(-1) === w.at(-1);
        const swap = score === p.cTrans;
        if (!inside && !swap || c.startsWith(w) || c.endsWith(w)) continue;
        if (side.isRu && swap && !inside && n >= 5 && arr.some(x => x[2].length > n)) return null;
        const cost = (rank + 250) * (swap || c === dup ? 1 : 3);
        ranked.push([cost,c,rank]);
      }
      ranked.sort((a,b) => a[0]-b[0]);
      if (!ranked.length || ranked[1] && ranked[0][0]*2 > ranked[1][0]) return null;
      const [,pick,freq] = ranked[0];
      if (n >= 6 && !prose) {
        if (pick === dup && arr.every(([s,r,c]) => c === pick || s === p.cTrans && r >= 4*freq)) return pick;
        if (n > 6 || pick.at(-1) !== w.at(-1) ||
            arr.some(([,r,c]) => c !== pick && (c.length >= n || r < freq*4))) return null;
      }
      return pick;
    }

    // Only search exact inflections if there was no competing common reading.
    // The cheap Bloom check can reject a candidate but never proves its spelling.
    function recoverRare(side,w) {
      const n = w.length;
      if (!side.isRu || n < 5 || n > 18 || /(.)\1\1/.test(w)) return null;
      if (new Set(w).size <= 2) return null; // Keep laughter and other repeated chat sounds.
      const exact = c => !side.never.has(c) && isKnown(side,c) && side.rare(c);
      const candidates = new Set();
      const add = c => { if (exact(c)) candidates.add(c); };
      for (let i=1; i<n; i++) {
        if (w[i] !== w[i-1]) add(w.slice(0,i-1)+w[i]+w[i-1]+w.slice(i+1));
        else if (i>1 && i<n-1) {
          const single = w.slice(0,i)+w.slice(i+1);
          if (exact(single)) return single;
        }
      }
      if (n >= 6) {
        const stem = isKnown(side,w.slice(0,-1));
        for (let i=1; i<n; i++) {
          if (i<n-1 && !stem)
            for (const ch of side.adj.get(w[i]) || []) add(w.slice(0,i)+ch+w.slice(i+1));
          for (const ch of side.alpha) add(w.slice(0,i)+ch+w.slice(i));
        }
      }
      if (candidates.size < 2) return candidates.values().next().value ?? null;
      const ranked = [...candidates].filter(c => side.rank.has(c));
      return ranked.length === 1 ? ranked[0] : null;
    }

    function suggest(side, wIn, vocabulary, hintOnly = false, mode, profile, prose = false) {
      const cautious = mode === "cautious", aggressive = mode === "aggressive";
      const w = wIn.replaceAll("ё", "е");
      const n = w.length;
      if (n < p.minLen || n > p.maxLen || side.never.has(w) || isKnown(side, w) || vocabulary.has(w)) return null;
      if (side.isRu && n >= 6 && /[еи]ш$/.test(w) && isKnown(side, w + "ь")) return hintOnly ? null : w + "ь";
      if (!side.isRu) {
        for (const suf of EN_SUFFIXES) {
          if (!w.endsWith(suf) || n - suf.length < 4) continue;
          const stem = w.slice(0,-suf.length);
          if (side.rank.has(stem) || side.rare(stem)) return null;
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
        if (hintOnly === cautious) return twoSlips(side,w,vocabulary,!cautious);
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
        if (!hintOnly && !cautious) return resolveTie(side,w,arr,prose);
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
      const shortGap = arr[0][1] < 4500 && !cautious && best.length > n && (!side.isRu || !/[еу]$/.test(w));
      if (best.length !== n && !repeated && ((n <= 4 && !aggressive && !shortGap) || best.startsWith(w) || best.endsWith(w) ||
          w.endsWith(best) || (w.startsWith(best) && w[n - 1] !== w[n - 2]))) return null;
      if (bestScore === p.cTrans && n >= 7 && n <= 16) {
        for (const longer of side.byEdges.get((n+1) + best[0] + best.at(-1)) || []) {
          const common = side.rank.get(longer) < arr[0][1];
          if (aggressive && !common) continue;
          let j = 1;
          while (j < n && best[j] === longer[j]) j++;
          if (j < n && best.slice(j) === longer.slice(j+1)) {
            const stronger = common && (side.rank.get(longer)<3000 || side.rank.get(longer)*3 < arr[0][1]);
            return hintOnly ? (stronger ? longer : best) : null;
          }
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

    function tryLayoutFull(fullLower, allowRare) {
      for (const seg of fullLower.split("."))
        if (seg.length >= 3 && isAllLatin(seg) && isKnown(en, seg)) return null;
      const sw = switchLayout(fullLower).replaceAll("ё", "е");
      if (sw.length < 3 || sw.length > 24 || !isAllRuCanon(sw)) return null;
      if (ru.layoutSet.has(sw)) return sw;
      return allowRare && sw.length >= 5 && !fullLower.slice(0,-1).includes(".") && !ru.never.has(sw)
        ? ru.rare(sw) : null;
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

    // Competing keyboard, visual or transliteration readings cancel the edit.
    function mixedLetters(word,cautious) {
      if (!/^[a-zа-яё]+$/.test(word)) return null;
      const count = word.match(/[a-z]/g)?.length || 0;
      const foreign = Math.min(count, word.length-count);
      if (!foreign) return null;
      const readings = new Set();
      const runs = /^([a-z]{2,})([а-яё]{2,})$|^([а-яё]{2,})([a-z]{2,})$/.exec(word);
      if (runs) {
        const a = runs[1] || runs[3], b = runs[2] || runs[4];
        const first = a + switchLayout(b), last = switchLayout(a) + b;
        if ((runs[1] ? en : ru).rank.get(first) < 3000) readings.add(first);
        if ((runs[1] ? ru : en).rank.get(last) < 3000) readings.add(last);
      }
      if (cautious && !readings.size) return null;
      if (foreign > 2) return readings.size === 1 ? [...readings][0] : null;
      const toRu = count === foreign, pattern = toRu ? /[a-z]/g : /[а-яё]/g;
      const side = toRu ? ru : en;
      const latin = "aceopxy", russian = "асеорху";
      const visual = ch => (toRu ? russian : latin)[(toRu ? latin : russian).indexOf(ch)] ?? ch;
      const candidates = [word.replace(pattern, switchLayout), word.replace(pattern,visual)];
      if (toRu) candidates.push(word.replace(pattern,ch => "абцдефгхийклмнопкрстуввхыз"[ch.charCodeAt(0)-97]));
      for (const candidate of candidates) {
        if (side.rank.get(candidate.replaceAll("ё","е")) < p.candCap) readings.add(candidate);
      }
      return readings.size === 1 ? [...readings][0] : null;
    }

    // The probabilistic filter is only used to protect the source.
    function rareLayout(target,source,switched) {
      if (source.length < 6 || source.length > 24 || target.never.has(switched) ||
          !(target.isRu ? /[^aeiou]{4}/ : /[^аеёиоуыэюя]{4}/).test(source)) return null;
      const exact = target.rare(switched);
      if (exact) return exact;
      // Some imperative forms have only a plural or reflexive entry.
      if (target.isRu && /[ьйи]$/.test(switched) &&
          (target.rare(switched+"те") || target.rare(switched+"ся") && target.rare(switched+"тесь")))
        return switched;
      return null;
    }

    function tryEnding(text, start, end, layoutEnabled, ignored, dictionaryOnly, vocabulary, typos, preserve, mode, infinitiveAfter, followers, known, shortWords) {
      const before = text.slice(start, end);
      const lower = before.toLowerCase();
      const lowerCanon = lower.replaceAll("ё", "е");
      const isRu = isAllRuCanon(lowerCanon), isEn = isAllLatin(lower);
      if (!isRu && !isEn) return null;

      function layoutWord(target, sw) {
        if (ignored.has(sw)) return null;
        if (target.layoutSet.has(sw)) return sw;
        if (!dictionaryOnly && mode !== "cautious" && (before === lower ||
            sentenceStart(text,start) && lu.test(before[0]) && before.slice(1) === lower.slice(1))) {
          if (target.isRu && before === lower && lower.length === 5 && !target.never.has(sw) && !/[aeiou]/.test(lower)) {
            const shortForm = target.rare(sw);
            if (shortForm && !ignored.has(shortForm)) return shortForm;
          }
          const rare = rareLayout(target,lower,sw);
          if (rare && !ignored.has(rare)) return rare;
          if (!target.isRu && before === lower && (lower.length === 2 || lower.length === 3) && shortWords.has(sw) &&
              !shortWords.has(lower) && !known.has(lower)) {
            let prior = precedingWord(text,start);
            if (!prior || ignored.has(prior) || text.slice(start-prior.length-1,start-1) !== prior) return null;
            if (lower.length === 2) {
              if (!["me","it"].includes(sw) || prior.length < 4 || !en.rank.has(prior)) return null;
              return en.rare(prior.replace(/e$/,"")+"ing") ? sw : null;
            }
            if (prior.length === 1 && start > 2 && shortWords.has(switchLayout(prior))) prior = precedingWord(text,start-2);
            if (prior.length >= 4 && en.rank.has(prior) && !ru.rare(lower+"а") && !ru.rare(lower+"и") &&
                !ru.rare(lower+"ы") && !lexData.candRu.startsWith(lower) && !lexData.candRu.includes("\n"+lower)) return sw;
          }
        }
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
        } else if (isRu && lower.length >= 2 && !isKnown(ru, lowerCanon) && !ru.never.has(lowerCanon)) {
          const sw = switchLayout(lowerCanon).toLowerCase();
          const fixed = isAllLatin(sw) && layoutWord(en,sw);
          if (fixed) {
            const e = withCase(start, before, fixed);
            if (e) return e;
          }
        }
      }

      if (dictionaryOnly || lu.test(before[0]) && (before.length <= 5 || !sentenceStart(text,start))) return null;
      const side = isRu ? ru : en;
      const left = precedingWord(text,start);
      if (mode !== "cautious" && before === lower && left &&
          !ignored.has(left) && !ignored.has(left+" "+lower)) {
        const word = matchFollower(side,followers.get(left),lower,vocabulary,known);
        if (word) return ignored.has(word) ? null : {start,before,after:word};
        if (isRu && lower.length >= 6 && lower.length <= 24 && /[ль]$/.test(lower) &&
            !isKnown(ru,lowerCanon) && !ru.never.has(lowerCanon) && !vocabulary.has(lower)) {
          let verb = ["мы","вы","они"].includes(left) && /[аеёиоуыэюя]ил$/.test(lower) ? lower.slice(0,-2)+"ли" : null;
          if (infinitiveAfter?.includes(left) && /[аеёиоуыэюя]ь$/.test(lower)) verb = lower.slice(0,-1)+"ть";
          if (verb && (ru.rank.has(verb) || vocabulary.has(verb)))
            return ignored.has(verb) ? null : {start,before,after:verb};
        }
      }
      if (isRu && !ignored.has(left) && !ignored.has(left+" "+lower) &&
          infinitiveAfter?.includes(left)) {
        const infinitive = lower.endsWith("ч") ? lower+"ь" :
          /[аяеи]тся$/.test(lower) ? lower.slice(0,-2)+"ься" : "";
        if (infinitive && (ru.rank.has(infinitive) || vocabulary.has(infinitive)) && !ignored.has(infinitive))
          return withCase(start,before,infinitive);
      }

      const prose = left && (isRu ? isAllRuCanon(left.replaceAll("ё","е")) : isAllLatin(left)) &&
        (isKnown(side,left.replaceAll("ё","е")) || known.has(left) || vocabulary.has(left) || left.length<=3);
      let best = suggest(side,lowerCanon,vocabulary,false,mode,null,prose);
      if (best && !ignored.has(best) && lower.includes("ё")) best = side.rare(best) ?? best;
      if (!best || ignored.has(best) || (isRu && weakForm(text,start,lower,best))) return null;
      return withCase(start, before, best);
    }

    const built = { ru, en, isKnown, suggest, tryLayoutFull, tryEnding, mixedLetters, prefixes: layoutPrefixes(ru.layoutSet) };
    if (genericCache) genericCache.set(lexData, built);
    return built;
  }

  const emphasis = word => word.length <= 6 && /([aeiouyаеёиоуыэюя])\1\1/u.test(word);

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
    const shortWords = new Set(rules.shortWords || []);
    const starts = new Set(rules.wordStarts || []), ends = new Set(rules.wordEnds || []);

    const cues = new Map();
    for (const group of rules.cues || []) {
      const choices = group.right.split(" ");
      for (const left of group.left.split(" "))
        cues.set(left,[...(cues.get(left)||[]),...choices]);
    }

    const calendar = new Map();
    for (const group of rules.calendar || []) {
      const forms = group.right.split(" ");
      for (const cue of group.left.split(" ")) calendar.set(cue,[...(calendar.get(cue)||[]),forms]);
    }

    // A title-cased English weekday needs a time cue and a unique one-edit match.
    function calendarWord(text,start,before,word) {
      if (start<2 || word.length<4 || word.length>16 || ![" ","\u00a0"].includes(text[start-1])) return null;
      let left=precedingWord(text,start);
      if (!left) {
        let pos=start-1;
        while (pos>0 && start-pos<=2 && /[0-9]/.test(text[pos-1])) pos--;
        const day=Number(text.slice(pos,start-1));
        if (!canStart(text,pos) || day<1 || day>31) return null;
        left="#";
      }
      if (!calendar.has(left) || before.slice(1)!==word.slice(1)) return null;
      const canonical=word.replaceAll("ё","е"), ru=/^[а-я]+$/.test(canonical);
      if (ru ? before!==word : !/^[a-z]+$/.test(word)) return null;
      const side=ru ? generic.ru : generic.en;
      if (known.has(word) || shortWords.has(word) || vocabulary.has(word) ||
          side.never.has(canonical) || generic.isKnown(side,canonical)) return null;
      const prior=["or","and","или","и"].includes(left) ? precedingWord(text,start-1-left.length) : null;
      let result=null;
      for (const forms of calendar.get(left)) {
        if (forms.includes(word)) return null;
        if (prior!==null && !forms.includes(prior)) continue;
        for (const target of forms) {
          if (target.length<5 || target[0]!==word[0] || Math.abs(target.length-word.length)>1) continue;
          let i=1;
          while (i<word.length && word[i]===target[i]) i++;
          if (i===Math.min(word.length,target.length)) continue;
          const fits=target.length>word.length ? word.slice(i)===target.slice(i+1) :
            target.length<word.length ? word[i]===word[i-1] && word.slice(i+1)===target.slice(i) :
            i+1<word.length && word[i]===target[i+1] && word[i+1]===target[i] && word.slice(i+2)===target.slice(i+2) ||
            word.length>=6 && side.adj.get(word[i])?.has(target[i]) && word.slice(i+1)===target.slice(i+1);
          if (!fits) continue;
          if (result && result!==target) return null;
          result=target;
        }
      }
      if (!result) return null;
      // A blocked calendar match must not fall through to a generic replacement.
      const blocked=ignored.has(left) || protectedTerms.has(left) || ignored.has(left+" "+word) ||
        ignored.has(result) || protectedTerms.has(result);
      return blocked ? "" : result;
    }

    // A cue narrows the candidate set, but cannot override names, identifiers,
    // known words or explicit exceptions. A tie leaves the decision to the user.
    function byContext(text,start,word) {
      if (word.length < 3 || word.length > 16 || !/^(?:[а-яё]+|[a-z]+|по-[а-яё]+)$/.test(word)) return null;
      const ru = /^[а-яё]/.test(word), side = ru ? generic.ru : generic.en;
      const canon = word.replaceAll("ё","е");
      if (known.has(word) || shortWords.has(word) || vocabulary.has(word) ||
          side.never.has(canon) || generic.isKnown(side,canon) || word.length===3 && side.rare(canon,true)) return null;
      let left = precedingWord(text,start);
      if (!left && start >= 4 && text[start-1] === " ") {
        const match = text.slice(Math.max(0,start-14),start-1).match(/(?:^|\s)([a-z]+['’]t)$/i);
        if (match) left = match[1].replace("’","'").toLowerCase();
      }
      if (left && (ignored.has(left) || ignored.has(left+" "+word) || protectedTerms.has(left))) return null;
      const initial = sentenceStart(text,start);
      const allowed = candidate => !ignored.has(candidate) && !protectedTerms.has(candidate);
      if (ru && word.length>5 && /[длнрс]тся$/.test(word) && !rules.infinitiveAfter?.includes(left)) {
        const verb=side.rare(word.slice(0,-3)+"ется");
        if (verb && allowed(verb)) return verb;
      }
      if (ru && word.endsWith("ься") && rules.infinitiveAfter?.includes(left)) {
        const verb = word.slice(0,-3)+"ться";
        if (side.rare(verb.replaceAll("ё","е")) && allowed(verb)) return verb;
      }
      if (ru && word.length >= 7 && /[её]ься$/.test(word) && left && !rules.infinitiveAfter?.includes(left)) {
        const verb = word.slice(0,-3)+"тся";
        if (side.rare(verb.replaceAll("ё","е")) && allowed(verb)) return verb;
      }
      if (ru && word.length>=7 && word.endsWith("сь") && word.at(-4)==="л" && "аеёиоуыэюя".includes(word.at(-5)) &&
          /(?:а|я|ость|ись|знь|дь|чь)$/.test(left) && side.adj.get(word.at(-3))?.has("а")) {
        const verb=word.slice(0,-3)+"ась";
        if (side.rare(verb.replaceAll("ё","е")) && allowed(verb)) return verb;
      }
      const compound=word.startsWith("по-");
      const pool=compound ? ["по-моему","по-твоему","по-нашему","по-вашему","по-русски","по-английски","по-другому","по-прежнему"] :
          cues.get(initial?"^":left);
      if (!pool || initial && !compound && (word.length<4 || word.length>7)) return null;
      let result=null;
      for (const target of pool) {
        if (Math.abs(word.length-target.length)>1 ||
            word.length===3 && target.length>3 && word.at(-1)!==target.at(-1)) continue;
        const canSwapFirst=!initial && target.length===word.length && word.slice(2)===target.slice(2) &&
            word[1]===target[0] && word[0]===target[1];
        if (word[0]!==target[0] && !canSwapFirst) continue;
        let i=0;
        while (i<word.length && word[i]===target[i]) i++;
        if (i>=Math.min(word.length,target.length)) continue;
        let fits;
        if (target.length>word.length)
          fits=(word.length>3 || !ru || "аеёиоуыэюя".includes(target[i])) && word.slice(i)===target.slice(i+1);
        else if (target.length<word.length)
          fits=word[i]===word[i-1] && word.slice(i+1)===target.slice(i);
        else
          fits=(word.length>=4 || !initial) && ((word[i+1]===target[i] && word[i]===target[i+1] && word.slice(i+2)===target.slice(i+2)) ||
            ((compound || word.length>=5 || !initial && i>0) && side.adj.get(word[i])?.has(target[i]) && word.slice(i+1)===target.slice(i+1)));
        if (!fits) continue;
        if (result && result!==target) return null;
        result=target;
      }
      return result && allowed(result) ? result : null;
    }

    function contraction(text,start,end,copied) {
      if (settings.dictionaryOnly || settings.mode==="cautious" || start<=copied || !["'","’"].includes(text[start-1])) return null;
      const suffix=text.slice(start,end);
      const subjects={s:["he","she","it","that","what","who","there","here","where","how","when","why","let"],
        re:["you","they","we"],ve:["you","they","we"],ll:["you","they","we","she","he","it","that"],d:["you","they","we","she","he","it"]};
      if (!Object.hasOwn(subjects,suffix)) return null;
      let pos=start-1;
      while (pos>copied && start-pos<10 && /[a-z]/.test(text[pos-1])) pos--;
      if (!canStart(text,pos)) return null;
      const stem=text.slice(pos,start-1), before=text.slice(pos,end);
      if (ignored.has(stem) || ignored.has(before) || protectedTerms.has(stem) || protectedTerms.has(before) || personal.has(before) || emphasis(stem)) return null;
      const clean=stem.replace(/([a-z])\1/,"$1"), after=clean+text.slice(start-1,end);
      return clean!==stem && subjects[suffix].includes(clean) && !ignored.has(after) ? {start:pos,before,after}:null;
    }

    // Whitespace repairs require dictionary evidence on both sides. Never
    // reinterpret two ordinary words as one or split a known word.
    function proseEdit(text,start,end,copied) {
      const before = text.slice(start,end), word = before.toLowerCase();
      if (word.length > 24 || before !== word && (!sentenceStart(text,start) || before === before.toUpperCase())) return null;
      const side = /^[а-яё]+$/.test(word) ? generic.ru : /^[a-z]+$/.test(word) ? generic.en : null;
      if (!side) return null;
      const blocked = w => ignored.has(w) || protectedTerms.has(w) || personal.has(w) || preserve.has(w) || side.never.has(w);
      const valid = w => shortWords.has(w) || known.has(w) || vocabulary.has(w) || generic.isKnown(side,w.replaceAll("ё","е"));
      const common = w => shortWords.has(w) || known.has(w) || side.rank.get(w.replaceAll("ё","е")) < 12000;
      const left = precedingWord(text,start);
      const prev = start-left.length-1;
      if (left && prev >= copied && text[start-1] === " " && before === word && left.length+word.length >= 4 &&
          (word.length > 1 || !valid(left)) &&
          text.slice(prev,start-1) === left && !blocked(left) && !blocked(word) && !blocked(left+word) &&
          side.rank.get((left+word).replaceAll("ё","е")) < 16000 && !(valid(left) && valid(word)))
        return {start:prev,before:text.slice(prev,end),after:left+word};
      if (word.length < 4 || valid(word) || blocked(word)) return null;
      const title = before !== word;
      if (title && before.slice(1) !== word.slice(1) &&
          !(word[0] === word[1] && before[0] === before[1] && before.slice(2) === word.slice(2))) return null;
      const fix = after => ({start,before,after:title ? after[0].toUpperCase()+after.slice(1) : after});
      const inProse = left && side.isRu === /[а-яё]/.test(left[0]) && valid(left) && !blocked(left);
      if ((title || inProse) && /(.)\1\1/.test(word)) return null;
      if (title || inProse) {
        let found = null;
        let pos = 0;
        for (let i=1;i<word.length;i++) {
          const repeat = word[i] === word[i-1];
          if (repeat ? i === word.length-1 || i === 1 && /^вв[еиёя]/.test(word) : title && word.length <= 5) continue;
          const candidate = repeat ? word.slice(0,i)+word.slice(i+1)
            : word.slice(0,i-1)+word[i]+word[i-1]+word.slice(i+1);
          if (!common(candidate) && !side.rank.has(candidate.replaceAll("ё","е"))) continue;
          if (found && found !== candidate) return null;
          found = candidate;
          pos = i;
        }
        if (found) {
          if (blocked(found)) return null;
          if (found.length !== word.length) {
            for (const letter of side.adj.get(word[pos]) || []) {
              for (const j of [pos-1,pos]) {
                if (j && side.rank.has(word.slice(0,j)+letter+word.slice(j+1))) return null;
              }
            }
          } else {
            // A swap may hide a missing letter in a different inflection.
            for (let j=Math.max(pos-1,1);j<=pos+1 && j<word.length;j++)
              for (const ch of side.alpha)
                if (side.rank.has(word.slice(0,j)+ch+word.slice(j))) return null;
          }
          return fix(found);
        }
      }
      if (word.length < 5 || title && before.slice(1) !== word.slice(1)) return null;
      let pair = null;
      for (let i=2;i<=word.length-2;i++) {
        const a=word.slice(0,i), b=word.slice(i);
        if (!(starts.has(a) && common(b) || inProse && ends.has(b) && common(a)) || blocked(a) || blocked(b)) continue;
        if (pair) return null;
        pair = a+" "+b;
      }
      if (!pair || generic.suggest(side,word,vocabulary,false,settings.mode) ||
          generic.suggest(side,word,vocabulary,true,settings.mode)) return null;
      return fix(pair);
    }

    function matchWord(text, end, copied) {
      if (end <= copied) return null;
      if (end < text.length && !isWs(text[end])) {
        if (!closing.has(text[end])) return null;
        if (end + 1 < text.length && !isWs(text[end + 1]) && !closing.has(text[end + 1])) return null;
      }

      let start = end;
      while (start > copied && end - start < 96 && tokenChar.test(text[start - 1])) start--;

      const contracted=contraction(text,start,end,copied);
      if (contracted) return contracted;
      if (layoutEnabled && start > copied && layoutPunct.has(text[start - 1])) {
        let full = start;
        while (full > copied && end - full < 96 && (letter.test(text[full - 1]) || layoutPunct.has(text[full - 1]))) full--;
        const candidate = text.slice(full, end).toLowerCase();
        if (canStart(text, full) && !ignored.has(candidate) && wrongLayout.has(candidate)) {
          const after = withCase(full, text.slice(full, end), wrongLayout.get(candidate));
          if (after) return after;
        }
        if (generic && canStart(text, full) && !ignored.has(candidate)) {
          const candidateWord = generic.tryLayoutFull(candidate,
            !settings.dictionaryOnly && settings.mode !== "cautious" && text.slice(full,end) === candidate);
          if (candidateWord && !ignored.has(candidateWord) && !protectedTerms.has(candidate) && !personal.has(candidate)) {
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

      if (emphasis(lower) || preserve.has(lower) || protectedTerms.has(lower)) return null;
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
        if (settings.dictionaryOnly || before !== lower) return null;
        const pairs = context.get(lower);
        if (pairs["^"] && sentenceStart(text,start))
          return settings.mode === "cautious" || ignored.has(pairs["^"]) ? null : {start,before,after:pairs["^"]};
        if (start < 2 || ![" ","\u00a0"].includes(text[start - 1])) return null;
        let prev = start - 1;
        while (prev > 0 && start - prev < 48 && letter.test(text[prev - 1])) prev--;
        if (prev === start - 1 || !canStart(text, prev)) return null;
        const left = text.slice(prev, start - 1).toLowerCase();
        if (ignored.has(left) || ignored.has(text.slice(prev, end).toLowerCase())) return null;
        let value = pairs[left] ?? (sentenceStart(text,prev) ? pairs["^" + left] : null);
        if (!value) {
          const earlier = precedingWord(text,prev);
          if (earlier && !ignored.has(earlier)) value = pairs[earlier+" "+left];
        }
        return typeof value === "string" && !ignored.has(value) ? { start, before, after: value } : null;
      }
      if (generic && !settings.dictionaryOnly && settings.mode !== "cautious") {
        const date=calendarWord(text,start,before,lower);
        if (date!==null) return date ? withCase(start,before,date) : null;
        const repair=before===lower && byContext(text,start,lower);
        if (repair) return {start,before,after:repair};
        const prose = proseEdit(text,start,end,copied);
        if (prose) return prose;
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
        if (layoutEnabled && lower.length >= 5 && lower.length <= 24 && /[a-z]/.test(lower) && /[а-яё]/.test(lower)) {
          const restored = generic.mixedLetters(lower,settings.mode === "cautious");
          return !restored || ignored.has(restored) ? null : {start,before,after:restored};
        }
      }
      return generic ? generic.tryEnding(text, start, end, layoutEnabled, ignored, settings.dictionaryOnly, vocabulary, typos, preserve,settings.mode,rules.infinitiveAfter,followers,known,shortWords) : null;
    }

    // Comma, period, semicolon and ] can still be letters in a Russian word.
    function pending(item, mark) {
      if (mark === "." || mark === ":") return true;
      if (!layoutEnabled || !layoutBoundaries.has(mark) || personal.has(item.before.toLowerCase())) return false;
      const keys = item.before.toLowerCase() + mark;
      return prefixes.has(keys) || generic?.prefixes.has(keys);
    }

    // Resolve ambiguous short fragments only when the next word confirms
    // a layout run. Returning one span also preserves one-step undo.
    function supportedOnset(prefix,word) {
      if (word.length < 4) return false;
      if (/^(я|ты|мы|он|вы) (не|про|за|на|из|по)$/.test(prefix)) return true;
      if (prefix === "не") return /(ться|ется|ится|ешь|ишь|ать)$/.test(word);
      if (["на","по"].includes(prefix)) return /[еуию]$/.test(word);
      if (["из","до","от"].includes(prefix)) return /[аяыи]$/.test(word);
      return false;
    }

    function extendLayout(text,anchor) {
      if (!layoutEnabled || settings.dictionaryOnly || settings.mode === "cautious" ||
          anchor.start < 2 || anchor.before.length < 3 || anchor.before.length > 24 ||
          personal.has(anchor.before) || ignored.has(anchor.after) ||
          anchor.before !== anchor.before.toLowerCase() ||
          switchLayout(anchor.before) !== anchor.after.replaceAll("ё","е")) return anchor;

      const toRussian = !/^[a-z]/.test(anchor.after);
      let {start,after} = anchor;
      for (let count = 0; count < 3 && start >= 2 && text[start-1] === " "; count++) {
        const word = precedingWord(text,start), prev = start-word.length-1;
        if (!word || word.length > 3 || text.slice(prev,start-1) !== word ||
            /^[a-z]/.test(word) !== toRussian || shortWords.has(word) || known.has(word) ||
            preserve.has(word) || context.has(word) || typos.has(word) ||
            ignored.has(word) || personal.has(word) || protectedTerms.has(word)) break;
        const switched = switchLayout(word);
        if (!shortWords.has(switched) || ignored.has(switched)) break;
        // A three-letter source may be a noun stem missing from the short list.
        if (word.length === 3 && generic && (toRussian
            ? generic.en.rare(word+"s") || generic.en.rare(word+"ed")
            : generic.ru.rare(word+"а") || generic.ru.rare(word+"и") || generic.ru.rare(word+"ы"))) break;
        after = switched + " " + after;
        start = prev;
      }
      if (start === anchor.start) return anchor;
      const firstLength = after.indexOf(" ");
      if (!sentenceStart(text,start) || (firstLength === 1 || toRussian && firstLength === 2) &&
          !(toRussian && supportedOnset(after.slice(0,-anchor.after.length-1),anchor.after))) {
        const left = precedingWord(text,start);
        if (!left || /^[a-z]/.test(left) === toRussian || !(shortWords.has(left) || known.has(left) ||
            (toRussian ? generic?.ru.rank.has(left.replaceAll("ё","е")) : generic?.isKnown(generic.en,left)))) return anchor;
      }
      const before = text.slice(start,anchor.start+anchor.before.length);
      return ignored.has(before) || ignored.has(after) ? anchor : {start,before,after};
    }

    function endingAt(text, end) {
      // The next keystroke disambiguates prose from domains, filenames and ports.
      if (end <= 0 || text[end] === "." || text[end] === ":") return null;
      const edit = matchWord(text, end, 0);
      if (edit) return pending(edit, text[end]) ? null : extendLayout(text,edit);
      const previous = text[end - 1];
      if ((previous !== ":" && !layoutBoundaries.has(previous)) ||
          (end < text.length && !isWs(text[end]) && !closing.has(text[end]))) return null;
      let cut = end - 1;
      if (previous === ".") while (cut && end - cut < 3 && text[cut - 1] === ".") cut--;
      if (previous === "." && end-cut === 2 && layoutEnabled && !settings.dictionaryOnly && settings.mode !== "cautious") {
        const dual = matchWord(text,cut+1,0);
        if (dual && dual.after.endsWith("ю") && switchLayout(dual.before) === dual.after &&
            !ignored.has(dual.before.toLowerCase()+".")) {
          const span = extendLayout(text,dual);
          return {start:span.start, before:span.before+".", after:span.after+"."};
        }
      }
      const shorter = matchWord(text, cut, 0);
      const marks = text.slice(cut,end);
      if (!shorter || !pending(shorter, previous) || ignored.has(shorter.before.toLowerCase() + marks)) return null;
      const span = extendLayout(text,shorter);
      return { start: span.start, before: span.before + marks, after: span.after + marks };
    }

    const autoSwap = settings.personalAuto === true && settings.learn === true && settings.profile &&
      !settings.dictionaryOnly && settings.mode !== "cautious";
    function edit(text, caret = text.length, previousWidth = 0) {
      if (caret <= 0 || caret > text.length) return null;
      let end = caret - 1;
      if (text[end] === "\n" && end > 0 && text[end - 1] === "\r") end--;
      const found = endingAt(text, end);
      // Promote only a safe spelling hint, after the normal engine has declined.
      if (!found && autoSwap && (isWs(text[end]) ||
          (closing.has(text[end]) && (end+1 === text.length || isWs(text[end+1]))))) {
        const hint = hintAt(text,caret,previousWidth);
        if (hint && hint.before.length >= 6 && hint.before === hint.before.toLowerCase() &&
            !pending(hint,text[end]) && settings.profile.frequentSwap(hint.before,hint.after)) return hint;
      }
      return !found || !found.after || found.after === found.before || protectedContext(text, found.start, previousWidth)
        ? null : found;
    }

    // A comma between Latin keys can itself be a Russian letter (cgfcb,j).
    edit.proseComma = (text,start,left,right) => {
      const words = [left.toLowerCase(),right.toLowerCase()];
      if (protectedContext(text,start) || ignored.has(words.join(",")) ||
          words.some(w => protectedTerms.has(w) || ignored.has(w) || personal.has(w) || preserve.has(w))) return false;
      return /[а-яё]/iu.test(left+right) || words.every(w => generic?.en.rank.has(w) || typos.has(w));
    };

    edit.hint = (text, caret = text.length, previousWidth = 0) =>
      settings.hints === false ? null : hintAt(text,caret,previousWidth);
    const hintAt = (text,caret,previousWidth) => {
      if (settings.dictionaryOnly || caret < 2 || caret > text.length) return null;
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
        if (emphasis(word) || protectedTerms.has(word) || ignored.has(word) ||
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
              !["had","that","очень","very","быстро","чуть","еле","ага","угу","ладно","ну","yeah","yes","okay","hey","bye","wow"].includes(word)) value = word;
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
