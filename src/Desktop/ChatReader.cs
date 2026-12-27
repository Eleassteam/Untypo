using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace Untypo.Desktop;

internal enum Messenger { Telegram, Discord }
internal readonly record struct ChatTarget(nint Window, nint Control, uint Pid, Messenger App)
{
    internal bool Focused => Pid != 0 && Window != 0 && Control != 0 &&
        NativeField.Focus() == (Window, Control, Pid);
}

// UI Automation is read-only here. ValuePattern.SetValue would replace all
// markup in the editor. Never select a range or focus a UIA element.
internal static class ChatReader
{
    internal static bool IsComposer(Messenger app, string framework, string type, string[] parents)
    {
        static string Class(string name) => name.StartsWith("class ", StringComparison.Ordinal) ? name[6..] : name;
        return app switch
        {
            Messenger.Telegram => framework == "Qt" && Class(type) == "Ui::InputField::Inner" &&
                parents.Length == 3 && Class(parents[0]) == "Ui::InputField" &&
                Class(parents[1]) == "Ui::RpWidget" && Class(parents[2]) == "HistoryView::ChatWidget",
            Messenger.Discord => framework == "Chrome" && type.Contains("editor", StringComparison.OrdinalIgnoreCase)
                && type.Contains("slate", StringComparison.OrdinalIgnoreCase)
                && type.Contains("textArea", StringComparison.OrdinalIgnoreCase)
                && !type.Contains("search", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    internal static TextPattern? Editor(AutomationElement element, uint pid, Messenger app)
    {
        if (element.Current.ControlType != ControlType.Edit || element.Current.IsOffscreen ||
            !element.Current.IsKeyboardFocusable || SelectionReader.Available(element, pid) is not { } pattern)
            return null;
        string[] parents = [];
        if (app == Messenger.Telegram)
        {
            parents = new string[3];
            var node = element;
            for (int i = 0; i < parents.Length; i++)
            {
                node = TreeWalker.RawViewWalker.GetParent(node);
                if (node == null || node.Current.ProcessId != pid) return null;
                parents[i] = node.Current.ClassName;
            }
        }
        if (!IsComposer(app, element.Current.FrameworkId, element.Current.ClassName, parents) ||
            !element.TryGetCurrentPattern(ValuePattern.Pattern, out var value)
            || value is not ValuePattern editable || editable.Current.IsReadOnly) return null;
        return pattern;
    }

    internal static string? AtEnd(TextPattern pattern)
    {
        const TextPatternRangeEndpoint start = TextPatternRangeEndpoint.Start, end = TextPatternRangeEndpoint.End;
        var selection = pattern.GetSelection();
        if (selection is not [var caret] || caret.CompareEndpoints(start, caret, end) != 0) return null;
        var document = pattern.DocumentRange;
        if (caret.CompareEndpoints(end, document, end) != 0) return null;
        string text = document.GetText(ChatSession.MaxLength + 1);
        return text.Length <= ChatSession.MaxLength ? text : null;
    }

    // Call from a worker. Late results cannot issue input themselves.
    internal static ChatDraft? Read(ChatTarget target)
    {
        try
        {
            if (!target.Focused) return null;
            var element = AutomationElement.FocusedElement;
            if (element == null || !element.Current.HasKeyboardFocus ||
                Editor(element, target.Pid, target.App) is not { } pattern) return null;
            int[] id = element.GetRuntimeId();
            if (id.Length == 0 || AtEnd(pattern) is not { } text ||
                !element.Current.HasKeyboardFocus || !target.Focused) return null;
            return new(string.Join(".", id), text);
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or
            UnauthorizedAccessException or ArgumentException or COMException or NotSupportedException or TimeoutException)
        { return null; }
    }
}
