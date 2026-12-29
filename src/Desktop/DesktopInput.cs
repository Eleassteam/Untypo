using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Untypo.Localization;

namespace Untypo.Desktop;

// Register just the requested shortcuts, without installing keyboard hooks.
internal sealed class DesktopInput(nint local)
{
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint window, int id);

    private readonly HashSet<int> registered = [];
    private uint processId;
    private string processName = "";

    public string Configure(nint window, bool enabled, bool paused = false)
    {
        foreach (int key in registered) UnregisterHotKey(window, key);
        registered.Clear();
        if (!enabled) return "";
        List<Keys> unavailable = [];
        foreach (Keys key in new[] { Keys.Space, Keys.G, Keys.Z, Keys.J, Keys.P, Keys.B })
        {
            if (paused && key != Keys.P) continue;
            if (RegisterHotKey(window, (int)key, 0x4003, (uint)key)) registered.Add((int)key);
            else unavailable.Add(key);
        }
        return unavailable.Count == 0 ? "" : Loc.T("HotkeysBusy", string.Join(", ", unavailable));
    }

    public string Origin(Field? field) => field != null && field.Process == processId ? processName : "untypo";

    public string? AllowedApp(Preferences preferences, uint pid)
    {
        if (pid == 0 || pid == Environment.ProcessId || !(preferences.External || preferences.AllApps || preferences.CodexTyping)) return null;
        if (pid != processId)
        {
            processId = pid;
            processName = "";
            try
            {
                using var app = Process.GetProcessById((int)pid);
                processName = app.ProcessName;
            }
            catch (Exception e) when (e is ArgumentException or Win32Exception or InvalidOperationException) { return null; }
        }
        return preferences.Allows(processName) ? processName : null;
    }

    public Field? Current(Preferences preferences) => Current(preferences, NativeField.Focus());

    public static ChatTarget? ChatTargetFor(Preferences options, (nint Window, nint Control, uint Pid) focus, bool manual=false)
    {
        var (window, control, pid) = focus;
        if (!(options.ChatTyping || options.GeneralTyping) || (!manual && !options.Automatic) || window == 0 || control == 0 || pid == 0 ||
            pid == Environment.ProcessId) return null;
        if (NativeField.Standard(control, out _)) return null;
        string type = NativeField.ClassName(window);
        bool qt = options.TelegramTyping && type.StartsWith("Qt", StringComparison.Ordinal)
            && type.EndsWith("QWindowIcon", StringComparison.Ordinal);
        bool chrome = options.DiscordTyping && type == "Chrome_WidgetWin_1";
        if (!qt && !chrome && !options.GeneralTyping) return null;
        try
        {
            using var app = Process.GetProcessById((int)pid);
            var editor = options.EditorFor(app.ProcessName);
            if (editor == null || (editor == Messenger.Telegram && !qt) ||
                (editor == Messenger.Discord && !chrome)) return null;
            return new(window, control, pid, editor.Value) { Codex = Preferences.IsCodex(app.ProcessName) };
        }
        catch (Exception e) when (e is ArgumentException or Win32Exception or InvalidOperationException) { return null; }
    }

    public Field? Current(Preferences preferences, (nint Window, nint Control, uint Pid) focus)
    {
        var (_, control, pid) = focus;
        if (control == 0) return null;
        if (pid == Environment.ProcessId) return control == local ? NativeField.Read(local) : null;
        if (AllowedApp(preferences, pid) == null) return null;
        var field = NativeField.Read(control);
        return field?.Process == pid ? field : null;
    }
}
