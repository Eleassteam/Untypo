using Untypo.Rules;

namespace Untypo.Desktop;

internal sealed class LiveSession(CorrectionEngine engine)
{
    private Field? previous;
    private (Field After, int Start, string Original, int Count, int Caret, string? Word,
        IReadOnlyList<(int Start, int Length, string Value)>? RichInverse)? undo;
    private readonly Dictionary<string, int> declined = new(StringComparer.OrdinalIgnoreCase);
    public string? Learned { get; private set; }
    private bool followLayout;
    internal TypingLanguage Language { get; private set; }
    public void Reset() { previous = null; undo = null; Language = TypingLanguage.None; }
    public void IgnoreNext(Field? field) { Reset(); previous = field; }

    public void ApplyPreferences(Preferences options)
    {
        options.Apply(engine);
        followLayout = options.FollowLayout;
        foreach (var (word, count) in declined)
            if (count >= 2) engine.Ignored.Add(word);
        Reset();
    }

    // react only to insertion at the last cursor. Switching fields, large inserts, deletes and
    // cursor moves must never trigger a correction to previously unseen text.
    public bool Observe(Field current, bool requireFocus = false)
    {
        Language = TypingLanguage.None;
        var old = previous;
        if (old == current) return false;
        previous = current;
        undo = null;
        if (old is null || old.Handle != current.Handle || old.Process != current.Process ||
            old.Start != old.End || current.Start != current.End) return false;
        var delta = current.Start - old.Start;
        if (delta is <= 0 or > 64 || current.Text.Length - old.Text.Length != delta ||
            !old.Text.AsSpan(0, old.Start).SequenceEqual(current.Text.AsSpan(0, old.Start)) ||
            !old.Text.AsSpan(old.End).SequenceEqual(current.Text.AsSpan(current.End))) return false;

        // Scan only new boundaries. Right-to-left lets longer phrases win and keeps
        // offsets valid if any previous substitution grew or shrank the text.
        int start = current.End, end = -1, count = 0;
        var language = TypingLanguage.None;
        string result = current.Text;
        var pieces = new List<(int OriginalStart, string Before, string AfterNorm)>();
        for (int i = current.End; i > old.End; --i)
        {
            if (char.IsLetterOrDigit(current.Text[i - 1])) continue;
            var edit = engine.AtCaret(current.Text, i);
            if (edit == null || edit.Start + edit.Before.Length > start) continue;
            start = edit.Start;
            if (count++ == 0)
            {
                end = start + edit.Before.Length;
                if (followLayout) language = KeyboardLayout.Target(engine, edit);
            }
            string afterNorm = current.Normalize(edit.After);
            result = result.Remove(start, edit.Before.Length).Insert(start, afterNorm);
            pieces.Add((edit.Start, edit.Before, afterNorm));
        }
        if (end < 0) return false;

        int change = result.Length - current.Text.Length;
        var original = current.Text[start..end];
        var replacement = result[start..(end + change)];
        int caret = current.Start + change;
        string? word = count == 1 ? original : null;

        if (current.Rich)
        {
            // RichEdit applies one font/color to an entire EM_REPLACESEL block. Replace each
            // word separately so neighbouring and intermediate formats survive.
            var forward = pieces.Select(p => (p.OriginalStart, p.Before.Length, p.AfterNorm)).ToList();
            var inverseAsc = new List<(int Start, int Length, string Value)>();
            int shift = 0;
            foreach (var (originalStart, before, afterNorm) in pieces.OrderBy(p => p.OriginalStart))
            {
                inverseAsc.Add((originalStart + shift, afterNorm.Length, before));
                shift += afterNorm.Length - before.Length;
            }
            inverseAsc.Reverse();
            if (!NativeField.ReplaceEdits(current, forward, caret, requireFocus, out var afterRich) || afterRich is null)
                return false;
            previous = afterRich;
            undo = (previous, start, original, replacement.Length, current.Start, word, inverseAsc);
            Language = language;
            return true;
        }

        if (!NativeField.Replace(current, start, original.Length, replacement, caret, requireFocus)) return false;
        previous = current with { Text = result, Start = caret, End = caret };
        undo = (previous, start, original, replacement.Length, current.Start, word, null);
        Language = language;
        return true;
    }

    public bool Undo(Field current, bool requireFocus = false)
    {
        Learned = null;
        if (undo is not { } last || current != last.After) return false;
        if (last.RichInverse is { } inverse)
        {
            if (!NativeField.ReplaceEdits(current, inverse, last.Caret, requireFocus, out var undone) || undone is null) return false;
            IgnoreNext(undone);
        }
        else
        {
            if (!NativeField.Replace(current, last.Start, last.Count, last.Original, last.Caret, requireFocus)) return false;
            IgnoreNext(NativeField.Read(current.Handle));
        }
        if (last.Word is { Length: <= 64 } && !last.Word.StartsWith('/') &&
            (declined[last.Word] = declined.GetValueOrDefault(last.Word) + 1) >= 2)
        {
            engine.Ignored.Add(last.Word);
            Learned = last.Word;
        }
        return true;
    }
}

internal sealed class Scratchbook(int limit)
{
    private readonly List<string> items = [];
    public IReadOnlyList<string> Items => items;
    public void Remember(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 65536 || items.FirstOrDefault() == text) return;
        items.Insert(0, text);
        if (items.Count > limit) items.RemoveAt(items.Count - 1);
    }
    public void Clear() => items.Clear();
    public void Remove(int index) { if (index >= 0 && index < items.Count) items.RemoveAt(index); }
}
