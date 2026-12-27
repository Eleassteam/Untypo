using System.Runtime.InteropServices;

namespace Untypo.Desktop;

internal static class ChatKeys
{
    // The native INPUT union is as large as MOUSEINPUT on both architectures.
    [StructLayout(LayoutKind.Sequential)]
    private struct Mouse { public int X, Y; public uint Data, Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Explicit)]
    private struct Payload
    {
        [FieldOffset(0)] public Mouse Mouse;
        [FieldOffset(0)] public Keyboard Keyboard;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Input
    {
        internal uint Type;
        private Payload data;
        internal readonly ushort Key => data.Keyboard.Key;
        internal readonly ushort Scan => data.Keyboard.Scan;
        internal readonly uint Flags => data.Keyboard.Flags;
        internal Input(ushort key, ushort scan, uint flags)
        {
            Type = 1;
            data.Keyboard = new Keyboard { Key = key, Scan = scan, Flags = flags };
        }
    }

    // One batch, no clipboard, no activation, no Delete/Backspace/Enter.
    // Move across the separator, replace only the word, then cross back.
    internal static Input[] Build(ChatChange edit)
    {
        if (!edit.Safe()) return [];
        const ushort left = 0x25, right = 0x27, shift = 0x10;
        const uint extended = 1, up = 2, unicode = 4;
        var keys = new List<Input>();
        void Arrow(ushort key, int count)
        {
            for (int i = 0; i < count; i++)
            {
                keys.Add(new(key, 0, extended));
                keys.Add(new(key, 0, extended | up));
            }
        }
        Arrow(left, edit.Tail);
        keys.Add(new(shift, 0, 0));
        Arrow(left, edit.Edit.Before.Length);
        keys.Add(new(shift, 0, up));
        foreach (char c in edit.Edit.After)
        {
            keys.Add(new(0, c, unicode));
            keys.Add(new(0, c, unicode | up));
        }
        Arrow(right, edit.Tail);
        return keys.ToArray();
    }
}
