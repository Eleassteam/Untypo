using Untypo.Rules;
using Untypo.Writing;
using static Untypo.Desktop.Ui;

namespace Untypo.Desktop;

internal sealed class Capsule : Form
{
    private readonly TextBox source = Area("Source", "Исходный текст");
    private readonly TextBox result = Area("Result", "Результат");
    private readonly ComboBox actions = new() { Width = 230, AccessibleName = "Действие", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label hint = Note("");
    private readonly Button apply;
    private readonly CorrectionEngine engine;
    private readonly Writer writer;
    private readonly Func<string, bool>? insert;
    private CancellationTokenSource? pending;
    private Wheel wheel = new();
    private int level = 1;
    private bool updating, edited;

    public Capsule(Writer writer, CorrectionEngine engine, string initial, Func<string, bool>? insert,
        ActionKind start = ActionKind.Thought)
    {
        this.engine = engine;
        this.insert = insert;
        this.writer = writer;
        Text = "untypo  /  Капсула";
        MinimumSize = new Size(540, 445);
        ClientSize = new Size(640, 470);
        StartPosition = FormStartPosition.CenterScreen;
        source.Text = initial.ReplaceLineEndings();
        source.PlaceholderText = "Набросайте мысль или вставьте фрагмент. Для диктовки Windows нажмите Win + H.";
        result.PlaceholderText = "Здесь появится вариант. Его можно отредактировать.";
        actions.Items.AddRange(Enum.GetValues<ActionKind>().Select(Title).Cast<object>().ToArray());
        actions.SelectedIndex = (int)start;
        actions.SelectedIndexChanged += (_, _) =>
        {
            if (updating) return;
            wheel = new();
            Preview((ActionKind)actions.SelectedIndex, 1);
        };
        var run = Btn(writer.HasModel ? "Обработать в Ollama" : "Обработать", async () => await ProcessText());
        var close = Btn("Закрыть", Close);
        CancelButton = close;
        apply = Btn("Вставить", Insert);
        apply.Visible = insert != null;
        var copy = Btn("Скопировать", () => hint.Text = Copy(result.Text)
            ? "Скопировано." : "Результат пуст или буфер обмена занят.");
        Controls.Add(Stack((Note(insert == null ? "Режим копирования. Ctrl + Shift + Enter скопирует результат и закроет капсулу." : "Исходный текст"), 0), (source, 44), (Row(actions, run, Btn("Исходник", Original)), 0),
            (Note("Alt + колесо меняет длину. С Shift меняется тон, с Ctrl — синоним."), 0),
            (result, 56), (hint, 0), (Row(apply, copy, close), 0)));
        source.TextChanged += (_, _) =>
        {
            CancelRequest();
            wheel = new();
            result.Clear();
            hint.Text = "Ctrl + Enter обработает текст.";
        };
        result.TextChanged += (_, _) =>
        {
            if (!updating)
            {
                edited = result.TextLength > 0;
                CancelRequest();
            }
            UpdateInsert();
        };
        FormClosing += (_, _) => CancelRequest();
        if (source.TextLength != 0) Preview(start, 1);
        else { apply.Enabled = false; hint.Text = insert == null ? "Нет доступного поля. Результат можно скопировать." : "Ctrl + Enter обработает текст."; }
        Shown += (_, _) => source.Focus();
    }

    private void UpdateInsert() => apply.Enabled = pending == null &&
        actions.SelectedIndex != (int)ActionKind.Check && result.TextLength > 0;

    private void CancelRequest()
    {
        if (pending is not { } request) return;
        pending = null;
        request.Cancel();
        hint.Text = "Запрос отменён.";
        UpdateInsert();
    }

    private void Original()
    {
        CancelRequest();
        wheel = new();
        ShowResult(source.Text, "Исходный вариант.");
    }

    private void ShowResult(string value, string notice)
    {
        edited = false;
        updating = true;
        result.Text = value.ReplaceLineEndings();
        updating = false;
        hint.Text = notice;
        UpdateInsert();
    }

    internal void Preview(ActionKind kind, int strength)
    {
        CancelRequest();
        level = Math.Max(1, strength);
        updating = true;
        actions.SelectedIndex = (int)kind;
        updating = false;
        string text = source.Text;
        if (strength == 0) { ShowResult(text, "Исходный вариант."); return; }
        if (kind == ActionKind.Check)
        {
            string report = TextChecks.Inspect(text, DateTime.Today);
            ShowResult(report.Length == 0 ? "Повторов и явных расхождений в датах не нашёл." : report,
                "Локальная проверка текста. Отправку и вложения untypo не контролирует.");
            return;
        }
        string quick = kind == ActionKind.Proofread ? engine.Polish(text) : Writer.Quick(kind, text, strength);
        ShowResult(quick, quick == text
            ? writer.HasModel ? "Быстрой замены нет. Попробуйте обработку в Ollama." : "Нет локального варианта. Для свободной редактуры выберите модель в настройках."
            : $"{Title(kind)} · {strength} из 3. Проверьте вариант перед вставкой.");
    }

    internal async Task ProcessText()
    {
        var kind = (ActionKind)actions.SelectedIndex;
        if (string.IsNullOrWhiteSpace(source.Text)) { hint.Text = "Введите текст."; return; }
        if (!writer.HasModel) { Preview(kind, level); return; }
        CancelRequest();
        using var request = new CancellationTokenSource();
        pending = request;
        hint.Text = "Жду ответ локальной модели. Esc отменит запрос.";
        apply.Enabled = false;
        try
        {
            var response = await writer.RewriteAsync(kind, source.Text, level, request.Token);
            if (pending != request || IsDisposed) return;
            pending = null;
            if (!response.UsedModel && edited)
            {
                hint.Text = "Не удалось получить новый вариант. Ваша правка осталась в поле.";
                UpdateInsert();
            }
            else if (!response.UsedModel && kind is ActionKind.Check or ActionKind.Proofread)
            {
                Preview(kind, level);
                hint.Text = "Модель недоступна. Показан результат по правилам.";
            }
            else ShowResult(response.Text, response.Notice ?? "Вариант Ollama. Проверьте имена, числа и смысл.");
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
    }

    private void Insert()
    {
        if (pending != null || result.TextLength == 0) return;
        if (insert == null)
        {
            if (Copy(result.Text)) Close();
            else hint.Text = "Буфер обмена занят. Попробуйте скопировать ещё раз.";
            return;
        }
        if (!apply.Enabled) return;
        if (insert(result.Text)) Close();
        else hint.Text = "Поле изменилось или недоступно. Скопируйте результат вручную.";
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        if (keys == (Keys.Control | Keys.Enter)) { _ = ProcessText(); return true; }
        if (keys == (Keys.Control | Keys.Shift | Keys.Enter)) { Insert(); return true; }
        if (keys == Keys.Escape && pending != null)
        {
            CancelRequest();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keys);
    }

    protected override void OnShown(EventArgs e)
    {
        Application.AddMessageFilter(filter = new LocalWheel(this, (delta, shift, ctrl) =>
        {
            var step = wheel.Turn(delta, shift, ctrl);
            Preview(step.Kind, step.Level);
        }));
        base.OnShown(e);
    }

    private LocalWheel? filter;
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (filter != null) Application.RemoveMessageFilter(filter);
        base.OnFormClosed(e);
    }
}

// A thread-local WinForms filter. Mouse events in other applications never enter this queue.
internal sealed class LocalWheel(Form owner, Action<int, bool, bool> turn) : IMessageFilter
{
    public bool PreFilterMessage(ref Message message)
    {
        if (message.Msg != 0x20A || Form.ActiveForm != owner || !Control.ModifierKeys.HasFlag(Keys.Alt)) return false;
        turn((short)(message.WParam.ToInt64() >> 16), Control.ModifierKeys.HasFlag(Keys.Shift),
            Control.ModifierKeys.HasFlag(Keys.Control));
        return true;
    }
}
