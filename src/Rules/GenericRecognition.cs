using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Untypo.Rules;

public sealed partial class CorrectionEngine
{
    private sealed record GenericParams(
        int CandCap, int LayoutCap, int MinLen, int MaxLen,
        int CDel, int CTrans, int CSubk, int CSubv, int CInsk, int CInsn,
        int DupInsPenalty, int Margin, int MaxScore);

    private sealed record GenericLexiconData(
        GenericParams Params, string CandRu, string CandEn, string NeverRu, string NeverEn,
        int BloomBitsRu, int BloomBitsEn, int BloomK, string KnownRuBloom, string KnownEnBloom);

    private static readonly GenericEngine? Generic = GenericEngine.Load();

    private sealed class GenericSide
    {
        public required bool IsRu { get; init; }
        public required string[] Cand { get; init; }
        public required Dictionary<string, int> Rank { get; init; }
        public required HashSet<string> LayoutSet { get; init; }
        public required byte[] BloomBytes { get; init; }
        public required int BloomBits { get; init; }
        public required HashSet<string> Never { get; init; }
        public required Dictionary<char, HashSet<char>> Adj { get; init; }
        public required string Alpha { get; init; }
        public required string[] AlphaStrings { get; init; }
        public required ILookup<(int,char,char),string> ByEdges { get; init; }

        public bool InBloom(string w, int k)
        {
            uint h1 = BloomHash32(w, 0), h2 = BloomHash32(w, 0x9E3779B9u);
            if (h2 == 0) h2 = 1;
            for (int i = 0; i < k; i++)
            {
                uint pos = unchecked(h1 + (uint)i * h2) % (uint)BloomBits;
                if ((BloomBytes[pos >> 3] & (1 << ((int)pos & 7))) == 0) return false;
            }
            return true;
        }

        public bool IsKnown(string w, int k) => Rank.ContainsKey(w) || InBloom(w, k);
    }

    private sealed class GenericEngine
    {
        private readonly GenericParams _p;
        private readonly GenericSide _ru, _en;
        public IEnumerable<string> RussianLayout => _ru.LayoutSet;
        private readonly int _bloomK;
        private static readonly string[] EnSufs = { "es", "s", "ed", "ing" };

        private GenericEngine(GenericLexiconData data)
        {
            _p = data.Params;
            _bloomK = data.BloomK;
            _ru = MakeSide(true, data.CandRu, data.NeverRu, data.KnownRuBloom, data.BloomBitsRu, data.Params.LayoutCap);
            _en = MakeSide(false, data.CandEn, data.NeverEn, data.KnownEnBloom, data.BloomBitsEn, data.Params.LayoutCap);
        }

        public static GenericEngine? Load()
        {
            using var resource = typeof(CorrectionEngine).Assembly.GetManifestResourceStream("lexicon.json.gz");
            if (resource is null) return null;
            using var gzip = new GZipStream(resource, CompressionMode.Decompress);
            var data = JsonSerializer.Deserialize<GenericLexiconData>(gzip,
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!;
            return new GenericEngine(data);
        }

        private GenericSide MakeSide(bool isRu, string candText, string neverText, string bloomB64, int bits, int layoutCap)
        {
            var cand = candText.Split('\n');
            var rank = new Dictionary<string, int>(cand.Length, StringComparer.Ordinal);
            for (int i = 0; i < cand.Length; i++) rank[cand[i]] = i;
            var adj = MakeAdjacency(isRu);
            string alpha = isRu ? "абвгдежзийклмнопрстуфхцчшщъыьэюя" : "abcdefghijklmnopqrstuvwxyz";
            return new GenericSide
            {
                IsRu = isRu,
                Cand = cand,
                ByEdges = cand.Take(_p.CandCap).Concat(Words.Vocabulary)
                    .Where(w => w.Length is >= 8 and <= 17 && (isRu ? IsAllRuCanon(w) : IsAllLatin(w)))
                    .Distinct().ToLookup(w => (w.Length,w[0],w[^1])),
                Rank = rank,
                LayoutSet = new HashSet<string>(cand.Take(Math.Min(layoutCap, cand.Length)), StringComparer.Ordinal),
                BloomBytes = Convert.FromBase64String(bloomB64),
                BloomBits = bits,
                Never = new HashSet<string>(neverText.Split('\n', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal),
                Adj = adj,
                Alpha = alpha,
                AlphaStrings = alpha.Select(ch => ch.ToString()).ToArray()
            };
        }

        public bool Common(string word) => _ru.Rank.GetValueOrDefault(word, int.MaxValue) < 3000 ||
            _en.Rank.GetValueOrDefault(word, int.MaxValue) < 3000;

        public bool TryLayoutFull(string fullLower, out string after)
        {
            foreach (string seg in fullLower.Split('.'))
                if (seg.Length >= 3 && IsAllLatin(seg) && _en.IsKnown(seg, _bloomK))
                {
                    after = "";
                    return false;
                }
            string sw = SwitchLayout(fullLower).Replace('ё', 'е');
            if (sw.Length < 3 || sw.Length > 24 || !IsAllRuCanon(sw) || !_ru.LayoutSet.Contains(sw))
            {
                after = "";
                return false;
            }
            after = sw;
            return true;
        }

        // Only one missing interior letter may remain after undoing a swap.
        private static bool MissingInside(ReadOnlySpan<char> shorter, ReadOnlySpan<char> longer)
        {
            int i = 1;
            while (i < shorter.Length && shorter[i] == longer[i]) i++;
            return i < shorter.Length && shorter[i..].SequenceEqual(longer[(i+1)..]);
        }

        // Also recover an extra adjacent key and a separate adjacent substitution.
        // Keep both ends, require a unique result and prefer common short targets.
        private string? ExtraAndNeighbor(GenericSide side, string word, string? found)
        {
            if (word.Length < 7) return found;
            int cap = word.Length == 7 ? Math.Min(5000,_p.CandCap) : _p.CandCap;
            string? match = null;
            for (int i=1; i<word.Length-1; i++)
            {
                if (!side.Adj.TryGetValue(word[i],out var near) ||
                    !(near.Contains(word[i-1]) || near.Contains(word[i+1]))) continue;
                var rest = word.Remove(i,1).ToCharArray();
                for (int j=1; j<rest.Length-1; j++)
                {
                    char original = rest[j];
                    if (j == i-1 || j == i || !side.Adj.TryGetValue(original,out var options)) continue;
                    foreach (char letter in options)
                    {
                        rest[j] = letter;
                        var candidate = new string(rest);
                        if (!side.Rank.ContainsKey(candidate)) continue;
                        if (match != null && match != candidate) return null;
                        match = candidate;
                    }
                    rest[j] = original;
                }
            }
            if (match == null) return found;
            if (found != null) return found == match ? found : null;
            return side.Rank[match] < cap ? match : null;
        }

        // Two swaps, or one swap plus a repeated or missing key.
        // Never search all possible pairs of substitutions on a typing thread.
        private string? TwoSlips(GenericSide side, string word)
        {
            if (word.Length < 6 || word.Length > 16) return null;
            string? found = null;
            var chars = word.ToCharArray();
            var longer = side.ByEdges[(word.Length+1,word[0],word[^1])];
            for (int i = 0; i < chars.Length - 1; i++)
            {
                if (chars[i] == chars[i + 1]) continue;
                (chars[i], chars[i + 1]) = (chars[i + 1], chars[i]);
                if (i > 0 && i + 2 < chars.Length)
                {
                    foreach (var candidate in longer)
                    {
                        if (!MissingInside(chars,candidate)) continue;
                        if (found != null && found != candidate) return null;
                        found = candidate;
                    }
                }
                for (int j = 0; j < chars.Length - 1; j++)
                {
                    if (Math.Abs(i - j) < 2) continue;
                    string candidate;
                    if (chars[j] == chars[j + 1])
                    {
                        if (word.Length < 7 || (j > 0 && chars[j - 1] == chars[j]) ||
                            (j + 2 < chars.Length && chars[j + 2] == chars[j])) continue;
                        candidate = new string(chars).Remove(j, 1);
                    }
                    else
                    {
                        if (j < i) continue;
                        (chars[j], chars[j + 1]) = (chars[j + 1], chars[j]);
                        candidate = new string(chars);
                        (chars[j], chars[j + 1]) = (chars[j + 1], chars[j]);
                    }
                    if (!side.Rank.TryGetValue(candidate, out int rank) || rank >= _p.CandCap) continue;
                    if (found != null && found != candidate) return null;
                    found = candidate;
                }
                (chars[i], chars[i + 1]) = (chars[i + 1], chars[i]);
            }
            return ExtraAndNeighbor(side,word,found);
        }

        public string? Suggest(GenericSide side, string wIn, CorrectionMode mode, bool hintOnly = false)
        {
            string w = wIn.Replace('ё', 'е');
            int n = w.Length;
            if (n < _p.MinLen || n > _p.MaxLen || side.Never.Contains(w) ||
                side.IsKnown(w, _bloomK) || Words.Vocabulary.Contains(w)) return null;
            bool cautious = mode == CorrectionMode.Cautious, aggressive = mode == CorrectionMode.Aggressive;
            if (side.IsRu && n >= 6 && (w.EndsWith("еш", StringComparison.Ordinal) ||
                w.EndsWith("иш", StringComparison.Ordinal)) && side.IsKnown(w + "ь", _bloomK))
                return hintOnly ? null : w + "ь";
            if (!side.IsRu)
            {
                foreach (string suf in EnSufs)
                {
                    if (w.EndsWith(suf, StringComparison.Ordinal) && n - suf.Length >= 4 &&
                        side.IsKnown(w[..(n - suf.Length)], _bloomK))
                        return null;
                }
            }

            var found = new Dictionary<string, int>(StringComparer.Ordinal);
            string? rare = null;
            bool multipleRare = false;
            void Add(string c, int ec)
            {
                // A less frequent inflection is a last resort only for an interior key slip.
                if (ec == _p.CSubk && n >= 7 && c[0] == w[0] && c[^1] == w[^1] &&
                    side.Rank.TryGetValue(c,out int rank) && rank >= _p.CandCap)
                {
                    multipleRare |= rare != null && c != rare;
                    rare = c;
                }
                if ((!side.Rank.TryGetValue(c, out int r) || r >= _p.CandCap) &&
                    !(side.IsRu && c[0] == w[0] && c[^1] == w[^1] && Words.Vocabulary.Contains(c))) return;
                if (!found.TryGetValue(c, out int prev) || ec < prev) found[c] = ec;
            }

            for (int i = 0; i < n; i++)
                Add(w.Remove(i, 1), _p.CDel);
            for (int i = 0; i < n - 1; i++)
                if (w[i] != w[i + 1])
                {
                    var sb = new StringBuilder(w);
                    (sb[i], sb[i + 1]) = (sb[i + 1], sb[i]);
                    Add(sb.ToString(), _p.CTrans);
                }
            for (int i = 0; i < n; i++)
            {
                char orig = w[i];
                string prefix = w[..i], suffix = w[(i + 1)..];
                if (side.Adj.TryGetValue(orig, out var neighbors))
                    foreach (char ch in neighbors)
                        Add(prefix + ch.ToString() + suffix, _p.CSubk);
                if (side.IsRu)
                {
                    string group = orig switch
                    {
                        'а' or 'о' => "ао",
                        'е' or 'и' or 'ы' => "еиы",
                        _ => ""
                    };
                    foreach (char ch in group)
                        if (ch != orig) Add(prefix + ch.ToString() + suffix, _p.CSubv);
                }
            }
            for (int i = 0; i <= n; i++)
            {
                HashSet<char>? prevAdj = i > 0 ? side.Adj.GetValueOrDefault(w[i - 1]) : null;
                HashSet<char>? nextAdj = i < n ? side.Adj.GetValueOrDefault(w[i]) : null;
                char prevChar = i > 0 ? w[i - 1] : '\0', nextChar = i < n ? w[i] : '\0';
                for (int a = 0; a < side.AlphaStrings.Length; a++)
                {
                    char ch = side.Alpha[a];
                    bool keyAdj = (prevAdj is not null && prevAdj.Contains(ch)) || (nextAdj is not null && nextAdj.Contains(ch));
                    int ec = keyAdj ? _p.CInsk : _p.CInsn;
                    if (ch == prevChar || ch == nextChar) ec += _p.DupInsPenalty;
                    Add(w.Insert(i, side.AlphaStrings[a]), ec);
                }
            }
            if (found.Count == 0)
            {
                if (multipleRare) return null;
                if (rare != null)
                {
                    bool contested = ExtraAndNeighbor(side,w,null) != null;
                    return (contested || cautious) == hintOnly ? rare : null;
                }
                return hintOnly == cautious ? TwoSlips(side, w) : null;
            }
            var arr = new List<(int Score, int Rank, string Word)>(found.Count);
            foreach (var (c, ec) in found) arr.Add((ec, side.Rank.GetValueOrDefault(c, int.MaxValue), c));
            arr.Sort(static (a, b) =>
            {
                int c = a.Score.CompareTo(b.Score);
                if (c != 0) return c;
                c = a.Rank.CompareTo(b.Rank);
                return c != 0 ? c : string.CompareOrdinal(a.Word, b.Word);
            });
            int bestScore = arr[0].Score;
            int secondScore = arr.Count > 1 ? arr[1].Score : int.MaxValue / 2;
            // Only break a tie when every option differs at the final key
            // and all alternatives are much rarer than the common word.
            if (!cautious && !hintOnly && side.IsRu && n >= 6 && arr.Count >= 2 && bestScore == _p.CSubk &&
                arr[0].Rank < 1000 && arr.All(x => x.Word.StartsWith(w[..^1],StringComparison.Ordinal) &&
                    x.Word.Length <= n && (x.Rank == arr[0].Rank || x.Rank >= 10000)))
                return arr[0].Word;
            if (bestScore > _p.MaxScore) return null;
            if (secondScore - bestScore < _p.Margin)
            {
                // One strong frequency lead can justify a hint, never an automatic tie-break.
                return hintOnly && n >= 5 && arr[0].Rank < 3000 && arr[1].Rank > 4 * arr[0].Rank
                    ? arr[0].Word : null;
            }
            // Never turn an entire name into a different word by attaching a
            // prefix or suffix. Reject the winner without promoting a runner-up.
            string best = arr[0].Word;
            // A repeated first key on a long word is distinct from an arbitrary prefix.
            bool repeated = n >= 9 && w[0] == w[1] && w[1] != w[2] && w[1..] == best;
            if (best.Length != n && !repeated && ((n <= 4 && !aggressive) ||
                best.StartsWith(w, StringComparison.Ordinal) || best.EndsWith(w, StringComparison.Ordinal) ||
                w.EndsWith(best, StringComparison.Ordinal) ||
                (w.StartsWith(best, StringComparison.Ordinal) && w[^1] != w[^2]))) return null;
            // Competing one- and two-key explanations should not silently change meaning.
            if (bestScore == _p.CTrans && n is >= 7 and <= 16)
            {
                foreach (var longer in side.ByEdges[(n+1,best[0],best[^1])])
                    if (MissingInside(best,longer))
                    {
                        bool common = side.Rank.GetValueOrDefault(longer,int.MaxValue) < arr[0].Rank;
                        if (!aggressive || common) return hintOnly ? (common ? longer : best) : null;
                    }
            }
            else if (!repeated && n is >= 7 and <= 16 && TwoSlips(side,w) is { } alternative &&
                alternative.Length != best.Length)
            {
                bool common = side.Rank.GetValueOrDefault(alternative,int.MaxValue) < arr[0].Rank;
                if (alternative.Length == n+1 && best.Length <= n && (common || !aggressive) ||
                    !aggressive && alternative.Length == n-1 && best.Length == n && common)
                    return hintOnly ? (common ? alternative : best) : null;
            }
            bool medium = cautious && bestScore != _p.CTrans && !repeated;
            if (!aggressive && n <= 5 && bestScore == _p.CSubv) medium = true;
            return hintOnly == medium ? best : null;
        }

        // In a short prepositional phrase a different initial or ending is often a
        // different noun (a name, service or place). Offer it, even for a unique match.
        private static bool WeakForm(string text,int start,string word,string candidate)
        {
            if (word.Length is < 4 or > 6 || word[^1] is not ('е' or 'у') || start < 2 ||
                word[0] == candidate[0] && word[^1] == candidate[^1]) return false;
            int gap = start-1;
            if (text[gap] is not (' ' or '\u00a0')) return false;
            int i = gap;
            while (i > 0 && gap-i <= 3 && char.IsLetter(text[i-1])) i--;
            return CanStart(text,i) && text[i..gap].ToLowerInvariant() is "в" or "на" or "об" or "о" or "при";
        }

        public TextEdit? TryEnding(CorrectionEngine owner, string text, int start, int end, HashSet<string> ignored, Func<int, string, string, TextEdit?> withCase)
        {
            string before = text[start..end];
            string lower = before.ToLowerInvariant();
            string lowerCanon = lower.Replace('ё', 'е');
            bool isRu = IsAllRuCanon(lowerCanon), isEn = IsAllLatin(lower);
            if (!isRu && !isEn) return null;

            // A layout slip can contain a dictionary typo. Only chain an explicit
            // single-word correction, never another fuzzy search.
            string? LayoutWord(GenericSide target, string sw)
            {
                if (ignored.Contains(sw)) return null;
                if (target.LayoutSet.Contains(sw)) return sw;
                if (owner.DictionaryOnly || sw.Length < 5 || target.Rank.ContainsKey(sw) ||
                    target.Never.Contains(sw) || Words.Preserve.Contains(sw) ||
                    !Words.Typos.TryGetValue(sw,out var corrected) || !target.LayoutSet.Contains(corrected) ||
                    ignored.Contains(corrected)) return null;
                return corrected;
            }

            if (owner.AutoLayout)
            {
                if (isEn && lower.Length >= 3 && !_en.IsKnown(lower, _bloomK) && !_en.Never.Contains(lower))
                {
                    string sw = SwitchLayout(lower);
                    if (IsAllRuCanon(sw) && LayoutWord(_ru,sw) is { } result)
                    {
                        var e = withCase(start, before, result);
                        if (e != null) return e;
                    }
                }
                else if (isRu && lower.Length >= 3 && !_ru.IsKnown(lowerCanon, _bloomK) && !_ru.Never.Contains(lowerCanon))
                {
                    string sw = SwitchLayout(lowerCanon).ToLowerInvariant();
                    if (IsAllLatin(sw) && LayoutWord(_en,sw) is { } result)
                    {
                        var e = withCase(start, before, result);
                        if (e != null) return e;
                    }
                }
            }

            if (owner.DictionaryOnly || (char.IsUpper(before[0]) && !AtSentenceStart(text, start))) return null;
            string? best = Suggest(isRu ? _ru : _en, isRu ? lowerCanon : lower,owner.Mode);
            if (best is null || ignored.Contains(best) || isRu && WeakForm(text,start,lower,best)) return null;
            return withCase(start, before, best);
        }

        public TextEdit? SpellingHint(string text, int start, int end, string lower, CorrectionMode mode)
        {
            if (lower.Length is < 4 or > 24 || Words.Typos.ContainsKey(lower) || Words.Preserve.Contains(lower) ||
                Words.Context.ContainsKey(lower) || char.IsUpper(text[start]) && !AtSentenceStart(text,start)) return null;
            var side = IsAllRuCanon(lower) ? _ru : IsAllLatin(lower) ? _en : null;
            if (side == null) return null;
            string? after = Suggest(side,lower,mode,true);
            if (after == null && side.IsRu && lower.Length <= 6 && lower[^1] is 'е' or 'у' &&
                Suggest(side,lower,mode) is { } auto && WeakForm(text,start,lower,auto)) after = auto;
            return after == null ? null : WithCase(start,text[start..end],after);
        }

        public static Dictionary<char, HashSet<char>> MakeAdjacency(bool isRu)
        {
            string[] rows = isRu ? new[] { "йцукенгшщзхъ", "фывапролджэ", "ячсмитьбю" } : new[] { "qwertyuiop", "asdfghjkl", "zxcvbnm" };
            int[] offsets = { 0, 1, 4 };
            var pos = new Dictionary<char, (int R, int X)>();
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Length; c++) pos[rows[r][c]] = (r, c * 4 + offsets[r]);
            var adj = new Dictionary<char, HashSet<char>>();
            foreach (var (ch, (r1, x1)) in pos)
            {
                var set = new HashSet<char>();
                foreach (var (ch2, (r2, x2)) in pos)
                    if (ch2 != ch && Math.Abs(r1 - r2) <= 1 && Math.Abs(x1 - x2) <= 4) set.Add(ch2);
                adj[ch] = set;
            }
            return adj;
        }

    }

    private static bool IsAllLatin(string s)
    {
        if (s.Length == 0) return false;
        foreach (char c in s) if (c < 'a' || c > 'z') return false;
        return true;
    }

    private static bool IsAllRuCanon(string s)
    {
        if (s.Length == 0) return false;
        foreach (char c in s) if (c < 'а' || c > 'я') return false;
        return true;
    }

    private static bool AtSentenceStart(string text, int start)
    {
        int j = start;
        while (j > 0 && (text[j - 1] == ' ' || text[j - 1] == '\t')) j--;
        if (j == 0) return true;
        char ch = text[j - 1];
        return ch is '\n' or '\r' or '.' or '!' or '?';
    }

    private static uint BloomHash32(string s, uint seed)
    {
        uint h = 2166136261u ^ seed;
        foreach (char c in s) h = unchecked((h ^ c) * 16777619u);
        unchecked
        {
            h ^= h >> 16; h *= 0x85EBCA6Bu;
            h ^= h >> 13; h *= 0xC2B2AE35u;
            h ^= h >> 16;
        }
        return h;
    }
}
