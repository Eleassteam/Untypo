using Untypo.Writing;

namespace Untypo.Desktop;

internal sealed partial class Workbench
{
    private Field? wheelSource;
    private Wheel wheel = new();
    private string shown = "";
    private Point? replyAnchor;

    private bool StillSelected(Field start)
    {
        var current = NativeField.Read(draft.Handle);
        return current != null && current.Start == start.Start && current.End == start.Start + shown.Length &&
            current.Text == start.Text.Remove(start.Start, start.End - start.Start).Insert(start.Start, shown);
    }

    internal void StartWheel(int delta, bool shift, bool synonym)
    {
        if (busy || replyAnchor != null) return;
        if (wheelSource != null && !StillSelected(wheelSource)) FinishWheel(false);
        if (wheelSource == null)
        {
            var selection = NativeField.Read(draft.Handle);
            if (selection == null || selection.Start == selection.End)
            { status.Text = "Сначала выделите текст."; return; }
            wheelSource = selection;
            shown = selection.Selection;
            wheel = new();
            remember.Stop();
        }
        var (kind, level) = wheel.Turn(delta, shift, synonym);
        var original = wheelSource.Selection;
        var next = level == 0 ? original : Writer.Quick(kind, original, level);
        if (next != shown)
        {
            if (draft.TextLength - shown.Length + next.Length > draft.MaxLength) return;
            draft.SelectedText = next;
            draft.Select(wheelSource.Start, next.Length);
            shown = next;
            remember.Stop();
        }
        status.Text = level == 0 ? "Исходный текст." : next == original
            ? "Для этой фразы нет быстрой замены. Попробуйте капсулу."
            : $"{Ui.Title(kind)} · {level} из 3. Отпустите Alt, чтобы оставить вариант, или нажмите Esc.";
    }

    internal void FinishWheel(bool accept)
    {
        if (wheelSource is not { } original) return;
        wheelSource = null;
        if (StillSelected(original) && shown != original.Selection)
        {
            // Restore the baseline first so native Ctrl+Z undoes the full gesture in one step.
            draft.SelectedText = original.Selection;
            draft.Select(original.Start, original.End - original.Start);
            if (accept && Insert(original, original, shown)) draft.Select(original.Start, shown.Length);
        }
        remember.Stop();
        if (options.KeepDrafts && !paused) remember.Start();
        live.IgnoreNext(NativeField.Read(draft.Handle));
        status.Text = Mode();
    }

    private void StartReply(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.XButton1 || draft.SelectionLength == 0 || wheelSource != null) return;
        replyAnchor = e.Location;
        draft.Capture = true;
        status.Text = "Вверх — согласиться, вправо — отказать, вниз — перенести, влево — уточнить.";
    }

    private ActionKind? Direction(Point position) => replyAnchor is Point anchor ?
        Wheel.Reply(position.X - anchor.X, position.Y - anchor.Y, LogicalToDeviceUnits(24)) : null;

    private void MoveReply(object? sender, MouseEventArgs e)
    {
        if (replyAnchor == null) return;
        status.Text = Direction(e.Location) is { } kind
            ? Ui.Title(kind) + ". Отпустите кнопку для просмотра."
            : "Вверх — да, вправо — нет, вниз — перенести, влево — уточнить.";
    }

    private void EndReply(object? sender, MouseEventArgs e)
    {
        if (replyAnchor == null || e.Button != MouseButtons.XButton1) return;
        var action = Direction(e.Location);
        replyAnchor = null;
        draft.Capture = false;
        status.Text = Mode();
        if (action.HasValue) EditDraft(action.Value);
    }
}
