using System.Runtime.InteropServices;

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
            Notice = "Буфер занят. Вставьте текст сюда с Ctrl + V.";
            return "";
        }
        Notice = revision != sequence() ? "Буфер изменился. Вставьте нужный текст с Ctrl + V."
            : text.Length > 65536 ? "Скопируйте фрагмент до 65 536 символов."
            : string.IsNullOrWhiteSpace(text) ? "В буфере нет текста. Введите сообщение в верхнее поле."
            : null;
        return Notice == null ? text : "";
    }

    public string? Copy(string text, bool replace = false)
    {
        if (!replace && revision is { } expected && (expected == 0 || sequence() != expected))
            return "Буфер изменился или недоступен. Для замены нажмите «Скопировать».";
        if (!write(text)) return "Буфер занят. Попробуйте скопировать ещё раз.";
        revision = sequence();
        return null;
    }
}
