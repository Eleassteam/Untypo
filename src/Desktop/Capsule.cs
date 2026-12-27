using Untypo.Rules;
using Untypo.Writing;
using static Untypo.Desktop.Ui;

namespace Untypo.Desktop;

internal sealed class Capsule : Form
{
    private readonly TextBox source = Area("Source", "Исходный текст");
    private readonly TextBox result = Area("Result", "Результат");
    private readonly Button actions;
    private ActionKind current;
    private readonly Label hint = Note("");
    private readonly Button apply, copy, run;
    private readonly ClipboardSession clipboard;
    private readonly CorrectionEngine engine;
    private readonly Writer writer;
    private readonly Func<string, bool>? insert;
    private CancellationTokenSource? pending;
    private Wheel wheel = new();
    private int level = 1;
    private bool updating, edited;

    public Capsule(Writer writer, CorrectionEngine engine, string initial, Func<string, bool>? insert,
        ActionKind start = ActionKind.Thought, ClipboardSession? fromClipboard = null)
    {
        this.engine = engine;
        this.insert = insert;
        this.writer = writer;
        Graphite(this);
        clipboard = fromClipboard ?? new ClipboardSession();
        Text = "untypo  /  Капсула";
        MinimumSize = new Size(540, 445);
        ClientSize = new Size(640, 470);
        StartPosition = FormStartPosition.CenterScreen;
        source.Text = (fromClipboard?.Read() ?? initial).ReplaceLineEndings();
        hint.Name = "Hint";
        source.PlaceholderText = "Набросайте мысль или вставьте фрагмент. Для диктовки Windows нажмите Win + H.";
        result.PlaceholderText = "Здесь появится вариант. Его можно отредактировать.";
        current = start;
        actions = Btn(Title(start), ShowActions);
        actions.Name = "ActionMenu";
        actions.AccessibleRole = AccessibleRole.ButtonDropDown;
        actions.TextAlign = ContentAlignment.MiddleLeft;
        actions.MinimumSize = new Size(220, 0);
        actions.Padding = new Padding(6, 2, 25, 2);
        actions.Paint += (_, e) =>
        {
            int x = actions.Width - 18, y = actions.Height / 2;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var pen = new Pen(actions.ForeColor, 1.5f);
            e.Graphics.DrawLines(pen, new Point[] { new(x - 4, y - 2), new(x, y + 2), new(x + 4, y - 2) });
        };
        var menu = TrayMenu();
        actions.ContextMenuStrip = menu;
        foreach (var kind in Enum.GetValues<ActionKind>())
            menu.Items.Add(Title(kind), null, (_, _) => { wheel = new(); Preview(kind, 1); });
        Disposed += (_, _) => menu.Dispose();
        run = Btn(RunTitle(start), async () => await ProcessText());
        var close = Btn("Закрыть", Close);
        CancelButton = close;
        apply = Btn(insert == null ? "Скопировать и закрыть" : "Вставить", Insert);
        apply.BackColor = Color.FromArgb(235, 235, 238);
        apply.ForeColor = Color.FromArgb(18, 18, 20);
        apply.FlatAppearance.MouseOverBackColor = Color.White;
        apply.FlatAppearance.MouseDownBackColor = Color.Silver;
        copy = Btn("Скопировать", () => CopyResult(true));
        Controls.Add(Stack((Note(insert == null ? "Ctrl + Shift + Enter скопирует результат и закроет капсулу." : "Исходный текст"), 0), (source, 44), (Row(actions, run, Btn("Исходник", Original)), 0),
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
        else
        {
            UpdateInsert();
            hint.Text = clipboard.Notice ?? (insert == null
                ? "Не вижу выделения. Вставьте текст с Ctrl + V и нажмите Ctrl + Enter."
                : "Ctrl + Enter обработает текст.");
        }
        Shown += (_, _) => source.Focus();
    }

    private string RunTitle(ActionKind kind) => kind == ActionKind.Chat ? "Исправить локально" :
        writer.HasModel ? "Обработать в Ollama" : "Обработать";

    private void ShowActions() => actions.ContextMenuStrip!.Show(actions, new Point(0, actions.Height));

    private void UpdateInsert()
    {
        copy.Enabled = pending == null && result.TextLength > 0;
        apply.Enabled = copy.Enabled && (insert == null || current != ActionKind.Check);
    }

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
        current = kind;
        actions.Text = Title(kind);
        run.Text = RunTitle(kind);
        string text = source.Text;
        if (strength == 0) { ShowResult(text, "Исходный вариант."); return; }
        if (kind == ActionKind.Chat)
        {
            string message = engine.CorrectMessage(text);
            ShowResult(message, message == text ? "Опечаток не нашёл." : "Проверьте исправления перед вставкой.");
            return;
        }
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
        var kind = current;
        if (string.IsNullOrWhiteSpace(source.Text)) { hint.Text = "Введите текст."; return; }
        if (kind == ActionKind.Chat || !writer.HasModel) { Preview(kind, level); return; }
        CancelRequest();
        using var request = new CancellationTokenSource();
        pending = request;
        hint.Text = "Жду ответ локальной модели. Esc отменит запрос.";
        UpdateInsert();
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

    internal bool CopyResult(bool replace)
    {
        if (!copy.Enabled) return false;
        string? error = clipboard.Copy(result.Text, replace);
        hint.Text = error ?? "Скопировано. Вставьте текст с Ctrl + V.";
        return error == null;
    }

    private void Insert()
    {
        if (!apply.Enabled) return;
        if (insert == null)
        {
            if (CopyResult(false)) Close();
            return;
        }
        if (insert(result.Text)) Close();
        else hint.Text = "Поле изменилось или недоступно. Скопируйте результат вручную.";
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        if (keys is Keys.F4 or (Keys.Alt | Keys.Down)) { ShowActions(); return true; }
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
