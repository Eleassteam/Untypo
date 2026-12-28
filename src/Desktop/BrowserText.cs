using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows.Automation;
using Accessibility;

namespace Untypo.Desktop;

// Gecko exposes editable text and caret through IAccessible2 (IA2), not UIA TextPattern.
// Slot numbers follow official IDL (one declared method = one vtable slot; placeholders never called).
[SupportedOSPlatform("windows")]
internal static class BrowserText
{
    internal static bool Writable(int ia2, int state) => (ia2 & 0x2208) == 0x208 && (state & 0x20008045) == 4;

    internal static ChatDraft? Read(AutomationElement editor, nint window, out Rectangle anchor)
    {
        anchor = Rectangle.Empty;
        try
        {
            Guid iid = typeof(IAccessible).GUID;
            Guid iid2 = new("E89F726E-C4F4-4c19-BB19-B647D7FA8478");
            Guid iid3 = new("24FD2FFB-3AAD-4a08-8335-A3AD89C0FB4B");
            if (AccessibleObjectFromWindow(window, 0xFFFFFFFCu, ref iid, out IAccessible? root) != 0 || root == null) return null;
            if (root.accFocus is not IAccessible focused) return null;
            IAccessible? field = focused;
            for (int hop = 0; hop < 12 && field != null; hop++)
            {
                if (field.get_accRole(0) is int r && r == 42) break;
                try { field = field.accFocus as IAccessible; } catch { break; }
            }
            if (field == null || field.get_accRole(0) is not 42 || field.get_accState(0) is not int state ||
                field is not Services services) return null;

            Accessible2? acc2 = Query<Accessible2>(services, iid, iid2) ?? Query<Accessible2>(services, iid2, iid2);
            if (acc2 == null || acc2.States(out int ia2) != 0 || !Writable(ia2, state)) return null;

            field.accLocation(out int pxLeft, out int pyTop, out int pcxWidth, out int pcyHeight, 0);
            var box = editor.Current.BoundingRectangle;
            if (pcxWidth <= 0 || pcyHeight <= 0 || box.IsEmpty ||
                Math.Abs(box.Left - pxLeft) > 2 || Math.Abs(box.Top - pyTop) > 2 ||
                Math.Abs(box.Width - pcxWidth) > 2 || Math.Abs(box.Height - pcyHeight) > 2) return null;

            int[] runtimeId = editor.GetRuntimeId();
            if (runtimeId.Length == 0) return null;
            AccText? text = Query<AccText>(services, iid, iid3) ?? Query<AccText>(services, iid3, iid3);
            if (text == null) return null;
            if (text.SelectionCount(out int sel) != 0 || sel != 0) return null;

            if (text.Length(out int length) != 0 || length < 0 || length > ChatSession.MaxLength) return null;
            if (text.CaretOffset(out int caret) != 0 || caret < 0 || caret > length) return null;
            string value = length == 0 ? "" : ReadText(text, 0, length);
            if (value.Length != length) return null;
            if (text.CaretOffset(out int again) != 0 || again != caret || text.SelectionCount(out int sel2) != 0 || sel2 != 0) return null;

            if (caret > 0 && text.Extents(caret - 1, 0, out int x, out int y, out int width, out int height) == 0 && height > 0 && height < 300)
                anchor = new Rectangle(x + width, y, 1, height);

            string identity = string.Join(".", runtimeId);
            return new ChatDraft(identity, value[..caret], value[caret..]);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or NotImplementedException or
            InvalidOperationException or ArgumentException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static T? Query<T>(Services services, Guid service, Guid iid) where T : class
        => services.QueryService(ref service, ref iid, out object result) == 0 ? result as T : null;

    private static string ReadText(AccText text, int start, int end)
        => text.GetText(start, end, out string? value) == 0 ? value ?? "" : "";

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(nint hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessible acc);

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface Services
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object result);
    }

    // IAccessible2 inherits IAccessible (IDispatch): 7 IDispatch + 21 IAccessible = 28 slots before IA2 methods.
    // states is local method index 7 -> slot 28 + 7 = 35. InterfaceIsIUnknown prepends the 3 IUnknown slots.
    [ComImport, Guid("E89F726E-C4F4-4c19-BB19-B647D7FA8478"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface Accessible2
    {
        void _vt0();
        void _vt1();
        void _vt2();
        void _vt3();
        void _vt4();
        void _vt5();
        void _vt6();
        void _vt7();
        void _vt8();
        void _vt9();
        void _vt10();
        void _vt11();
        void _vt12();
        void _vt13();
        void _vt14();
        void _vt15();
        void _vt16();
        void _vt17();
        void _vt18();
        void _vt19();
        void _vt20();
        void _vt21();
        void _vt22();
        void _vt23();
        void _vt24();
        void _vt25();
        void _vt26();
        void _vt27();
        void _vt28();
        void _vt29();
        void _vt30();
        void _vt31();
        [PreserveSig] int States(out int state);
    }

    // IAccessibleText : IUnknown (3 slots): addSelection(3), attributes(4), caretOffset(5), characterExtents(6),
    // nSelections(7), offsetAtPoint(8), selection(9), text(10) ... nCharacters(17).
    [ComImport, Guid("24FD2FFB-3AAD-4a08-8335-A3AD89C0FB4B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface AccText
    {
        void _addSelection(); void _attributes();
        [PreserveSig] int CaretOffset(out int offset);
        [PreserveSig] int Extents(int offset, int coordinates, out int x, out int y, out int width, out int height);
        [PreserveSig] int SelectionCount(out int count);
        void _offsetAtPoint(); void _selection();
        [PreserveSig] int GetText(int start, int end, [MarshalAs(UnmanagedType.BStr)] out string text);
        void _textBefore(); void _textAfter(); void _textAt();
        void _removeSelection(); void _setCaret(); void _setSelection();
        [PreserveSig] int Length(out int count);
    }
}
