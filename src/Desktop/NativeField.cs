using System.Runtime.InteropServices;
using System.Text;

namespace Untypo.Desktop;

internal sealed record Field(nint Handle, string Text, int Start, int End, uint Process, bool Rich)
{
    public string Selection => Text[Start..End];
    public string Normalize(string value) => value.ReplaceLineEndings(Rich ? "\r" : "\r\n");
}

// Only the standard edit protocol. Never send input to a global focus target.
internal static class NativeField
{
    private const int MaxText = 65536;
    private const uint GetText = 0xD, GetLength = 0xE, GetSelection = 0xB0, SetSelection = 0xB1,
        ReplaceSelection = 0xC2, PasswordChar = 0xD2, TextLimit = 0xD5;
    private const int Password = 0x20, ReadOnly = 0x800, Numeric = 0x2000, Disabled = 0x08000000;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint h, StringBuilder name, int size);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetStyle(nint h, int index);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint h, out uint process);
    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(nint h, ref Point point);

    internal static Rectangle Caret(nint control)
    {
        var thread = GetWindowThreadProcessId(control, out _);
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        if (thread == 0 || !GetGUIThreadInfo(thread,ref info) || info.Focus != control ||
            info.Caret != control) return Rectangle.Empty;
        var pt = new Point(info.Left,info.Top);
        int height = info.Bottom - info.Top;
        return height > 0 && ClientToScreen(control,ref pt) ? new Rectangle(pt.X,pt.Y,1,height) : Rectangle.Empty;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, Menu, Move, Caret;
        public int Left,Top,Right,Bottom;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern nint Send(nint h, uint message, nint w, nint l, uint flags, uint ms, out nint answer);
    private static bool Try(nint h, uint msg, nint w, nint l, out nint result)
        => Send(h, msg, w, l, 0x22, 45, out result) != 0;

    public static (nint Window, nint Control, uint Pid) Focus()
    {
        var window = GetForegroundWindow();
        var thread = GetWindowThreadProcessId(window, out var pid);
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        if (thread == 0 || !GetGUIThreadInfo(thread, ref info) || (info.Flags & 0x1E) != 0 ||
            info.Active != window || info.Focus == 0 || GetWindowThreadProcessId(info.Focus, out var owner) == 0 ||
            owner != pid) return default;
        return (window, info.Focus, pid);
    }

    internal static string ClassName(nint h)
    {
        var name = new StringBuilder(128);
        return h != 0 && GetClassName(h, name, name.Capacity) > 0 ? name.ToString() : "";
    }

    internal static bool Standard(nint h, out bool rich)
    {
        var type = ClassName(h).ToUpperInvariant();
        rich = type is "RICHEDIT20W" or "RICHEDIT50W" or "RICHEDITD2DPT" or "RICHEDITD2D" ||
               type.StartsWith("WINDOWSFORMS10.RICHEDIT50W.", StringComparison.Ordinal);
        return rich || type == "EDIT" || type.StartsWith("WINDOWSFORMS10.EDIT.", StringComparison.Ordinal);
    }

    private static bool CanRead(nint h, out bool rich)
    {
        if (!Standard(h, out rich)) return false;
        int style = GetStyle(h, -16);
        return style != 0 && (style & (Password | ReadOnly | Numeric | Disabled)) == 0 &&
               Try(h, PasswordChar, 0, 0, out var mask) && mask == 0;
    }

    public static Field? Read(nint h)
    {
        if (!CanRead(h, out var rich) || GetWindowThreadProcessId(h, out var pid) == 0 ||
            !Try(h, GetLength, 0, 0, out var length) || length < 0 || length > MaxText) return null;
        // RichEdit returns CRLF from WM_GETTEXT, but selection offsets count each break once.
        int capacity = checked((int)length * (rich ? 2 : 1) + 2);
        var data = Marshal.AllocHGlobal(Math.Max(8, 2 * capacity));
        try
        {
            Marshal.WriteInt64(data, -1);
            if (!Try(h, GetSelection, data, data + 4, out _)) return null;
            int start = Marshal.ReadInt32(data), end = Marshal.ReadInt32(data, 4);
            if (start < 0 || end < start || !Try(h, GetText, capacity, data, out var copied) ||
                copied < 0 || copied >= capacity - 1) return null;
            var text = Marshal.PtrToStringUni(data, (int)copied)!;
            if (rich) text = text.ReplaceLineEndings("\r");
            if (end > text.Length || (!rich && copied != length) || text.Length > MaxText) return null;
            return new Field(h, text, start, end, pid, rich);
        }
        finally { Marshal.FreeHGlobal(data); }
    }

    public static bool Replace(Field expected, int start, int length, string value, int caret, bool requireFocus = false)
        => ReplaceEdits(expected, [(start, length, value)], caret, requireFocus, out _);

    // Keep the original offsets for validation. Apply shorter replacements first so
    // that both a batch and its inverse fit even when the field is already full.
    private static IEnumerable<(int Original, int Start, int Length, string Value)> InWriteOrder(
        IReadOnlyList<(int Start, int Length, string Value)> edits)
    {
        int removed = 0;
        foreach (var (start, length, value) in edits)
        {
            if (value.Length > length) continue;
            yield return (start, start, length, value);
            removed += length - value.Length;
        }
        foreach (var (start, length, value) in edits)
        {
            if (value.Length <= length) removed -= length - value.Length;
            else yield return (start, start - removed, length, value);
        }
    }

    public static bool ReplaceEdits(Field expected, IReadOnlyList<(int Start, int Length, string Value)> editsDescending,
        int finalCaret, bool requireFocus, out Field? after)
    {
        after = null;
        var h = expected.Handle;
        if (editsDescending.Count == 0 || !Try(h, TextLimit, 0, 0, out var limit)) return false;
        int maxEnd = expected.Text.Length;
        foreach (var (start, length, value) in editsDescending)
        {
            if (start < 0 || length < 0 || start > maxEnd - length ||
                value.Length > MaxText || value.Contains('\0')) return false;
            maxEnd = start;
            if ((value.Contains('\r') || value.Contains('\n')) && (GetStyle(h, -16) & 4) == 0) return false;
        }
        // Check every intermediate size before touching the first selection. RichEdit
        // uses one position per break, but Read's WM_GETTEXTLENGTH budget counts CRLF.
        int projected = expected.Text.Length;
        int breaks = expected.Rich ? expected.Text.AsSpan().Count('\r') : 0;
        foreach (var (original, _, length, value) in InWriteOrder(editsDescending))
        {
            projected += value.Length - length;
            if (expected.Rich)
                breaks += value.AsSpan().Count('\r') - expected.Text.AsSpan(original, length).Count('\r');
            if (projected + breaks > MaxText || (limit > 0 && projected > limit)) return false;
        }
        if (finalCaret < 0 || finalCaret > projected) return false;

        bool Matches(Field state) => Read(h) == state && (!requireFocus || Focus().Control == h);
        Field snapshot = expected;
        foreach (var (_, start, length, value) in InWriteOrder(editsDescending))
        {
            if (!ReferenceEquals(snapshot, expected) && (!Try(h, TextLimit, 0, 0, out limit) ||
                (limit > 0 && snapshot.Text.Length - length + value.Length > limit))) return false;
            if (!Matches(snapshot)) return false;
            if (snapshot.Start!=start || snapshot.End!=start+length)
            {
                if (!Try(h, SetSelection, start, start + length, out _)) return false;
                if (!Matches(snapshot with { Start = start, End = start + length })) return false;
            }
            var data = Marshal.StringToHGlobalUni(value);
            try
            {
                if (requireFocus && Focus().Control!=h) return false;
                if (!Try(h, ReplaceSelection, 1, data, out _)) return false;
            }
            finally { Marshal.FreeHGlobal(data); }
            var text = snapshot.Text.Remove(start, length).Insert(start, value);
            snapshot = snapshot with { Text = text, Start = start + value.Length, End = start + value.Length };
        }
        if (!Matches(snapshot)) return false;
        if (snapshot.Start != finalCaret)
        {
            if (!Try(h, SetSelection, finalCaret, finalCaret, out _)) return false;
            snapshot = snapshot with { Start = finalCaret, End = finalCaret };
            if (!Matches(snapshot)) return false;
        }
        after = snapshot;
        return true;
    }
}
