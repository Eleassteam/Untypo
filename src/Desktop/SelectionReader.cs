using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace Untypo.Desktop;

// Read only an explicit selection for a user-initiated command. UI Automation providers
// may run on another thread, stall, disappear, or return missing properties.
internal static class SelectionReader
{
    private static readonly SemaphoreSlim pending = new(1, 1);

    // Capability checks must not request text, ranges or even a control's name.
    internal static TextPattern? Available(AutomationElement? element, uint pid, bool editableGroup = false)
    {
        if (pid == 0 || element == null || element.Current.ProcessId != pid ||
            element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not false ||
            !element.Current.IsEnabled) return null;
        var type = element.Current.ControlType;
        if (type != ControlType.Edit && type != ControlType.Document &&
            !(editableGroup && type == ControlType.Group)) return null;
        if (!element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) ||
            pattern is not TextPattern text || text.SupportedTextSelection == SupportedTextSelection.None) return null;
        return text;
    }

    internal static string? Read(AutomationElement? element, uint pid, Messenger? app = null)
    {
        // Only the matching, explicitly enabled adapter may admit a ProseMirror group.
        var text = element != null && element.Current.ControlType == ControlType.Group && app is { } adapter
            ? ChatReader.Editor(element,pid,adapter) : Available(element,pid);
        if (text == null) return null;
        var ranges = text.GetSelection();
        if (ranges?.Length != 1) return null;
        var selection = ranges[0].GetText(6001);
        return string.IsNullOrWhiteSpace(selection) || selection.Length > 6000 ? null : selection;
    }

    public static async Task<string?> FromFocus((nint Window, nint Control, uint Pid) origin, Messenger? app = null)
    {
        if (origin.Pid == 0 || !pending.Wait(0)) return null;
        var query = Task.Run(() =>
        {
            try
            {
                if (NativeField.Focus() != origin) return null;
                var element = AutomationElement.FocusedElement;
                if (element == null || !element.Current.HasKeyboardFocus) return null;
                var text = Read(element, origin.Pid, app);
                return element.Current.HasKeyboardFocus && NativeField.Focus() == origin ? text : null;
            }
            catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or
                UnauthorizedAccessException or ArgumentException or COMException or NotSupportedException or TimeoutException)
            { return null; }
            finally { pending.Release(); }
        });
        try { return await query.WaitAsync(TimeSpan.FromMilliseconds(800)); }
        catch (TimeoutException) { return null; }
    }
}
