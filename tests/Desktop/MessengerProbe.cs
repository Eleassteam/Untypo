using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Untypo.Desktop;

// Opt-in compatibility check. Never request window titles, field names, values,
// selection ranges or clipboard data. Do not activate, type into or modify windows.
internal static class MessengerProbe
{
    private delegate bool Visit(nint window, nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Visit visit, nint data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint window, Visit visit, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);

    internal static int Run()
    {
        foreach (var name in new[] { "Telegram", "Discord", "Codex", "ChatGPT" })
        {
            var owners = new HashSet<uint>();
            foreach (var process in Process.GetProcessesByName(name))
                using (process) owners.Add((uint)process.Id);
            var windows = new List<(nint Handle, uint Pid)>();
            EnumWindows((window, _) =>
            {
                if (GetWindowThreadProcessId(window, out var owner) != 0 && owners.Contains(owner)
                    && IsWindowVisible(window)) windows.Add((window, owner));
                return true;
            }, 0);
            if (windows.Count == 0) Console.WriteLine($"{name}: no visible window");
            foreach (var (window, pid) in windows)
            {
                int standard = NativeField.Standard(window, out _) ? 1 : 0;
                EnumChildWindows(window, (child, data) =>
                {
                    if (GetWindowThreadProcessId(child, out var owner) != 0 && owner == pid &&
                        IsWindowVisible(child) && NativeField.Standard(child, out _)) standard++;
                    return true;
                }, 0);
                var options = new Preferences();
                options.EnableChats();
                // Validate the same window and PID filter used during typing, without requesting focus.
                options.CodexTyping = true;
                var adapter = Preferences.IsCodex(name) ? Messenger.Editor : Enum.Parse<Messenger>(name);
                bool allowed = DesktopInput.ChatTargetFor(options, (window, window, pid))?.App == adapter;
                Console.Write($"{name} {NativeField.ClassName(window)}: match={allowed}, native={standard}, ");
                try
                {
                    var result = Task.Run(() => Candidates(window, pid, adapter))
                        .WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
                    Console.WriteLine(result);
                }
                catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or
                    UnauthorizedAccessException or ArgumentException or COMException or NotSupportedException or TimeoutException)
                { Console.WriteLine($"UIA unavailable ({e.GetType().Name})"); }
            }
        }
        return 0;
    }

    private static string Candidates(nint window, uint pid, Messenger app)
    {
        var root = AutomationElement.FromHandle(window);
        if (root.Current.ProcessId != pid) return "UIA unavailable (owner changed)";
        var types = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group));
        int edit = 0, document = 0, supportedEdits = 0, supportedDocuments = 0;
        int composers = 0;
        foreach (AutomationElement element in root.FindAll(TreeScope.Subtree, types))
        {
            if(element.Current.ControlType==ControlType.Group)
            {
                if(app==Messenger.Editor && ChatReader.RichEditor(app,element.Current.FrameworkId,
                    element.Current.ClassName,ControlType.Group) &&
                    SelectionReader.Available(element,pid,true)!=null) composers++;
                continue;
            }
            bool supportsSelection = SelectionReader.Available(element, pid) != null;
            if (element.Current.ControlType == ControlType.Edit)
            {
                edit++;
                if (supportsSelection) supportedEdits++;
                if (supportsSelection && ChatReader.Editor(element, pid, app) != null &&
                    element.GetRuntimeId() is { Length: > 0 }) composers++;
            }
            else
            {
                document++;
                if (supportsSelection) supportedDocuments++;
            }
        }
        return $"UIA selection candidates: Edit {supportedEdits}/{edit}, Document {supportedDocuments}/{document} " +
            $"composer candidates={composers}";
    }
}
