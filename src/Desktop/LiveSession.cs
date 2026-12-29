using Untypo.Rules;

namespace Untypo.Desktop;

// Sample partial words while typing, then resume the normal tray timer.
internal struct TypingRate
{
    private long activeUntil;
    internal void Activate(long now) => activeUntil = now + 350;
    internal readonly int Interval(long now) => now < activeUntil ? 22 : 95;
}

internal sealed class LiveSession(CorrectionEngine engine)
{
    private Field? previous;
    private TypingRate rate;
    internal int SuggestedInterval => rate.Interval(Environment.TickCount64);
    private (Field After, int Start, string Original, int Count, int Caret, string? Word,
        IReadOnlyList<(int Start, int Length, string Value)>? RichInverse)? undo;
    private readonly Dictionary<string, int> declined = new(StringComparer.OrdinalIgnoreCase);
    public string? Learned { get; private set; }
    private bool followLayout;
    internal TypingLanguage Language { get; private set; }
    internal TextEdit? Suggestion { get; private set; }
    internal TextEdit? Feedback { get; private set; }
    // The shared engine keeps deferred punctuation in the edit. Windows can
    // leave those characters untouched, preserving their formatting and undo.
    internal static TextEdit WordEdit(TextEdit edit)
    {
        var (_, before, after) = edit;
        int count = 0;
        while (count + 1 < Math.Min(before.Length,after.Length) &&
            before[^(count + 1)] is '.' or ':' && before[^(count + 1)] == after[^(count + 1)]) count++;
        return count == 0 ? edit : new(edit.Start,before[..^count],after[..^count]);
    }

    internal static TextEdit? Note(int start,string before,string after) =>
        before.Length is >= 1 and <= 40 && after.Length is >= 1 and <= 40 &&
        before.All(char.IsLetter) && after.All(c => char.IsLetter(c) || c == ' ')
            ? new(start,before,after) : null;
    public void Reset() { previous = null; rate = default; undo = null; Feedback = Suggestion = null; Language = TypingLanguage.None; }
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
    internal static bool SafeExternalBoundary(int start,int previousEnd,int delta) =>
        start < previousEnd && delta <= 12;

    internal static bool SafeExternalBoundary(TextEdit edit,int previousEnd,int delta) =>
        SafeExternalBoundary(CorrectionEngine.LastWordStart(edit),previousEnd,delta);

    internal static TextEdit? TypingHint(CorrectionEngine engine,string text,int caret,int previousEnd)
    {
        // HintAt checks the left side. Punctuation inside an address is not a separator.
        if (caret <= previousEnd || caret - previousEnd > 12 ||
            caret < text.Length && !char.IsWhiteSpace(text[caret-1]) && !char.IsWhiteSpace(text[caret]))
            return null;
        var hint = engine.HintAt(text,caret);
        return hint != null && CorrectionEngine.LastWordStart(hint) < previousEnd ? hint : null;
    }

    public bool Observe(Field current, bool requireFocus = false)
    {
        Language = TypingLanguage.None;
        var old = previous;
        if (old == current) return false;
        rate = default;
        Feedback = Suggestion = null;
        previous = current;
        var prior = undo;
        undo = null;
        if (old is null || old.Handle != current.Handle || old.Process != current.Process ||
            old.Start != old.End || current.Start != current.End) return false;
        var delta = current.Start - old.Start;
        if (delta is <= 0 or > 64 || current.Text.Length - old.Text.Length != delta ||
            !old.Text.AsSpan(0, old.Start).SequenceEqual(current.Text.AsSpan(0, old.Start)) ||
            !old.Text.AsSpan(old.End).SequenceEqual(current.Text.AsSpan(current.End))) return false;
        if (requireFocus && current.Process != Environment.ProcessId && delta <= 12)
            rate.Activate(Environment.TickCount64);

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
            edit = WordEdit(edit);
            // A complete word arriving in a single sample could be a paste.
            // The draft is explicit local input and still supports multi-word edits.
            if (requireFocus && current.Process != Environment.ProcessId &&
                !SafeExternalBoundary(edit,old.End,delta)) continue;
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
        if (end < 0)
        {
            if (prior is { } last && last.After == old && current.Start - last.Start - last.Count <= 48 &&
                !current.Text.AsSpan(old.End,delta).ContainsAny('\r','\n'))
                undo = (current,last.Start,last.Original,last.Count,last.Caret+delta,last.Word,last.RichInverse);
            Suggestion = TypingHint(engine,current.Text,current.End,old.End);
            return false;
        }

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
            if (word != null) Feedback = Note(start,word,replacement);
            Language = language;
            return true;
        }

        if (!NativeField.Replace(current, start, original.Length, replacement, caret, requireFocus)) return false;
        previous = current with { Text = result, Start = caret, End = caret };
        undo = (previous, start, original, replacement.Length, current.Start, word, null);
        if (word != null) Feedback = Note(start,word,replacement);
        Language = language;
        return true;
    }

    internal bool Accept(Field current, bool requireFocus)
    {
        if (current != previous || Suggestion is not { } edit) return false;
        Suggestion = null;
        int caret = current.End + edit.After.Length - edit.Before.Length;
        if (!NativeField.ReplaceEdits(current, [(edit.Start,edit.Before.Length,edit.After)], caret,
            requireFocus, out var result) || result == null) return false;
        previous = result;
        undo = (result, edit.Start, edit.Before, edit.After.Length, current.End, null, null);
        return true;
    }

    internal bool CanUndo(Field current) => undo is { } last && current == last.After;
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
        if (last.Word != null) Decline(last.Word);
        if (Learned is { } value) Feedback = Note(last.Start,value,value);
        return true;
    }

    // Only explicit successful undos count. Nothing is written to the profile.
    internal void Decline(string word)
    {
        if (word.Length is 0 or > 64 || word.StartsWith('/')) return;
        if (declined.Count >= 128 && !declined.ContainsKey(word)) declined.Clear();
        if ((declined[word] = declined.GetValueOrDefault(word) + 1) < 2) return;
        engine.Ignored.Add(word);
        Learned = word;
    }
}

internal sealed class Scratchbook(int limit)
{
    private readonly List<string> items = [];
    public IReadOnlyList<string> Items => items;
    private readonly HashSet<string> temporary = new(ReferenceEqualityComparer.Instance);
    public IEnumerable<string> Local => items.Where(item => !temporary.Contains(item));
    public event Action? Changed;
    public void Remember(string text, bool local = true)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 65536 || items.FirstOrDefault() == text) return;
        // Entries originating in a foreign editor are strictly session-only.
        if (!local) { text = new string(text.AsSpan()); temporary.Add(text); }
        items.Insert(0, text);
        if (items.Count > limit) Remove(limit);
        else Changed?.Invoke();
    }
    public void Clear() { items.Clear(); temporary.Clear(); Changed?.Invoke(); }
    public void Remove(int index)
    {
        if (index < 0 || index >= items.Count) return;
        temporary.Remove(items[index]);
        items.RemoveAt(index);
        Changed?.Invoke();
    }
}
