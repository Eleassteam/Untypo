using System.Text.RegularExpressions;

namespace Untypo.Rules;

public sealed partial class CorrectionEngine
{
    // The plain-text clipboard may contain Discord markup, Telegram commands
    // and links with punctuation inside the URL. They are not personal snippets.
    private static readonly Regex ChatTokens = new(
        @"(?:https?://|www\.|[/@#])\S*|<[:@#][^<>\s]*>|(?<mark>\*{1,3}|\|\||~~|__)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public string CorrectMessage(string text)
    {
        var scan = text.ToCharArray();
        const char opaque = '\ufffc';
        foreach (var (start, end) in CodeSpans(text))
            scan.AsSpan(start, end - start).Fill(opaque);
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
        return Correct(text, new string(scan));
    }
}
