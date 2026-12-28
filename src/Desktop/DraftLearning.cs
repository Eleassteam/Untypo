using Untypo.Rules;

namespace Untypo.Desktop;

// Only draft edits participate. Nothing from the clipboard or external windows is persisted.
internal sealed class DraftLearning
{
    private readonly Dictionary<string,string> once = new(StringComparer.OrdinalIgnoreCase);
    private (int Start, string Word, string Prefix, string Suffix)? sample;

    internal void Reset() => sample = null;

    internal void Selection(Field field)
    {
        var word = field.Selection;
        if (word.Length is < 3 or > 40 || !word.All(char.IsLetter) ||
            (field.Start > 0 && !char.IsWhiteSpace(field.Text[field.Start-1])) ||
            (field.End < field.Text.Length && !char.IsWhiteSpace(field.Text[field.End]))) return;
        sample = (field.Start,word,field.Text[..field.Start],field.Text[field.End..]);
    }

    internal TextEdit? Observe(Field field)
    {
        int caret = field.End;
        string text = field.Text;
        if (sample is { } old && (caret < old.Start || caret > old.Start + 41 ||
            !text.StartsWith(old.Prefix, StringComparison.Ordinal) ||
            !text.EndsWith(old.Suffix, StringComparison.Ordinal))) Reset();
        if (caret < 2 || field.Start != caret || text[caret-1] != ' ') return null;
        int start = caret - 1;
        while (start > 0 && char.IsLetter(text[start - 1])) start--;
        if (start > 0 && !char.IsWhiteSpace(text[start-1]) || caret - start is < 4 or > 41)
        { Reset(); return null; }
        string word = text[start..(caret-1)];
        TextEdit? result = null;
        if (sample is { } first && start == first.Start && first.Suffix == text[caret..] &&
            first.Word != word)
        {
            if (once.TryGetValue(first.Word, out string? after) && after == word)
                result = new(start, first.Word, word);
            if (once.Count >= 64) once.Clear();
            once[first.Word] = word;
        }
        sample = (start, word, text[..start], text[caret..]);
        return result;
    }
}
