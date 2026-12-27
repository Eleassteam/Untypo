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

        private static GenericSide MakeSide(bool isRu, string candText, string neverText, string bloomB64, int bits, int layoutCap)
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

        public string? Suggest(GenericSide side, string wIn)
        {
            string w = wIn.Replace('ё', 'е');
            int n = w.Length;
            if (n < _p.MinLen || n > _p.MaxLen || side.Never.Contains(w) || side.IsKnown(w, _bloomK)) return null;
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
            void Add(string c, int ec)
            {
                if (!side.Rank.TryGetValue(c, out int r) || r >= _p.CandCap) return;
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
            if (found.Count == 0) return null;
            var arr = new List<(int Score, int Rank, string Word)>(found.Count);
            foreach (var (c, ec) in found) arr.Add((ec, side.Rank[c], c));
            arr.Sort(static (a, b) =>
            {
                int c = a.Score.CompareTo(b.Score);
                if (c != 0) return c;
                c = a.Rank.CompareTo(b.Rank);
                return c != 0 ? c : string.CompareOrdinal(a.Word, b.Word);
            });
            int bestScore = arr[0].Score;
            int secondScore = arr.Count > 1 ? arr[1].Score : int.MaxValue / 2;
            if (bestScore > _p.MaxScore || secondScore - bestScore < _p.Margin) return null;
            // Never turn an entire name into a different word by attaching a
            // prefix or suffix. Reject the winner without promoting a runner-up.
            string best = arr[0].Word;
            if (best.Length != n && (n <= 4 ||
                best.StartsWith(w, StringComparison.Ordinal) || best.EndsWith(w, StringComparison.Ordinal) ||
                w.EndsWith(best, StringComparison.Ordinal) ||
                (w.StartsWith(best, StringComparison.Ordinal) && w[^1] != w[^2]))) return null;
            return best;
        }

        public TextEdit? TryEnding(CorrectionEngine owner, string text, int start, int end, HashSet<string> ignored, Func<int, string, string, TextEdit?> withCase)
        {
            string before = text[start..end];
            string lower = before.ToLowerInvariant();
            string lowerCanon = lower.Replace('ё', 'е');
            bool isRu = IsAllRuCanon(lowerCanon), isEn = IsAllLatin(lower);
            if (!isRu && !isEn) return null;

            if (owner.AutoLayout)
            {
                if (isEn && lower.Length >= 3 && !_en.IsKnown(lower, _bloomK) && !_en.Never.Contains(lower))
                {
                    string sw = SwitchLayout(lower);
                    if (IsAllRuCanon(sw) && _ru.LayoutSet.Contains(sw) && !ignored.Contains(sw))
                    {
                        var e = withCase(start, before, sw);
                        if (e != null) return e;
                    }
                }
                else if (isRu && lower.Length >= 3 && !_ru.IsKnown(lowerCanon, _bloomK) && !_ru.Never.Contains(lowerCanon))
                {
                    string sw = SwitchLayout(lowerCanon).ToLowerInvariant();
                    if (IsAllLatin(sw) && _en.LayoutSet.Contains(sw) && !ignored.Contains(sw))
                    {
                        var e = withCase(start, before, sw);
                        if (e != null) return e;
                    }
                }
            }

            if (owner.DictionaryOnly || (char.IsUpper(before[0]) && !AtSentenceStart(text, start))) return null;
            string? best = Suggest(isRu ? _ru : _en, isRu ? lowerCanon : lower);
            if (best is null || ignored.Contains(best)) return null;
            return withCase(start, before, best);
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
