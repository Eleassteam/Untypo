using System.Runtime.InteropServices;
using Untypo.Rules;

namespace Untypo.Desktop;

internal enum ChatOutcome
{
    None, Unavailable, Changed, Unsupported, Waiting, Skipped, Suggested, Corrected, Unconfirmed, Undone,
    Extension, Protected
}

internal interface IChatInput
{
    long Now { get; }
    uint? Stamp { get; }
    bool Ready { get; }
    Rectangle Anchor => Rectangle.Empty;
    ChatOutcome ReadFailure => ChatOutcome.Unsupported;
    bool Focused(ChatTarget target);
    ChatDraft? Read(ChatTarget target);
    bool Commit(ChatTarget target, uint stamp, ChatChange edit);
    void SwitchLayout(ChatTarget target, TypingLanguage language);
}

// The tray thread owns state, permissions and all writes. At most one UIA
// read runs on a worker, including when a slow provider outlives a pause.
internal sealed class ChatMonitor(CorrectionEngine engine, IChatInput input, Action<string>? decline = null)
{
    private readonly ChatSession session = new(engine, decline);
    private ChatTarget? owner;
    private ChatDraft? interrupted;
    private TypingRate rate;
    internal int SuggestedInterval => rate.Interval(input.Now);
    private uint? sampled;
    private int generation;
    private long undoUntil;
    private bool reading, pending, confirming;
    internal ChatOutcome LastOutcome { get; private set; }
    internal ChatChange? Suggestion => session.Suggestion;
    internal TextEdit? Feedback => session.Feedback;
    internal Rectangle Anchor => input.Anchor;
    internal void Dismiss() => session.Dismiss();

    // Clicking the non-activating card updates the input stamp. Verify the complete
    // snapshot again against that new stamp, never re-focus or replay a click.
    internal async Task Accept(ChatTarget target)
    {
        if (owner != target || Suggestion is not { } suggestion) return;
        Dismiss();
        int ticket = ++generation;
        long start = input.Now;
        if (input.Stamp is not { } stamp) { LastOutcome=ChatOutcome.Unavailable; return; }
        LastOutcome=ChatOutcome.Changed;
        bool Valid() => generation == ticket && input.Now - start < 250 &&
            input.Focused(target) && input.Ready && input.Stamp == stamp;
        for (int i=0; reading && i<10 && Valid(); i++) await Task.Delay(10);
        if (reading || !Valid()) return;
        reading = true;
        try
        {
            var current = await Task.Run(() => input.Read(target));
            if (!Valid() || current != suggestion.Source) return;
            var edit = suggestion.Trim();
            await Send(target, ticket, stamp, edit, false);
            if (generation == ticket && LastOutcome == ChatOutcome.Corrected && undoUntil == 0)
                Accepted?.Invoke(suggestion.Edit);
        }
        finally { reading = false; }
    }

    internal void Reset(ChatOutcome outcome = ChatOutcome.None)
    {
        LastOutcome = outcome;
        if (owner == null) return;
        generation++;
        owner = null;
        interrupted = null;
        rate = default;
        sampled = null;
        pending = false;
        undoUntil = 0;
        session.Reset();
    }

    internal void RequestUndo(ChatTarget target)
    {
        if (owner != target) return;
        Dismiss();
        interrupted = null;
        // A key pressed during confirmation belongs to the edit already on screen.
        if (!confirming) generation++;
        undoUntil = input.Now + 750;
    }

    internal async Task Poll(ChatTarget target, bool followLayout = false, bool hints = true, CorrectionMode? mode = null)
    {
        if (owner != target) { Reset(); owner = target; }
        if (reading) return;
        if (input.Stamp is not { } stamp) { Reset(ChatOutcome.Unavailable); return; }
        if (input.Now > undoUntil) undoUntil = 0;
        bool undo = undoUntil != 0;
        if (!pending && !undo && sampled == stamp) return;
        long start = input.Now;
        uint age = unchecked((uint)start - stamp);
        if (age > 750) { Reset(ChatOutcome.Unavailable); return; }
        int ticket = generation;
        bool Valid()
        {
            if (generation != ticket) return false;
            long now = input.Now;
            if (now - start >= 250 || unchecked((uint)now - stamp) > 750 || !input.Focused(target))
            {
                Reset(ChatOutcome.Changed);
                return false;
            }
            if (input.Stamp == stamp) return true;
            LastOutcome=ChatOutcome.Changed;
            return false;
        }
        reading = true;
        try
        {
            var draft = await Task.Run(() => input.Read(target));
            if (!Valid())
            {
                // A new input timestamp during a read forbids a write. Keep the
                // snapshot only as a possible prefix of the next stable read.
                if (generation == ticket && !undo)
                {
                    interrupted = draft != null && session.Continues(draft) && input.Stamp != null ? draft : null;
                    if (interrupted != null) rate.Activate(input.Now);
                }
                return;
            }
            if (draft == null)
            {
                rate = default;
                interrupted = null;
                sampled = stamp;
                session.Reset();
                undoUntil = 0;
                pending = false;
                LastOutcome = input.ReadFailure;
                return;
            }
            // A slow editor may still expose the pre-keypress text a tick later.
            // Clearing sampled once permits a single retry without an idle read loop.
            bool unchanged = session.Unchanged(draft);
            if (!unchanged) rate.Activate(input.Now);
            bool lagging = sampled.HasValue && sampled != stamp && !undo && age < 175 && unchanged;
            sampled = age < 35 || lagging ? null : stamp;
            ChatChange? change;
            var originalMode = engine.Mode;
            try
            {
                engine.Mode = mode ?? originalMode;
                if (!undo && interrupted is { } part && draft.Extends(part))
                    session.Observe(part,hints:false);
                interrupted = null;
                change = undo ? session.Undo(draft,includeTyping:true) : session.Observe(draft, followLayout,hints);
            }
            finally { engine.Mode = originalMode; }
            pending = change != null;
            if (change == null)
            {
                undoUntil = 0;
                if (undo) { session.Reset(); LastOutcome = ChatOutcome.Changed; }
                else if (!unchanged) LastOutcome = Suggestion != null ? ChatOutcome.Suggested : ChatOutcome.Skipped;
                return;
            }
            // Allow key release and the application's own edit processing first.
            LastOutcome=ChatOutcome.Waiting;
            if (age < 35 || !input.Ready || !Valid()) return;

            var fresh = await Task.Run(() => input.Read(target));
            if (!Valid() || !input.Ready) return;
            if (fresh != draft) { Reset(ChatOutcome.Changed); return; }
            undoUntil = 0;
            pending = false;
            await Send(target, ticket, stamp, change, undo);
        }
        finally { reading = false; }
    }

    internal event Action<TextEdit>? Corrected;
    internal event Action<TextEdit>? Accepted;

    private async Task Send(ChatTarget target, int ticket, uint stamp, ChatChange edit, bool undo)
    {
        confirming = true;
        try
        {
            if (!input.Commit(target, stamp, edit)) { Reset(ChatOutcome.Unconfirmed); return; }
            await Confirm(target, ticket, edit, undo);
        }
        finally { confirming = false; }
    }

    // SendInput only queues input. Never learn, offer undo or retry a write
    // when the provider cannot confirm the exact editor, result and caret.
    private async Task Confirm(ChatTarget target, int ticket, ChatChange change, bool undo)
    {
        long start = input.Now;
        bool Valid() => ticket == generation && input.Now - start < 150 &&
            input.Focused(target) && (input.Ready || undoUntil != 0);
        foreach (int delay in new[] { 16, 30 })
        {
            await Task.Delay(delay);
            if (!Valid() || input.Stamp is not { } stamp) break;
            var actual = await Task.Run(() => input.Read(target));
            if (!Valid() || input.Stamp != stamp) break;
            if (actual == change.Source) continue;
            if (change.ConfirmedBy(actual) is not { } confirmed) break;
            session.Sent(confirmed, undo);
            pending = session.Pending;
            sampled = stamp;
            LastOutcome = undo ? ChatOutcome.Undone : ChatOutcome.Corrected;
            if (!undo && change.Feedback is { } note) Corrected?.Invoke(note);
            if (confirmed.Language != TypingLanguage.None && undoUntil == 0)
                input.SwitchLayout(target, confirmed.Language);
            return;
        }
        if (ticket == generation) Reset(ChatOutcome.Unconfirmed);
    }
}

internal sealed class WindowsChatInput : IChatInput
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInput input);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, [In] ChatKeys.Input[] input, int size);

    public long Now => Environment.TickCount64;
    public uint? Stamp
    {
        get
        {
            var value = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
            return GetLastInputInfo(ref value) ? value.Time : null;
        }
    }

    // No keyboard hooks, no key history. Only check modifiers and mouse buttons.
    private static readonly Keys[] Modifiers = [Keys.ShiftKey, Keys.ControlKey, Keys.Menu,
        Keys.LWin, Keys.RWin, Keys.LButton, Keys.RButton, Keys.MButton];
    public bool Ready => !Modifiers.Any(key => GetAsyncKeyState((int)key) < 0);
    public bool Focused(ChatTarget target) => target.Focused;
    public Rectangle Anchor { get; private set; }
    public ChatOutcome ReadFailure { get; private set; }
    public ChatDraft? Read(ChatTarget target)
    {
        var draft = ChatReader.Read(target,out var anchor,out var reason);
        Anchor = anchor;
        ReadFailure = reason;
        return draft;
    }
    public void SwitchLayout(ChatTarget target, TypingLanguage language) =>
        KeyboardLayout.Request((target.Window, target.Control, target.Pid), language);

    public bool Commit(ChatTarget target, uint stamp, ChatChange edit)
    {
        var keys = ChatKeys.Build(edit);
        int size = Marshal.SizeOf<ChatKeys.Input>();
        // SendInput has no HWND argument. Shrink the race window by checking
        // the thread, process and last input immediately before the single call.
        if (keys.Length == 0 || !Ready || !target.Focused || Stamp != stamp) return false;
        uint sent = SendInput((uint)keys.Length, keys, size);
        if (sent == keys.Length) return true;
        // A partial batch must not leave our Shift down. Never replay text.
        int shiftDown = edit.Tail * 2;
        int shiftUp = shiftDown + 1 + edit.Edit.Before.Length * 2;
        if (sent > shiftDown && sent <= shiftUp) SendInput(1, [keys[shiftUp]], size);
        return false;
    }
}
