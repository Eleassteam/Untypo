using System.Text;
using System.Text.RegularExpressions;

namespace Untypo.Rules;

public sealed partial class CorrectionEngine
{
    // Keep opaque spans intact before touching prose. Only this explicit command
    // changes letter case at sentence starts or inserts/removes spaces.
    private static readonly Regex Prose = new(
        @"(?<keep>\x60{3}[\s\S]*?(?:\x60{3}|\z)|\x60[^\x60]*(?:\x60|\z)" +
        @"|(?:https?://|www\.|[\w.+-]+@|[a-z]:\\|[/\\]\w)\S*|[@#][\w.-]+" +
        @"|[a-z0-9_-]+(?:\.[a-z0-9_-]+)+(?:[/?#]\S*)?|[\w-]+\.(?:рф|рус)\b\S*" +
        @"|\d+(?:[.,:/-]\d+)+)" +
        @"|(?<word>[\p{L}\p{N}_'-]+)|(?<punct>[.,:;!?…]+)| +|\r\n|[\s\S]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "г", "ул", "д", "кв", "стр", "руб", "коп", "т", "е", "им", "тел", "см", "рис",
        "Mr", "Mrs", "Dr", "Prof", "vs"
    };

    public string Polish(string text)
    {
        var result = new StringBuilder(text.Length);
        var prose = new StringBuilder();
        bool first = true, indent = true, space = false, punct = false;
        string previous = "";

        void Flush()
        {
            if (prose.Length == 0) return;
            result.Append(Correct(prose.ToString()));
            prose.Clear();
        }

        foreach (Match match in Prose.Matches(text))
        {
            string token = match.Value;
            char c = token[0];
            if (c is '\n' or '\r')
            {
                prose.Append(token);
                first = indent = true;
                space = punct = false;
                previous = "";
                continue;
            }
            if (c == ' ')
            {
                if (indent) prose.Append(token);
                else space = true;
                continue;
            }
            if (match.Groups["punct"].Success)
            {
                if (token.Any(ch => ".!?…".Contains(ch)))
                    first = token != "." || !Abbreviations.Contains(previous);
                prose.Append(token);
                punct = true;
                space = indent = false;
                continue;
            }

            bool closing = "»”)]}".Contains(c) || c == '"' && punct && !space;
            if (!closing && (space || punct && !char.IsWhiteSpace(c))) prose.Append(' ');
            space = false;
            if (!closing) punct = false;
            if (c != '\t') indent = false;

            if (match.Groups["keep"].Success)
            {
                Flush();
                result.Append(token);
                first = ".!?…".Contains(token[^1]);
            }
            else
            {
                if (match.Groups["word"].Success)
                {
                    if (first && char.IsLower(c) && token.All(ch => char.IsLower(ch) || ch is '-' or '\''))
                        token = char.ToUpperInvariant(c) + token[1..];
                    if (token.Any(char.IsLetterOrDigit)) first = false;
                }
                prose.Append(token);
            }
            previous = token;
        }
        Flush();
        return result.ToString();
    }
}
