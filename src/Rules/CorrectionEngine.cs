using System.Text;
using System.Text.Json;

namespace Untypo.Rules;

public enum CorrectionMode { Balanced, Cautious, Aggressive }

public sealed record TextEdit(int Start, string Before, string After);

public sealed partial class CorrectionEngine
{
    // A held vowel often carries tone in short chat words. Explicit user mappings still win.
    private static bool Emphasis(string word)
    {
        if (word.Length > 6) return false;
        for (int i = 2; i < word.Length; i++)
            if (word[i] == word[i-1] && word[i] == word[i-2] && "aeiouyаеёиоуыэюя".Contains(word[i])) return true;
        return false;
    }

    private sealed record JoinGroup(string[] Left,string[] Right);
    private sealed record Lexicon(Dictionary<string, string> Typos, string[] Layout,
        Dictionary<string, Dictionary<string, string>> Context, HashSet<string> Vocabulary,
        Dictionary<string,string> Review, HashSet<string> Preserve, JoinGroup[] Joined, JoinGroup[] Collocations,
        Dictionary<string,string> Translit, HashSet<string> SpeechVerbs, HashSet<string> InfinitiveAfter,
        HashSet<string> ShortWords, HashSet<string> WordStarts, HashSet<string> WordEnds, Cue[] Cues, Cue[] Calendar);
    private static readonly Lexicon Words = LoadWords();
    private static readonly Dictionary<string,(string Left,string Right)> Joined =
        (from pair in Words.Joined from a in pair.Left from b in pair.Right select (a,b))
            .ToDictionary(p => p.a + p.b);
    private static readonly ILookup<string, string> Followers =
        (from pair in Words.Joined.Concat(Words.Collocations) from left in pair.Left from right in pair.Right
         select (left, right)).ToLookup(p => p.left, p => p.right);
    private static readonly ILookup<string,string> ContextWords =
        (from cue in Words.Cues from left in cue.Left.Split(' ') from target in cue.Right.Split(' ')
         select (left, target)).ToLookup(x => x.left, x => x.target);
    private static readonly Dictionary<string, string> WrongLayout =
        Words.Layout.ToDictionary(SwitchLayout, StringComparer.Ordinal);
    private static readonly HashSet<string> Known = new(Words.Layout.Concat(Words.Typos.Values));
    private static readonly HashSet<string> PhraseEnds = new(Words.Typos.Keys
        .Where(key => key.Contains(' ')).Select(key => key[(key.LastIndexOf(' ') + 1)..]));
    private const string Closing = ".,!?;:…)]}»”\"";
    private const string Opening = "([{«„“\"—";
    private const string LayoutBoundaries = ",.;]";
    private static readonly Lazy<HashSet<string>> LayoutPrefixes = new(() =>
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string word in Words.Layout.Concat(Generic?.RussianLayout ?? []))
            for (int i = 1; i < word.Length; i++)
                if ("бюжъ".Contains(word[i])) keys.Add(SwitchLayout(word[..(i + 1)]));
        return keys;
    });

    // A topic term is a valid correction target, even when we protect it as typed.
    public HashSet<string> ProtectedTerms { get; } = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> ignored = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Ignored
    {
        get => ignored;
        set => ignored = new(value, StringComparer.OrdinalIgnoreCase);
    }

    public Dictionary<string, string> Snippets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Personal { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool AutoLayout { get; set; } = true;
    public CorrectionMode Mode { get; set; }
    public bool DictionaryOnly { get; set; }

    public static HashSet<string> ParseIgnored(string text)
    {
        // A comma or semicolon can also be a letter typed in the wrong layout.
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var result = new HashSet<string>(words, StringComparer.OrdinalIgnoreCase);
        result.UnionWith(text.Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        return result;
    }

    private static Lexicon LoadWords()
    {
        using var stream = typeof(CorrectionEngine).Assembly.GetManifestResourceStream("rules.json")!;
        return JsonSerializer.Deserialize<Lexicon>(stream,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!;
    }

    // Word and edit offsets use UTF-16, the same units as the Windows caret.
    public TextEdit? AtCaret(string text, int caret)
    {
        if (caret <= 0 || caret > text.Length) return null;
        int end = caret - 1;
        if (text[end] == '\n' && end > 0 && text[end - 1] == '\r') end--;
        var edit = EndingAt(text, end, 0);
        if (edit == null) return null;
        return ProtectedContext(text, edit.Start) ? null : edit;
    }

    public string Correct(string text) => Correct(text, text);

    // The chat scanner masks opaque tokens without changing any UTF-16 offsets.
    // Always copy untouched spans from the original, including markup and whitespace.
    private string Correct(string text, string scan)
    {
        var result = new StringBuilder();
        int copied = 0;
        foreach (var edit in Changes(text,scan))
        {
            result.Append(text, copied, edit.Start - copied).Append(edit.After);
            copied=edit.Start+edit.Before.Length;
        }
        return copied == 0 ? text : result.Append(text, copied, text.Length - copied).ToString();
    }

    private TextEdit? EndingAt(string text, int end, int copied, TextEdit? last = null)
    {
        // A period or colon may start an extension, domain or port. Resolve the
        // whole token at the next separator (or EOF in manual correction).
        if (end <= copied || end < text.Length && text[end] is '.' or ':') return null;
        var edit = MatchWord(text, end, copied, last);

        // Wait until the next boundary if punctuation can still be part of the
        // Russian word (cgfcb,j). Personal rules always take precedence.
        bool Pending(TextEdit item, char mark) => mark is '.' or ':' || AutoLayout && LayoutBoundaries.Contains(mark) &&
            !Personal.ContainsKey(item.Before) && LayoutPrefixes.Value.Contains(item.Before + mark);

        if (edit != null) return end < text.Length && Pending(edit, text[end]) ? null : ExtendLayout(text,edit,copied,last);
        char previous = text[end - 1];
        if (previous != ':' && !LayoutBoundaries.Contains(previous) ||
            end < text.Length && !char.IsWhiteSpace(text[end]) && !Closing.Contains(text[end])) return null;
        // Keep punctuation inside the edit so undo restores exactly what was typed.
        int cut = end - 1;
        if (previous == '.') while (cut > copied && end - cut < 3 && text[cut-1] == '.') cut--;
        // In "xbnf.." the first dot spells ю and the second ends the sentence.
        if (previous == '.' && end-cut == 2 && AutoLayout && !DictionaryOnly && Mode != CorrectionMode.Cautious &&
            MatchWord(text,cut+1,copied,last) is { } dual && dual.After.EndsWith('ю') &&
            SwitchLayout(dual.Before) == dual.After && !ignored.Contains(dual.Before+"."))
        {
            var span = ExtendLayout(text,dual,copied,last);
            return new(span.Start,span.Before+".",span.After+".");
        }
        var shorter = MatchWord(text, cut, copied, last);
        string marks = text[cut..end];
        if (shorter == null || !Pending(shorter, previous) || ignored.Contains(shorter.Before + marks)) return null;
        shorter = ExtendLayout(text,shorter,copied,last);
        return new(shorter.Start, shorter.Before + marks, shorter.After + marks);
    }

    private TextEdit? MatchWord(string text, int end, int copied, TextEdit? last)
    {
        if (end <= copied) return null;
        if (end < text.Length && !char.IsWhiteSpace(text[end]))
        {
            if (!Closing.Contains(text[end])) return null;
            // Keep punctuation inside a domain, filename or path with the token.
            if (end + 1 < text.Length && !char.IsWhiteSpace(text[end + 1]) &&
                !Closing.Contains(text[end + 1])) return null;
        }

        int start = end;
        while (start > copied && end - start < 96 &&
               (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] is '_' or '-')) start--;
        if (Contraction(text,start,end,copied) is { } contraction) return contraction;
        // Some Russian letters occupy punctuation keys, e.g. "cgfcb,j" → "спасибо".
        if (AutoLayout && start > copied && "`,.;[]'".Contains(text[start - 1]))
        {
            int full = start;
            while (full > copied && end - full < 96 &&
                   (char.IsLetter(text[full - 1]) || "`,.;[]'".Contains(text[full - 1]))) full--;
            if (CanStart(text, full) && !ignored.Contains(text[full..end]))
            {
                string fullLower = text[full..end].ToLowerInvariant();
                if (WrongLayout.TryGetValue(fullLower, out var word))
                    return WithCase(full, text[full..end], word);
                if (AutoLayout && Generic is { } gLayout && gLayout.TryLayoutFull(fullLower,
                    !DictionaryOnly && Mode != CorrectionMode.Cautious && text[full..end]==fullLower, out var layoutCandidate) &&
                    !ignored.Contains(layoutCandidate) && !ProtectedTerms.Contains(fullLower) && !Personal.ContainsKey(fullLower))
                {
                    var layoutEdit = WithCase(full, text[full..end], layoutCandidate);
                    if (layoutEdit != null) return layoutEdit;
                }
            }
        }
        if (start > copied && text[start - 1] == '/') start--;
        if (start == end || !CanStart(text, start)) return null;

        var before = text[start..end];
        if (ignored.Contains(before)) return null;
        if (Personal.TryGetValue(before, out var custom))
            return string.IsNullOrWhiteSpace(custom) || custom == before ? null : new(start, before, custom);
        if (before[0] == '/')
        {
            if (before.Length > 1 && (Snippets.TryGetValue(before, out var value) ||
                                      Snippets.TryGetValue(before[1..], out value)) &&
                !string.IsNullOrWhiteSpace(value) && value != before)
                return new(start, before, value);
            return null;
        }

        var lower = before.ToLowerInvariant();
        if (Emphasis(lower) || Words.Preserve.Contains(lower) || ProtectedTerms.Contains(lower)) return null;
        if (before.Length >= 4 && char.IsLower(before[0]) && char.IsUpper(before[1]) && before[1..].All(char.IsUpper))
        {
            var normalized = Words.Typos.GetValueOrDefault(lower, lower);
            if (AutoLayout && WrongLayout.TryGetValue(lower, out var switched)) normalized = switched;
            if (Known.Contains(normalized) || Generic?.Common(normalized) == true)
                return new(start, before, char.ToUpperInvariant(normalized[0]) + normalized[1..]);
        }
        // An unambiguous pair can fix a phrase without changing either word on its own.
        if (start > copied && text[start - 1] == ' ' && PhraseEnds.Contains(lower))
        {
            int prev = start - 1;
            while (prev > copied && start - prev < 48 && char.IsLetter(text[prev - 1])) prev--;
            if (prev < start - 1 && CanStart(text, prev) &&
                Words.Typos.TryGetValue(text[prev..end].ToLowerInvariant(), out var pair) &&
                !ProtectedTerms.Contains(text[prev..(start - 1)]) &&
                !ignored.Contains(text[prev..(start - 1)]) && !ignored.Contains(text[prev..end]))
                return WithCase(prev, text[prev..end], pair);
        }

        if (Words.Typos.TryGetValue(lower, out var replacement) ||
            AutoLayout && WrongLayout.TryGetValue(lower, out replacement))
            return WithCase(start, before, replacement);
        // Manual correction sees the original text. Use the last accepted replacement
        // as the immediate left context, just as sequential typing does.
        string? previous = last != null && copied == start - 1 && text[copied] is ' ' or '\u00a0'
            ? last.After[(last.After.LastIndexOf(' ') + 1)..].ToLowerInvariant() : null;
        if (Words.Context.TryGetValue(lower, out var pairs))
        {
            // Ambiguous tokens are reserved for a matching context. Only change the last word.
            if (DictionaryOnly || before != lower) return null;
            if (pairs.TryGetValue("^",out var initial) && AtSentenceStart(text,start))
                return Mode == CorrectionMode.Cautious || ignored.Contains(initial) ? null : new(start,before,initial);
            if (start < 2 || text[start - 1] is not (' ' or '\u00a0')) return null;
            int prev = start - 1;
            while (prev > 0 && start - prev < 48 && char.IsLetter(text[prev - 1])) prev--;
            if (prev == start - 1 || !CanStart(text, prev)) return null;
            var left = previous ?? text[prev..(start - 1)].ToLowerInvariant();
            if (ignored.Contains(left) || ignored.Contains(text[prev..end])) return null;
            if (!pairs.TryGetValue(left, out var value) &&
                !(AtSentenceStart(text, prev) && pairs.TryGetValue("^" + left, out value)))
            {
                string earlier = PrecedingWord(text,prev);
                if (earlier.Length == 0 || ignored.Contains(earlier) ||
                    !pairs.TryGetValue(earlier + " " + left,out value)) return null;
            }
            return ignored.Contains(value) ? null : new(start, before, value);
        }
        if (Generic is { } generic)
        {
            if (!DictionaryOnly && Mode != CorrectionMode.Cautious &&
                generic.CalendarWord(this,text,start,before,lower) is { } date)
                return date.Length==0 ? null : WithCase(start,before,date);
            if (!DictionaryOnly && Mode != CorrectionMode.Cautious && before==lower &&
                generic.ByContext(this,text,start,lower,previous) is { } repair) return new(start,before,repair);
            if (!DictionaryOnly && Mode != CorrectionMode.Cautious &&
                generic.ProseEdit(this,text,start,end,copied) is { } prose) return prose;
            var genericEdit = generic.TryEnding(this, text, start, end, ignored, WithCase, previous, last);
            if (genericEdit != null) return genericEdit;
            if (PersonalAuto && !DictionaryOnly && Mode!=CorrectionMode.Cautious &&
                Profile is {} profile && before.Length>=6 && before.All(char.IsLower) &&
                generic.SpellingHint(text,start,end,lower,Mode,profile) is {} learned &&
                !ignored.Contains(learned.After) && profile.FrequentSwap(before,learned.After))
                return learned;
        }
        return null;
    }

    private static string PrecedingWord(string text,int start)
    {
        if (start < 2 || text[start-1] is not (' ' or '\u00a0')) return "";
        int i = start-1;
        while (i > 0 && start-i <= 24 && char.IsLetter(text[i-1])) i--;
        return CanStart(text,i) ? text[i..(start-1)].ToLowerInvariant() : "";
    }

    private static bool CanStart(string text, int start) =>
        start == 0 || char.IsWhiteSpace(text[start - 1]) || Opening.Contains(text[start - 1]);

    // Same run-length backtick rule as browser/engine.js codeWidth: an escaped backtick
    // outside code is literal; inside code a run closes by exact span width (or >= fence width).
    internal static int CodeWidth(ReadOnlySpan<char> text, int width = 0)
    {
        int i = 0;
        while (i < text.Length)
        {
            if (text[i] != '\u0060') { i++; continue; }
            int runStart = i;
            while (i < text.Length && text[i] == '\u0060') i++;
            int len = i - runStart;
            if (width == 0 && Escaped(text, runStart)) continue;
            if (width == 0) width = len;
            else if (len == width || (width >= 3 && len > width)) width = 0;
        }
        return width;
    }

    private static bool Escaped(ReadOnlySpan<char> text, int index)
    {
        int backslashes = 0;
        for (int i = index - 1; i >= 0 && text[i] == '\\'; i--) backslashes++;
        return backslashes % 2 == 1;
    }

    // Protected code intervals [Start, End) for Polish, using the same scanner as Correct.
    internal static List<(int Start, int End)> CodeSpans(string text)
    {
        var spans = new List<(int Start, int End)>();
        int width = 0, openStart = -1, i = 0;
        while (i < text.Length)
        {
            if (text[i] != '\u0060') { i++; continue; }
            int runStart = i;
            while (i < text.Length && text[i] == '\u0060') i++;
            int len = i - runStart;
            if (width == 0)
            {
                if (!Escaped(text.AsSpan(), runStart)) { width = len; openStart = runStart; }
            }
            else if (len == width || (width >= 3 && len > width))
            {
                width = 0;
                spans.Add((openStart, i));
            }
        }
        if (width != 0) spans.Add((openStart, text.Length));
        return spans;
    }

    // A token may be plain letters while its containing line is executable.
    private static readonly System.Text.RegularExpressions.Regex CommandLine = new(
        @"^(?:(?:[$>]\s*)?(?:git|gh|npm|npx|pnpm|yarn|bun|dotnet|docker|kubectl|pip3?|python3?|node|go\s+(?:run|mod|build|test)|cargo|rustup|curl|wget|ssh|sudo|chmod|echo|mkdir|powershell|pwsh|bash|cmd|winget|brew|apt|npmx|yarnpkg|cd|rm|cp|mv|/[A-Za-zА-Яа-яЁё0-9_-]+)(?:\s|$)|(?:let|var|const|def|class|import|using|function|return|public|private|export|async|throw|SELECT|INSERT|UPDATE|DELETE)\s+[\w$]+(?:[ \t]*(?:[=({.;:]|from\s|=>)|\s+(?:FROM|INTO|SET|function)\s)|(?:[A-Za-z_$][\w$.]*(?:\(|[ \t]*=>|[ \t]*:=|[ \t]+=[ \t]*[""'{\[]))|(?:[A-Za-z]:[\\/]|\\\\|\.{1,2}[\\/])|(?:~~~|//|#!))",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase |
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex InlineArgument = new(
        @"\s/[A-Za-zА-Яа-яЁё0-9_-]+[ \t]+$", System.Text.RegularExpressions.RegexOptions.NonBacktracking);

    private static readonly System.Text.RegularExpressions.Regex Declaration = new(
        @"^(?:let|var|const|class|def|function|import|export|interface|enum|struct)[ \t]+$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    internal static bool ProtectedContext(string text, int start, int width = 0)
    {
        if (start < 0 || start > text.Length) return false;
        if (PrecedingWord(text,start) is "ник" or "никнейм" or "логин" or "юзернейм" or
            "никнеймом" or "никнейма" or "username" or "nickname" or "nick" or "handle") return true;
        ReadOnlySpan<char> prefix = text.AsSpan(0, start);
        var line = prefix[(prefix.LastIndexOfAny('\r','\n') + 1)..].TrimStart();
        // Don't wait for an assignment operator before protecting the first identifier.
        if (Declaration.IsMatch(line)) return true;
        if (CommandLine.IsMatch(line) || InlineArgument.IsMatch(line) || (!line.Contains('\ufffc') && line.LastIndexOf("](".AsSpan()) > line.LastIndexOf(')'))) return true;
        if (start >= 2 && prefix[^1] is '«' or '“' or '„' or '"' && !char.IsWhiteSpace(prefix[^2]))
            return true;
        if (start > 0)
        {
            int lt = prefix.LastIndexOf('<');
            if (lt > prefix.LastIndexOf('>') && IsTagStart(prefix[lt..])) return true;
        }
        return CodeWidth(prefix, width) != 0;
    }

    private static bool IsTagStart(ReadOnlySpan<char> tag)
    {
        if (tag.Length < 2 || tag[0] != '<') return false;
        int i = tag[1] == '/' ? 2 : 1;
        if (i >= tag.Length) return false;
        char c = tag[i];
        return c is '!' or '?' || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
    }

    private static TextEdit? WithCase(int start, string before, string after)
    {
        if (before == before.ToUpperInvariant()) after = after.ToUpperInvariant();
        else if (char.IsUpper(before[0]) && before[1..] == before[1..].ToLowerInvariant())
            after = char.ToUpperInvariant(after[0]) + after[1..];
        else if (before != before.ToLowerInvariant()) return null;
        return new(start, before, after);
    }

    public static string SwitchLayout(string text)
    {
        const string en = "\u0060qwertyuiop[]asdfghjkl;'zxcvbnm,.~QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>";
        const string ru = "ёйцукенгшщзхъфывапролджэячсмитьбюЁЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ";
        var chars = text.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            int index = en.IndexOf(chars[i]);
            if (index >= 0) chars[i] = ru[index];
            else if ((index = ru.IndexOf(chars[i])) >= 0) chars[i] = en[index];
        }
        return new string(chars);
    }
}
