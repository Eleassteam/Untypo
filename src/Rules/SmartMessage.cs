using System.Text.RegularExpressions;

namespace Untypo.Rules;

public sealed partial class CorrectionEngine
{
    // Preserve offsets from the original, even when adjacent changes grow or shrink.
    public static bool ReviewAllowed(string source,int position) =>
        position>=0 && position<source.Length && !ProtectedContext(source,position);

    public IEnumerable<TextEdit> MessageEdits(string text)
    {
        string scan=MessageScan(text);
        // In manual review only, a missing gap can hide the preceding layout error.
        // Keep the original character positions and do not split keyboard-layout commas.
        var separators=ProseSpace.Matches(ReviewText(text)).Cast<Match>()
            .Where(m=>m.Value[0]!=' ' && (m.Value[0]!=',' || char.IsAsciiLetter(text[m.Index-1]) != char.IsAsciiLetter(text[m.Index+1])));
        var chars=scan.ToCharArray();
        foreach(var m in separators) chars[m.Index]=' ';
        foreach(var edit in Changes(text,new string(chars)))
            if (text.AsSpan(edit.Start,edit.Before.Length).SequenceEqual(edit.Before)) yield return edit;
    }

    private IEnumerable<TextEdit> Changes(string text,string scan)
    {
        int copied=0;
        TextEdit? last=null;
        for (int end=0;end<=text.Length;end++)
        {
            if (EndingAt(scan,end,copied,last) is not { } edit || ProtectedContext(scan,edit.Start) ||
                !ReferenceEquals(scan,text) && InlineArgument.IsMatch(text.AsSpan(0,edit.Start))) continue;
            yield return edit;
            last=edit;
            copied=end;
        }
    }

    // Suggestions only: the user chooses punctuation and grammar in the review.
    private static readonly Regex ProseSpace = new(
        @"(?<=\p{L}) +(?=[,!?;])|(?<=\p{L})[,;!?](?=\p{L})|(?<=\p{L}) {2,}(?=\p{L})",
        RegexOptions.CultureInvariant);
    private static readonly Regex BeforeClause = new(
        @"\b(?:думаю|думаем|думаешь|знаю|знаем|знаете|знаешь|понимаю|верю|напомни|помнишь|надеемся|понял|поняла|уверен|уверена|кажется|говорят|видно|надеюсь|боюсь|решил|решила|считаю|помню|сказал|сказала|напиши|скажи|расскажи)(?<gap> +)(?:что|чтобы|когда|почему|зачем|как|куда|где)\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    public IEnumerable<TextEdit> Punctuation(string masked)
    {
        foreach (Match m in BeforeClause.Matches(masked))
        {
            var g=m.Groups["gap"];
            if (!ProtectedContext(masked,m.Index)) yield return new(g.Index,g.Value,", ");
        }
        foreach (Match m in ProseSpace.Matches(masked))
        {
            if (ProtectedContext(masked,m.Index)) continue;
            string after=m.Value[0]!=' ' ? m.Value+" " : char.IsLetter(masked[m.Index+m.Length]) ? " " : "";
            yield return new(m.Index,m.Value,after);
        }
    }
}
