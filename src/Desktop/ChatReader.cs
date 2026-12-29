using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace Untypo.Desktop;

internal enum Messenger { Telegram, Discord, Editor, Browser }
internal readonly record struct ChatTarget(nint Window, nint Control, uint Pid, Messenger App)
{
    internal bool Codex { get; init; }
    internal bool Focused => Pid != 0 && Window != 0 && Control != 0 &&
        NativeField.Focus() == (Window, Control, Pid);
}

// UI Automation is read-only here. ValuePattern.SetValue would replace all
// markup in the editor. Never select a range or focus a UIA element.
internal static class ChatReader
{
    private static readonly string[] Sensitive = ["password", "passwd", "passcode", "secret", "token", "otp",
        "verification", "one-time", "one_time", "authcode", "securitycode", "creditcard", "cardnumber",
        "cc-number", "cvc", "cvv", "pin-code", "email", "username", "login", "addressbar", "urlbar",
        "omnibox", "search", "terminal", "monaco", "xterm", "codemirror", "парол", "поиск",
        "api-key", "api_key", "apikey", "private-key", "recovery", "mnemonic", "card-number", "2fa",
        "pin_code", "секрет", "токен", "код подтверждения", "номер карты"];

    internal static ChatOutcome BlockingReason(string type, string id, bool browser, bool password)
    {
        if (password || Sensitive.Any((type+" "+id).ToLowerInvariant().Contains)) return ChatOutcome.Protected;
        // Chromium exposes the site's class list via UIA. Yield before requesting text.
        if (browser && type.Split(' ').Contains("untypo-extension-active")) return ChatOutcome.Extension;
        return ChatOutcome.None;
    }

    internal static bool EligibleEditor(string framework, string type, string id, bool browser, bool inDocument,
        bool multiline = false)
    {
        if (BlockingReason(type,id,browser,false)!=ChatOutcome.None) return false;
        if (browser && !inDocument) return false;
        string tag = (type + " " + id).ToLowerInvariant();
        // Chromium also exposes single-line login and payment fields as Edit.
        // Only recognizable writing surfaces may use the desktop adapter.
        return multiline || !(browser || framework == "Chrome") ||
            tag.Contains("prosemirror") || tag.Contains("textarea") || tag.Contains("text-area") ||
            tag.Contains("contenteditable") || tag.Contains("slate") || tag.Contains("lexical") ||
            tag.Contains("tiptap") || tag.Contains("composer") || tag.Contains("ql-editor") ||
            tag.Contains("prompt-text") || tag.Contains("message-input");
    }

    private static bool InDocument(AutomationElement node, uint pid)
    {
        for (int depth = 0; depth < 16; depth++)
        {
            node = TreeWalker.RawViewWalker.GetParent(node);
            if (node == null || node.Current.ProcessId != pid) return false;
            if (node.Current.ControlType == ControlType.Document) return true;
        }
        return false;
    }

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

    internal static bool RichEditor(Messenger app,string framework,string type,ControlType role)
    {
        if (role == ControlType.Document)
            return app == Messenger.Editor && framework == "WPF" && type == "RichTextBox";
        return role == ControlType.Group && app is (Messenger.Editor or Messenger.Browser) &&
            framework == "Chrome" && type.Split(' ').Contains("ProseMirror",StringComparer.OrdinalIgnoreCase);
    }

    internal static TextPattern? Editor(AutomationElement element, uint pid, Messenger app)
    {
        var role = element.Current.ControlType;
        bool rich = role != ControlType.Edit && RichEditor(app,element.Current.FrameworkId,element.Current.ClassName,role);
        if ((role != ControlType.Edit && !rich) || element.Current.IsOffscreen ||
            !element.Current.IsKeyboardFocusable || SelectionReader.Available(element, pid,rich) is not { } pattern)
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
        bool supported = app is Messenger.Editor or Messenger.Browser
            ? EligibleEditor(element.Current.FrameworkId, element.Current.ClassName, element.Current.AutomationId,
                app == Messenger.Browser, app == Messenger.Browser && InDocument(element, pid))
            : IsComposer(app, element.Current.FrameworkId, element.Current.ClassName, parents);
        if (!supported) return null;
        if (element.TryGetCurrentPattern(ValuePattern.Pattern,out var value))
            return value is ValuePattern editable && !editable.Current.IsReadOnly ? pattern : null;
        // A contenteditable without role=textbox may expose only TextPattern.
        return rich && pattern.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is false
            ? pattern : null;
    }

    internal static string? AtEnd(TextPattern pattern) => AtCaret(pattern,"",false,out _)?.Text;

    internal static bool SameVisualEnd(System.Windows.Rect[] caret,System.Windows.Rect[] end) =>
        caret is [var a] && end is [var b] && a.Height is > 0 and < 300 && a.Width is >= 0 and <= 4 &&
        a == b && double.IsFinite(a.X) && double.IsFinite(a.Y);

    // Blink can order the same insertion point differently at the text leaf
    // and at the editor root. Never snap a genuine mid-word caret to the end.
    private static bool VisualEnd(AutomationElement editor, TextPatternRange caret, TextPatternRange document)
    {
        if (editor.Current.FrameworkId != "Chrome") return false;
        var last = document.Clone();
        last.MoveEndpointByRange(TextPatternRangeEndpoint.Start,last,TextPatternRangeEndpoint.End);
        if (!SameVisualEnd(caret.GetBoundingRectangles(),last.GetBoundingRectangles())) return false;
        var node = caret.GetEnclosingElement();
        for (int i = 0; node != null && i < 10; i++)
        {
            if (Automation.Compare(node,editor)) return true;
            node = TreeWalker.RawViewWalker.GetParent(node);
        }
        return false;
    }

    internal static ChatDraft? AtCaret(TextPattern pattern, string identity, bool split, out Rectangle anchor,
        AutomationElement? editor = null)
    {
        anchor = Rectangle.Empty;
        const TextPatternRangeEndpoint start = TextPatternRangeEndpoint.Start, end = TextPatternRangeEndpoint.End;
        var selection = pattern.GetSelection();
        if (selection is not [var caret] || caret.CompareEndpoints(start, caret, end) != 0) return null;
        var document = pattern.DocumentRange;
        if (caret.CompareEndpoints(start, document, start) < 0) return null;
        int relative = caret.CompareEndpoints(end,document,end);
        if (relative > 0 && editor != null && VisualEnd(editor,caret,document)) relative = 0;
        if (relative > 0) return null;
        string suffix = "";
        string? whole = null;
        if (relative < 0)
        {
            if (!split) return null;
            whole = document.GetText(ChatSession.MaxLength + 1);
            if (whole.Length > ChatSession.MaxLength) return null;
            var right = document.Clone();
            right.MoveEndpointByRange(start,caret,end);
            suffix = right.GetText(ChatSession.MaxLength + 1);
            if (suffix.Length > ChatSession.MaxLength) return null;
            document.MoveEndpointByRange(end,caret,start);
        }
        string text = document.GetText(ChatSession.MaxLength + 1);
        if (text.Length + suffix.Length > ChatSession.MaxLength) return null;
        // Decline inconsistent ranges, including providers that drop embedded objects.
        if (whole != null && whole != text + suffix) return null;
        try
        {
            var rects = caret.GetBoundingRectangles();
            if (rects.Length == 0 && text.Length > 0)
            {
                var previous = caret.Clone();
                previous.MoveEndpointByUnit(start,TextUnit.Character,-1);
                rects = previous.GetBoundingRectangles();
            }
            if (rects.Length > 0 && rects[^1] is { Height: > 0 and < 300 } r)
                anchor = new Rectangle((int)r.Right,(int)r.Top,1,(int)Math.Ceiling(r.Height));
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or NotSupportedException) { }
        return new(identity,text,suffix);
    }

    // Call from a worker. Late results cannot issue input themselves.
    internal static ChatDraft? Read(ChatTarget target, out Rectangle anchor, out ChatOutcome reason)
    {
        anchor = Rectangle.Empty;
        reason = ChatOutcome.Unavailable;
        try
        {
            if (!target.Focused) return null;
            var element = AutomationElement.FocusedElement;
            if (element == null || !element.Current.HasKeyboardFocus || element.Current.ProcessId != target.Pid) return null;
            ChatOutcome Refusal()
            {
                var cause = BlockingReason(element.Current.ClassName,element.Current.AutomationId,
                    target.App==Messenger.Browser,element.Current.IsPassword);
                return cause == ChatOutcome.None ? ChatOutcome.Unsupported : cause;
            }
            reason = ChatOutcome.Unsupported;
            if (target.App == Messenger.Browser && element.Current.FrameworkId == "Gecko")
            {
                if (element.Current.ControlType != ControlType.Edit || element.Current.IsOffscreen ||
                    !element.Current.IsKeyboardFocusable || !element.Current.IsEnabled ||
                    element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty,true) is not false ||
                    !EligibleEditor("Gecko",element.Current.ClassName,element.Current.AutomationId,
                        true,InDocument(element,target.Pid),true)) { reason=Refusal(); return null; }
                var result = BrowserText.Read(element,target.Window,out anchor);
                return element.Current.HasKeyboardFocus && target.Focused ? result : null;
            }
            if (Editor(element, target.Pid, target.App) is not { } pattern) { reason=Refusal(); return null; }
            int[] id = element.GetRuntimeId();
            if (id.Length == 0 || AtCaret(pattern,string.Join(".",id),true,out anchor,element) is not { } draft ||
                !element.Current.HasKeyboardFocus || !target.Focused) return null;
            return draft;
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or
            UnauthorizedAccessException or ArgumentException or COMException or NotSupportedException or TimeoutException)
        { reason=ChatOutcome.Unavailable; return null; }
    }
}
