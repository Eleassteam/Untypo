using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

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
        foreach (Keys key in new[] { Keys.Space, Keys.Z, Keys.J, Keys.P, Keys.B })
        {
            if (paused && key != Keys.P) continue;
            if (RegisterHotKey(window, (int)key, 0x4003, (uint)key)) registered.Add((int)key);
            else unavailable.Add(key);
        }
        return unavailable.Count == 0 ? "" : "Заняты сочетания Ctrl + Alt + " + string.Join(", ", unavailable);
    }

    public string Origin(Field? field) => field != null && field.Process == processId ? processName : "untypo";

    public string? AllowedApp(Preferences preferences, uint pid)
    {
        if (pid == 0 || pid == Environment.ProcessId || !preferences.External) return null;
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
