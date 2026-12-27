using System.Runtime.InteropServices;
using Untypo.Rules;

namespace Untypo.Desktop;

internal interface IChatInput
{
    long Now { get; }
    uint? Stamp { get; }
    bool Ready { get; }
    bool Focused(ChatTarget target);
    ChatDraft? Read(ChatTarget target);
    bool Commit(ChatTarget target, uint stamp, ChatChange edit);
}

// The tray thread owns state, permissions and all writes. At most one UIA
// read runs on a worker, including when a slow provider outlives a pause.
internal sealed class ChatMonitor(CorrectionEngine engine, IChatInput input)
{
    private readonly ChatSession session = new(engine);
    private ChatTarget? owner;
    private uint? sampled;
    private int generation;
    private long undoUntil;
    private bool reading, pending;

    internal void Reset()
    {
        if (owner == null) return;
        generation++;
        owner = null;
        sampled = null;
        pending = false;
        undoUntil = 0;
        session.Reset();
    }

    internal void RequestUndo(ChatTarget target)
    {
        if (owner != target) return;
        generation++;
        undoUntil = input.Now + 750;
    }

    internal async Task Poll(ChatTarget target)
    {
        if (owner != target) { Reset(); owner = target; }
        if (reading || input.Stamp is not { } stamp) return;
        if (input.Now > undoUntil) undoUntil = 0;
        bool undo = undoUntil != 0;
        if (!pending && !undo && sampled == stamp) return;
        long start = input.Now;
        uint age = unchecked((uint)start - stamp);
        if (age > 750) { Reset(); return; }
        int ticket = generation;
        bool Valid()
        {
            if (generation != ticket) return false;
            long now = input.Now;
            if (now - start >= 250 || unchecked((uint)now - stamp) > 750 || !input.Focused(target))
            {
                Reset();
                return false;
            }
            return input.Stamp == stamp;
        }
        reading = true;
        try
        {
            var draft = await Task.Run(() => input.Read(target));
            if (!Valid()) return;
            // A provider can still expose the pre-keypress text on the first tick.
            // Recheck once after that short interval, even if input has stopped.
            sampled = age < 35 ? null : stamp;
            if (draft == null) { session.Reset(); undoUntil = 0; pending = false; return; }
            var change = undo ? session.Undo(draft) : session.Observe(draft);
            pending = change != null;
            if (change == null) { undoUntil = 0; return; }
            // Allow key release and the application's own edit processing first.
            if (age < 35 || !input.Ready || !Valid()) return;

            var fresh = await Task.Run(() => input.Read(target));
            if (!Valid() || !input.Ready) return;
            if (fresh != draft) { Reset(); return; }
            undoUntil = 0;
            pending = false;
            if (input.Commit(target, stamp, change)) session.Sent(change, undo);
            else Reset();
        }
        finally { reading = false; }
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
    public ChatDraft? Read(ChatTarget target) => ChatReader.Read(target);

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
