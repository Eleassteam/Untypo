using System.Runtime.InteropServices;
using Untypo.Rules;

namespace Untypo.Desktop;

// Primary language IDs in the low word of Windows input locale handles.
internal enum TypingLanguage { None, English = 0x09, Russian = 0x19 }

internal static class KeyboardLayout
{
    internal static TypingLanguage Target(CorrectionEngine engine, TextEdit edit)
    {
        var (_, before, after) = edit;
        if (!engine.AutoLayout || before.Length != after.Length || before.Length < 2 ||
            engine.Personal.ContainsKey(before) || before[0] == '/') return TypingLanguage.None;

        // EndingAt can keep a trailing punctuation key as a literal separator.
        if (before[^1] == after[^1] && ",.;]".Contains(after[^1]))
        {
            before = before[..^1];
            after = after[..^1];
        }
        string mapped = CorrectionEngine.SwitchLayout(before.ToLowerInvariant()).Replace('ё', 'е');
        string result = after.ToLowerInvariant().Replace('ё', 'е');
        if (mapped != result) return TypingLanguage.None;
        if (result.All(c => c is >= 'а' and <= 'я')) return TypingLanguage.Russian;
        if (result.All(c => c is >= 'a' and <= 'z')) return TypingLanguage.English;
        return TypingLanguage.None;
    }

    internal static nint Pick(nint current, ReadOnlySpan<nint> installed, TypingLanguage target)
    {
        static TypingLanguage Language(nint handle) => (TypingLanguage)((long)handle & 0x3ff);
        var source = Language(current);
        if (target is not (TypingLanguage.English or TypingLanguage.Russian) ||
            source is not (TypingLanguage.English or TypingLanguage.Russian) || source == target) return 0;
        foreach (var layout in installed)
            if (Language(layout) == target) return layout;
        return 0;
    }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll")]
    private static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")]
    private static extern int GetKeyboardLayoutList(int count, [Out] nint[]? layouts);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(nint control, uint message, nint flags, nint layout);

    internal static nint[] Installed()
    {
        int count = GetKeyboardLayoutList(0, null);
        if (count <= 0) return [];
        var layouts = new nint[count];
        int read = GetKeyboardLayoutList(count, layouts);
        return read == count ? layouts : [];
    }

    internal static bool Post(nint control, nint layout)
    {
        const uint WM_INPUTLANGCHANGEREQUEST = 0x0050;
        return control != 0 && layout != 0 && PostMessage(control, WM_INPUTLANGCHANGEREQUEST, 0, layout);
    }

    // No cycling, synthetic shortcuts, loading new layouts or activating windows.
    internal static void Request((nint Window, nint Control, uint Pid) focus, TypingLanguage target)
    {
        if (target == TypingLanguage.None || focus.Control == 0 || NativeField.Focus() != focus) return;
        var thread = GetWindowThreadProcessId(focus.Control, out var pid);
        if (thread == 0 || pid != focus.Pid) return;
        var current = GetKeyboardLayout(thread);
        nint next = Pick(current, Installed(), target);
        if (next == 0 || current != GetKeyboardLayout(thread) || NativeField.Focus() != focus) return;
        Post(focus.Control, next);
    }
}
