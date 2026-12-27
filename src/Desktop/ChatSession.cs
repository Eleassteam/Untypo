using Untypo.Rules;

namespace Untypo.Desktop;

// The UIA adapter only returns a draft when the caret is collapsed at its end.
internal sealed record ChatDraft(string Identity, string Text);
internal sealed record ChatChange(ChatDraft Source, TextEdit Edit)
{
    internal TypingLanguage Language { get; init; }
    private const int MaxTail = 10;
    internal int Tail => Source.Text.Length - Edit.Start - Edit.Before.Length;
    internal ChatDraft Result => Source with
    {
        Text = Source.Text.Remove(Edit.Start, Edit.Before.Length).Insert(Edit.Start, Edit.After)
    };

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
            or >= 'а' and <= 'я' or >= 'А' and <= 'Я' or 'ё' or 'Ё' or ' ' or '-' or '\'' or ',' or '.' or ';' or '[' or ']';
        // Each arrow must move exactly one logical character. Keep complex
        // graphemes, bidirectional text, control keys and embedded objects out.
        if (Edit.Before.Length is < 1 or > 48 || Edit.After.Length is < 1 or > 48 ||
            Edit.Start < 0 || Tail is < 1 or > MaxTail || Edit.Before == Edit.After ||
            !Source.Text.AsSpan(Edit.Start, Edit.Before.Length).SequenceEqual(Edit.Before) ||
            !Edit.Before.All(Word) || !Edit.After.All(Word) ||
            Source.Text.Length + Edit.After.Length - Edit.Before.Length > ChatSession.MaxLength) return false;
        foreach (char c in Source.Text.AsSpan(Source.Text.Length - Tail))
            if (!Word(c) && !"\u00a0!:?…*~_|".Contains(c)) return false;
        foreach (char c in Source.Text.AsSpan(Source.Text.LastIndexOf('\n') + 1))
            if (c is >= '\u0590' and <= '\u08ff' or >= '\u200b' and <= '\u200f' or >= '\u202a' and <= '\u202e'
                or >= '\u2066' and <= '\u2069' or >= '\ufb1d' and <= '\ufeff' or '\ufffc') return false;
        return true;
    }
}

internal sealed class ChatSession(CorrectionEngine engine)
{
    internal const int MaxLength = 4096;
    private ChatDraft? previous;
    private ChatChange? undo;
    private int? pendingFrom;

    internal void Reset() { previous = null; pendingFrom = null; undo = null; }

    internal ChatChange? Observe(ChatDraft current, bool followLayout = false)
    {
        var old = previous;
        previous = current;
        if (old == current && pendingFrom == null) return null;
        undo = null;
        int start = pendingFrom ?? old?.Text.Length ?? 0;
        pendingFrom = null;
        if (old == null || current.Identity != old.Identity || current.Text.Length > MaxLength ||
            current.Text.Length - start is < 1 or > 12 ||
            !current.Text.StartsWith(old.Text, StringComparison.Ordinal)) return null;
        var edit = engine.AtMessageBoundary(current.Text, start);
        // Do not turn an unseen paste or an existing draft into a replacement.
        if (edit == null || edit.Start >= start) return null;
        var proposal = new ChatChange(current, edit);
        if (!proposal.Safe()) return null;
        pendingFrom = start;
        var trimmed = proposal.Trim();
        return followLayout ? trimmed with { Language = KeyboardLayout.Target(engine, edit) } : trimmed;
    }

    // Only offer undo against the exact expected post-edit state. No delayed retry.
    internal void Sent(ChatChange edit, bool reversing = false)
    {
        pendingFrom = null;
        previous = edit.Result;
        undo = reversing ? null : edit;
    }

    internal ChatChange? Undo(ChatDraft current)
    {
        if (undo == null || current != undo.Result) return null;
        var e = undo.Edit;
        return new(current, new(e.Start, e.After, e.Before));
    }
}
