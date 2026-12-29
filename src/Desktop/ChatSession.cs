using Untypo.Rules;

namespace Untypo.Desktop;

// Only the prefix can be edited. The suffix participates in every equality check.
internal sealed record ChatDraft(string Identity, string Text, string Suffix = "")
{
    internal bool Extends(ChatDraft prior) => Identity == prior.Identity && Suffix == prior.Suffix &&
        Text.Length + Suffix.Length <= ChatSession.MaxLength &&
        Text.Length - prior.Text.Length is > 0 and <= 12 &&
        Text.StartsWith(prior.Text,StringComparison.Ordinal);
}
internal sealed record ChatChange(ChatDraft Source, TextEdit Edit)
{
    internal TypingLanguage Language { get; init; }
    // Undo may replace just one letter. Learn from the original token, never that letter.
    internal string? OriginalWord { get; init; }
    internal TextEdit? Feedback { get; init; }
    private const int MaxTail = 10;
    internal int Tail => Source.Text.Length - Edit.Start - Edit.Before.Length;
    internal ChatDraft Result => Source with
    {
        Text = Source.Text.Remove(Edit.Start, Edit.Before.Length).Insert(Edit.Start, Edit.After)
    };

    // Only a short run of typed letters may arrive before the provider confirms a write.
    // Keep both sides of the inverse edit aligned to the newly verified caret.
    internal ChatChange? ConfirmedBy(ChatDraft? actual)
    {
        if (actual == null || actual.Identity != Source.Identity || actual.Suffix != Source.Suffix)
            return null;
        var expected = Result.Text;
        if (actual.Text == expected) return this;
        int extra = actual.Text.Length - expected.Length;
        if (extra < 1 || Tail + extra > MaxTail ||
            !actual.Text.StartsWith(expected,StringComparison.Ordinal)) return null;
        string letters = actual.Text[expected.Length..];
        if (!letters.All(char.IsLetter)) return null;
        var continued = this with { Source = Source with { Text = Source.Text + letters },
            Language = TypingLanguage.None };
        return continued.Safe() ? continued : null;
    }

    // Retain matching text and its formatting. Keep at least one character
    // on either side of the edit so insertion and deletion never need a control key.
    internal ChatChange Trim()
    {
        var (start, before, after) = Edit;
        int keep = Math.Min(before.Length, after.Length) - 1;
        int left = 0, right = 0;
        while (left < keep && before[left] == after[left]) left++;
        while (left + right < keep && Tail + right < MaxTail &&
            before[^(right + 1)] == after[^(right + 1)]) right++;
        return left + right == 0 ? this :
            new(Source, new(start + left, before[left..^right], after[left..^right]));
    }

    internal bool Safe()
    {
        static bool Word(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
            or >= 'а' and <= 'я' or >= 'А' and <= 'Я' or 'ё' or 'Ё' or ' ' or '\u00a0' or '-' or '\'' or ',' or '.' or ';' or '[' or ']';
        // Each arrow must move exactly one logical character. Keep complex
        // graphemes, bidirectional text, control keys and embedded objects out.
        if (Edit.Before.Length is < 1 or > 48 || Edit.After.Length is < 1 or > 48 ||
            Edit.Start < 0 || Tail is < 1 or > MaxTail || Edit.Before == Edit.After ||
            !Source.Text.AsSpan(Edit.Start, Edit.Before.Length).SequenceEqual(Edit.Before) ||
            !Edit.Before.All(Word) || !Edit.After.All(Word) ||
            Source.Text.Length + Source.Suffix.Length + Edit.After.Length - Edit.Before.Length > ChatSession.MaxLength) return false;
        if (Source.Suffix.Length > 0 && char.GetUnicodeCategory(Source.Suffix[0]) is
            System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark)
            return false;
        foreach (char c in Source.Text.AsSpan(Source.Text.Length - Tail))
            if (!Word(c) && !"\u00a0!:?…*~_|".Contains(c)) return false;
        int line = Math.Max(Source.Text.LastIndexOf('\n'),Source.Text.LastIndexOf('\r'))+1;
        foreach (char c in Source.Text[line..] + Source.Suffix)
        {
            if (c is '\r' or '\n') break;
            if (c is >= '\u0590' and <= '\u08ff' or >= '\u200b' and <= '\u200f' or >= '\u202a' and <= '\u202e'
                or >= '\u2066' and <= '\u2069' or >= '\ufb1d' and <= '\ufeff' or '\ufffc') return false;
        }
        return true;
    }
}

internal sealed class ChatSession(CorrectionEngine engine, Action<string>? decline = null)
{
    internal const int MaxLength = 4096;
    private ChatDraft? previous;
    private ChatChange? undo;
    // Only offsets observed before a new separator. Keep them until the
    // editor is ready, so one pending typo cannot hide the next typed word.
    private readonly Queue<int> boundaries = new();
    internal bool Pending => boundaries.Count != 0;
    internal ChatChange? Suggestion { get; private set; }
    internal TextEdit? Feedback { get; private set; }
    internal void Dismiss() => Suggestion = null;

    internal bool Unchanged(ChatDraft current) => previous == current;
    internal bool Continues(ChatDraft current) => previous != null && current.Extends(previous);

    internal void Reset() { previous = null; boundaries.Clear(); undo = null; Feedback = null; Dismiss(); }

    internal ChatChange? Observe(ChatDraft current, bool followLayout = false, bool hints = true)
    {
        var old = previous;
        previous = current;
        if (old == current && !Pending) return null;
        Dismiss();
        Feedback = null;
        var prior = undo;
        undo = null;
        if (old == null || old != current && !current.Extends(old))
        {
            boundaries.Clear();
            return null;
        }
        if (prior != null && prior.Result == old)
        {
            var continued = prior with { Source = prior.Source with {
                Text = prior.Source.Text + current.Text[old.Text.Length..] } };
            if (continued.Safe()) undo = continued;
        }
        if (current.Text.AsSpan(old.Text.Length).IndexOfAny(" \u00a0.,!?:;…") >= 0)
            boundaries.Enqueue(old.Text.Length);
        string context = current.Text + current.Suffix;
        while (boundaries.TryPeek(out int start))
        {
            // A whole new word could be a paste. Require a previous snapshot
            // inside the word, and recheck the context on every later sample.
            if (current.Text.Length-start <= 12 &&
                engine.AtMessageBoundary(context,start,current.Text.Length) is { } candidate)
            {
                var edit = LiveSession.WordEdit(candidate);
                var proposal = new ChatChange(current, edit);
                if (proposal.Safe())
                {
                    var trimmed = proposal.Trim() with { OriginalWord = edit.Before,
                        Feedback = LiveSession.Note(edit.Start,edit.Before,edit.After) };
                    return followLayout ? trimmed with { Language = KeyboardLayout.Target(engine, edit) } : trimmed;
                }
            }
            boundaries.Dequeue();
        }
        if (hints && LiveSession.TypingHint(engine,context,current.Text.Length,old.Text.Length) is { } hint)
        {
            var suggestion = new ChatChange(current,LiveSession.WordEdit(hint));
            if (suggestion.Safe()) Suggestion = suggestion;
        }
        return null;
    }

    // Only offer undo against the exact expected post-edit state. No delayed retry.
    internal void Sent(ChatChange edit, bool reversing = false)
    {
        Dismiss();
        Feedback = edit.Feedback;
        if (reversing && undo?.OriginalWord is { } word)
        {
            decline?.Invoke(word);
            if (engine.Ignored.Contains(word)) Feedback = LiveSession.Note(edit.Edit.Start,word,word);
        }
        // ConfirmedBy may have incorporated more letters typed during the write.
        if (reversing || previous == null || previous != edit.Source && !edit.Source.Extends(previous))
            boundaries.Clear();
        else if (boundaries.TryDequeue(out _))
        {
            int delta = edit.Edit.After.Length - edit.Edit.Before.Length;
            for (int remaining = boundaries.Count; remaining > 0; remaining--)
            {
                int at = boundaries.Dequeue();
                if (at > edit.Edit.Start + edit.Edit.Before.Length) boundaries.Enqueue(at + delta);
            }
        }
        previous = edit.Result;
        undo = reversing ? null : edit;
    }

    // The monitor also verifies letters typed since the last poll. It always
    // re-reads this exact snapshot before sending the inverse.
    internal ChatChange? Undo(ChatDraft current, bool includeTyping = false)
    {
        if (undo == null || (current != undo.Result && (!includeTyping || undo.ConfirmedBy(current)==null))) return null;
        var e = undo.Edit;
        return new(current, new(e.Start, e.After, e.Before));
    }
}
