using System.Runtime.InteropServices;
using Untypo.Localization;

namespace Untypo.Desktop;

// Capture a revision only for a user-requested clipboard preview. Comparing
// sequence numbers does not require opening or rereading the current clipboard.
internal sealed class ClipboardSession(Func<string> read, Func<string, bool> write, Func<uint> sequence)
{
    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    internal ClipboardSession() : this(() => Clipboard.GetText(TextDataFormat.UnicodeText),
        Ui.Copy, GetClipboardSequenceNumber) { }

    private uint? revision;
    public string? Notice { get; private set; }

    public string Read()
    {
        revision = sequence();
        string text;
        try { text = read(); }
        catch (ExternalException)
        {
            Notice = Loc.T("ClipboardBusyRead");
            return "";
        }
        Notice = revision != sequence() ? Loc.T("ClipboardChangedRead")
            : text.Length > 65536 ? Loc.T("ClipboardTooLarge")
            : string.IsNullOrWhiteSpace(text) ? Loc.T("ClipboardEmpty")
            : null;
        return Notice == null ? text : "";
    }

    public string? Copy(string text, bool replace = false)
    {
        if (!replace && revision is { } expected && (expected == 0 || sequence() != expected))
            return Loc.T("ClipboardChangedWrite");
        if (!write(text)) return Loc.T("ClipboardBusyWrite");
        revision = sequence();
        return null;
    }
}
