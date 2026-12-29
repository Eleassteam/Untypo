using System.Text.RegularExpressions;

namespace Untypo.Rules;

public sealed partial class CorrectionEngine
{
    // Messages may contain Discord markup, Telegram commands
    // and links with punctuation inside the URL. They are not personal snippets.
    private static readonly Regex ChatTokens = new(
        @"(?:https?://|www\.|[/@#])\S*|<[:@#][^<>\s]*>|(?<mark>\*{1,3}|\|\||~~|__)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public string CorrectMessage(string text) => Correct(text, MessageScan(text));

    // A phrase can start in the existing draft even when the last word was pasted whole.
    public static int LastWordStart(TextEdit edit) =>
        edit.Start + edit.Before.AsSpan().LastIndexOfAny(' ','\u00a0') + 1;

    // Only a newly typed separator may finish a word. The chat adapter can see
    // the first letters of the next word in the same observation.
    public TextEdit? AtMessageBoundary(string text, int previousLength) =>
        AtMessageBoundary(text,previousLength,text.Length);

    // The suffix is context for token checks, never a source of new boundaries.
    public TextEdit? AtMessageBoundary(string text, int previousLength,int caret)
    {
        const string boundaries = " \u00a0.,!?:;…";
        if (previousLength < 0 || previousLength >= caret || caret > text.Length) return null;
        string? scan = null;
        for (int i = caret - 1; i >= previousLength; i--)
        {
            if (!boundaries.Contains(text[i])) continue;
            scan ??= MessageScan(text);
            int end = i;
            while (end > 0 && scan[end - 1] == ')' && text[end - 1] is '*' or '_' or '~' or '|') end--;
            var edit = EndingAt(scan, end, 0);
            // A later, wholly unseen word cannot supersede the one we observed being typed.
            if (edit != null && LastWordStart(edit) < previousLength && !ProtectedContext(text, edit.Start) &&
                text.AsSpan(edit.Start, edit.Before.Length).SequenceEqual(edit.Before)) return edit;
        }
        return null;
    }

    private string MessageScan(string text)
    {
        var scan = text.ToCharArray();
        const char opaque = '\ufffc';
        foreach (var (start, end) in CodeSpans(text))
            scan.AsSpan(start, end - start).Fill(opaque);
        // Mask command arguments before the slash is replaced by the opaque marker.
        for (int start = 0; start < text.Length;)
        {
            int eol = text.IndexOfAny(['\r','\n'],start);
            if (eol < 0) eol = text.Length;
            var line = text.AsSpan(start,eol-start).TrimStart();
            int gap = line.IndexOfAny(' ','\t');
            if (gap > 1 && line.StartsWith("/") && CommandLine.IsMatch(line) &&
                !Snippets.ContainsKey(line[..gap].ToString()))
                scan.AsSpan(start,eol-start).Fill(opaque);
            start = eol+1;
        }
        foreach (Match token in ChatTokens.Matches(text))
        {
            var span = scan.AsSpan(token.Index, token.Length);
            if (!token.Groups["mark"].Success)
            {
                span.Fill(opaque);
                continue;
            }
            // Treat emphasis at word boundaries like parentheses. Leave identifiers
            // such as foo__bar alone and never replace the delimiters themselves.
            int left = token.Index - 1, right = token.Index + token.Length;
            if (left < 0 || char.IsWhiteSpace(text[left]) || Opening.Contains(text[left])) span.Fill('(');
            else if (right == text.Length || char.IsWhiteSpace(text[right]) || Closing.Contains(text[right])) span.Fill(')');
        }
        return new string(scan);
    }
}
