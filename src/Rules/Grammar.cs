namespace Untypo.Rules;

public sealed partial class CorrectionEngine
{
    // Suggestions are deliberately separate from AtCaret and CorrectMessage.
    public TextEdit? HintAt(string text, int caret)
    {
        if (DictionaryOnly || caret < 2 || caret > text.Length) return null;
        int end = caret - 1;
        if (!char.IsWhiteSpace(text[end]) && !Closing.Contains(text[end])) return null;
        if (text[end] == '\n' && end > 0 && text[end-1] == '\r') end--;
        int pos = end;
        TextEdit? result = null;
        string? right = null;
        for (int count = 1; count <= 4; count++)
        {
            int finish = pos;
            while (pos > 0 && finish - pos < 40 && char.IsLetter(text[pos-1])) pos--;
            // Treat an apostrophe inside a final contraction as part of the word.
            if (count == 1 && finish-pos == 1 && pos >= 2 && text[pos] is 't' or 'T' &&
                text[pos-1] is '\u0027' or '’' && text[pos-2] is 'n' or 'N')
            {
                pos--;
                while (pos > 0 && finish-pos < 40 && char.IsLetter(text[pos-1])) pos--;
            }
            if (finish == pos || !CanStart(text, pos)) break;
            string word = text[pos..finish].ToLowerInvariant();
            if (Emphasis(word) || ProtectedTerms.Contains(word) || Ignored.Contains(word) ||
                Ignored.Contains(word.Replace('’','\u0027')) || Personal.ContainsKey(word)) break;
            if (count == 1)
            {
                right = word;
                if (Generic?.SpellingHint(text,pos,end,word,Mode,Profile) is { } hint && !Ignored.Contains(hint.After))
                    result = hint;
            }
            else
            {
                string phrase = text[pos..end];
                string? value = Words.Review.GetValueOrDefault(phrase.Replace('\u00a0',' ').Replace('’','\u0027').ToLowerInvariant());
                if (value != null && phrase.Contains('’')) value = value.Replace('\u0027','’');
                if (value != null && phrase.Contains('\u00a0'))
                {
                    var chars = value.ToCharArray();
                    int gap = -1;
                    for (int i = 0; i < chars.Length; i++)
                    {
                        if (chars[i] != ' ') continue;
                        gap = phrase.IndexOfAny([' ','\u00a0'],gap+1);
                        if (gap < 0) break;
                        chars[i] = phrase[gap];
                    }
                    value = new string(chars);
                }
                if (count == 2 && right == word && (word.Length > 2 || word == "is") &&
                    word is not ("had" or "that" or "очень" or "very" or "быстро" or "чуть" or "еле" or "ага" or "угу" or "ладно" or "ну" or "yeah" or "yes" or "okay" or "hey" or "bye" or "wow"))
                    value = word;
                if (value != null && !Ignored.Contains(value) && !Ignored.Contains(phrase))
                    result = WithCase(pos, phrase, value) ?? result;
            }
            if (pos < 2 || text[pos-1] is not (' ' or '\u00a0')) break;
            pos--;
        }
        return result != null && !ProtectedContext(text, result.Start) ? result : null;
    }

    // Offsets must keep referring to the original UTF-16 text, including CRLF.
    public string ReviewText(string text)
    {
        var chars = MessageScan(text).ToCharArray();
        foreach (var m in Prose.Matches(text).Cast<System.Text.RegularExpressions.Match>())
        {
            if (m.Groups["keep"].Success || (m.Groups["word"].Success &&
                (ProtectedTerms.Contains(m.Value) || Ignored.Contains(m.Value) ||
                    Personal.ContainsKey(m.Value) || m.Value.Contains('_'))))
                chars.AsSpan(m.Index, m.Length).Fill('\ufffc');
        }
        return new string(chars);
    }

    public IEnumerable<TextEdit> Hints(string text)
    {
        string copy = text + " ";
        for (int i = 1; i < copy.Length; i++)
            if (char.IsLetter(copy[i-1]) && HintAt(copy, i + 1) is { } edit) yield return edit;
    }
}
