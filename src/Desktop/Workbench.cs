using Untypo.Rules;
using Untypo.Writing;
using static Untypo.Desktop.Ui;

namespace Untypo.Desktop;

internal sealed partial class Workbench : Form
{
    private Preferences options;
    private readonly CorrectionEngine engine = new();
    private readonly LiveSession live;
    private readonly ChatMonitor chat;
    private readonly TextBox draft = Area("Draft", "Черновик");
    private readonly Label status = Note("");
    private readonly Button pause;
    private readonly Button pockets;
    private readonly Scratchbook clips = new(30);
    private readonly Scratchbook history = new(40);
    private readonly System.Windows.Forms.Timer tick = new() { Interval = 95 };
    private readonly System.Windows.Forms.Timer remember = new() { Interval = 700 };
    private readonly NotifyIcon tray = new() { Icon = Brand, Text = "untypo" };
    private LocalWheel? filter;
    private DesktopInput? bridge;
    private bool paused, busy;

    public Workbench(Preferences prefs, bool invalidFile = false)
    {
        options = prefs;
        Graphite(this);
        live = new(engine);
        chat = new(engine, new WindowsChatInput());
        live.ApplyPreferences(options);
        Text = "untypo  /  Черновик";
        KeyPreview = true;
        MinimumSize = new Size(590, 420);
        ClientSize = new Size(790, 530);
        StartPosition = FormStartPosition.CenterScreen;
        pause = Btn("Пауза", TogglePause);
        pockets = Btn("Карманы", () => OpenMemory(false));
        pockets.AllowDrop = true;
        pockets.DragEnter += MemoryWindow.DragText;
        pockets.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.UnicodeText) is string value) AddPocket(value);
        };
        draft.PlaceholderText = "Попробуйте «превет », «севодня » или «ghbdtn ». Для синонимов выделите слово «крутой».";
        draft.TextChanged += (_, _) =>
        {
            remember.Stop();
            if (options.KeepDrafts && !paused) remember.Start();
        };
        remember.Tick += (_, _) => { remember.Stop(); history.Remember(draft.Text); };
        tick.Tick += (_, _) => Poll();
        var fromClipboard = Btn("Из буфера", ClipboardCapsule);
        fromClipboard.Name = "FromClipboard";
        var actions = Row(Btn("Капсула", () => EditDraft(ActionKind.Thought)), fromClipboard,
            Btn("Исправить", () => Transform(engine.Correct)),
            Btn("Пробелы и регистр", () => EditDraft(ActionKind.Proofread)),
            Btn("Раскладка", () => Transform(CorrectionEngine.SwitchLayout)),
            Btn("Регистр", () => Transform(TextChecks.ToggleCase)),
            Btn("Проверить смысл", () => EditDraft(ActionKind.Check)),
            Btn("Отмена", Undo));
        var extra = Row(Btn("В карман", () => AddPocket(draft.SelectedText)), pockets,
            Btn("Версии", () => OpenMemory(true)),
            Btn("В словарь", IgnoreWord), pause, Btn("Настройки", Configure));
        Controls.Add(Stack((actions, 0), (draft, 100),
            (Note("Выделите текст. Alt + колесо меняет длину, Shift добавляет смену тона, Ctrl — синонимы. Esc отменяет."), 0),
            (extra, 0), (status, 0)));
        status.Text = invalidFile ? "Не удалось прочитать настройки. Внешний доступ отключён." : Mode();
        draft.MouseDown += StartReply;
        draft.MouseMove += MoveReply;
        draft.MouseUp += EndReply;
        KeyUp += (_, e) => { if (e.KeyCode == Keys.Menu && wheelSource != null) FinishWheel(true); };
        Deactivate += (_, _) => { FinishWheel(false); replyAnchor = null; };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenPanel(); };
        tray.ContextMenuStrip = TrayMenu();
        tray.ContextMenuStrip.Items.Add("Команды", null, (_, _) => OpenPanel());
        tray.ContextMenuStrip.Items.Add("Настройки", null, (_, _) => Configure());
        tray.ContextMenuStrip.Items.Add("Пауза / продолжить", null, (_, _) => { if (!busy) TogglePause(); });
        tray.ContextMenuStrip.Items.Add("Выйти из untypo", null, (_, _) => Application.ExitThread());
        VisibleChanged += (_, _) => RefreshTimer();
        FormClosing += (_, e) =>
        {
            if (e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            Hide();
        };
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized && tray.Visible) Hide();
        };
    }

    private string Mode() => paused ? "Автозамена на паузе." :
        (options.Automatic ? "Автозамена включена." : "Только ручная правка.") +
        (options.External ? " Доступ к разрешённым программам включён." :
            options.ChatTyping ? " В выбранных чатах и черновике untypo." : " Только в черновике untypo.") +
        (options.Hotkeys ? " Ctrl + Alt + Пробел открывает капсулу." : "");

    internal static bool ShouldPoll(Preferences prefs, bool visible, bool paused) =>
        !paused && prefs.Automatic && (visible || prefs.External || prefs.ChatTyping);

    internal bool Polling => tick.Enabled;
    internal bool TrayVisible => tray.Visible;
    private void RefreshTimer() => tick.Enabled = bridge != null && !busy && ShouldPoll(options, Visible, paused);

    internal void StartTray(bool publish = true)
    {
        if (bridge != null) return;
        bridge = new DesktopInput(draft.Handle);
        var warning = bridge.Configure(Handle, options.Hotkeys);
        if (warning != "") status.Text = warning;
        tray.Visible = publish;
        Application.AddMessageFilter(filter = new LocalWheel(this, StartWheel));
        live.IgnoreNext(NativeField.Read(draft.Handle));
        RefreshTimer();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            chat.Reset();
            if (IsHandleCreated) bridge?.Configure(Handle, false);
            if (filter != null) Application.RemoveMessageFilter(filter);
            tick.Dispose();
            remember.Dispose();
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
        }
        base.Dispose(disposing);
    }

    private void RestoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        draft.Focus();
    }

    private void Poll()
    {
        if (busy || paused || !options.Automatic || wheelSource != null || replyAnchor != null)
        { chat.Reset(); return; }
        if (!options.External && !options.ChatTyping && !draft.Focused) { live.Reset(); chat.Reset(); return; }
        var origin = NativeField.Focus();
        if (DesktopInput.ChatTargetFor(options, origin) is { } target)
        {
            live.Reset();
            _ = chat.Poll(target, options.FollowLayout);
            return;
        }
        chat.Reset();
        var current = bridge?.Current(options, origin);
        if (current == null) { live.Reset(); return; }
        if (!live.Observe(current, true)) return;
        KeyboardLayout.Request(origin, live.Language);
        status.Text = "Исправлено. Отменить можно сразу по Ctrl + Alt + Z.";
    }

    private void TogglePause()
    {
        paused = !paused;
        chat.Reset();
        RefreshTimer();
        remember.Stop();
        live.Reset();
        pause.Text = paused ? "Продолжить" : "Пауза";
        tray.Text = paused ? "untypo — пауза" : "untypo";
        var warning = bridge?.Configure(Handle, options.Hotkeys, paused);
        status.Text = string.IsNullOrEmpty(warning) ? Mode() : warning;
    }

    private void Configure() => OpenPanel(true);

    private void BeginBusy()
    {
        busy = true;
        chat.Reset();
    }

    private void OpenPanel(bool settings = false)
    {
        if (busy) return;
        BeginBusy();
        RefreshTimer();
        TrayAction action;
        try
        {
            var panel = new TrayPanel(options, paused, System.Windows.SystemParameters.ClientAreaAnimation);
            action = panel.Open(settings);
            if (panel.Saved is { } changed)
            {
                options = changed;
                live.ApplyPreferences(options);
                if (!options.KeepDrafts) { remember.Stop(); history.Clear(); }
                var warning = bridge?.Configure(Handle, options.Hotkeys, paused);
                status.Text = string.IsNullOrEmpty(warning) ? Mode() : warning;
            }
        }
        finally { busy = false; live.Reset(); RefreshTimer(); }
        switch (action)
        {
            case TrayAction.Draft: RestoreWindow(); break;
            case TrayAction.Clipboard: ClipboardCapsule(); break;
            case TrayAction.Pockets: RestoreWindow(); OpenMemory(false); break;
            case TrayAction.Pause: TogglePause(); break;
        }
    }

    private void Undo()
    {
        if (NativeField.Read(draft.Handle) is { } field && TryUndo(field)) return;
        if (draft.CanUndo)
        {
            draft.Undo();
            live.IgnoreNext(NativeField.Read(draft.Handle));
            status.Text = "Правка отменена.";
        }
        else status.Text = "Нет доступной отмены.";
        draft.Focus();
    }

    private bool TryUndo(Field field)
    {
        if (!live.Undo(field, field.Handle != draft.Handle)) return false;
        status.Text = live.Learned == null ? "Автозамена отменена." : "Повторную правку отключил до выхода. Для постоянного исключения добавьте слово в словарь.";
        if (field.Handle == draft.Handle) draft.Focus();
        return true;
    }

    private void IgnoreWord()
    {
        string word = draft.SelectedText.Trim();
        if (word.Length is 0 or > 64 || word.Any(char.IsWhiteSpace)) { status.Text = "Выделите одно слово."; return; }
        options.Ignored = (options.Ignored + " " + word).Trim();
        engine.Ignored.Add(word);
        status.Text = options.Save() ? "Слово добавлено в исключения." : "Не удалось сохранить слово на диск.";
        draft.Focus();
    }

    private static Field WholeIfEmpty(Field field) => field.Start != field.End ? field :
        field with { Start = 0, End = field.Text.Length };

    private void Transform(Func<string, string> transform)
    {
        if (NativeField.Read(draft.Handle) is not { } field) return;
        var range = WholeIfEmpty(field);
        var result = transform(range.Selection);
        status.Text = result == range.Selection ? "Нет замен." : Insert(field, range, result) ? "Готово." : "Не удалось изменить текст.";
        draft.Focus();
    }

    private bool Insert(Field target, Field range, string result)
    {
        string text = target.Normalize(result);
        bool applied = NativeField.Replace(target, range.Start, range.End - range.Start, text, range.Start + text.Length);
        if (applied)
        {
            if (options.KeepDrafts && !paused && target.Handle == draft.Handle) history.Remember(target.Text);
            live.IgnoreNext(NativeField.Read(target.Handle));
        }
        return applied;
    }

    private void EditDraft(ActionKind kind)
    {
        var target = NativeField.Read(draft.Handle);
        OpenCapsule(target, kind, target is not null ? WholeIfEmpty(target) : null);
    }

    private void OpenCapsule(Field? target, ActionKind start, Field? range = null, string? source = null,
        string? app = null, ClipboardSession? fromClipboard = null)
    {
        BeginBusy();
        range ??= target;
        var writer = new Writer(options.Model) { Style = options.StyleFor(app ?? bridge?.Origin(target) ?? "untypo") };
        try
        {
            using var dialog = new Capsule(writer, engine, source ?? range?.Selection ?? "",
                target == null ? null : value => Insert(target, range!, value), start, fromClipboard);
            if (target?.Handle == draft.Handle) { dialog.ShowDialog(this); draft.Focus(); }
            else dialog.ShowDialog();
        }
        finally { live.Reset(); busy = false; }
    }

    private void AddPocket(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 65536)
        { status.Text = "Выделите от 1 до 65 536 символов."; return; }
        clips.Remember(text);
        pockets.Text = $"Карманы ({clips.Items.Count})";
        status.Text = "Фрагмент в кармане до выхода из untypo.";
    }

    private void OpenMemory(bool versions)
    {
        if (versions && !options.KeepDrafts) { status.Text = "Хранение версий выключено. Включите его в настройках ввода."; return; }
        var target = NativeField.Read(draft.Handle);
        using var dialog = new MemoryWindow(versions ? history : clips, versions);
        BeginBusy();
        try { dialog.ShowDialog(this); }
        finally { busy = false; live.Reset(); }
        pockets.Text = $"Карманы ({clips.Items.Count})";
        if (target == null || dialog.Pick == null) return;
        if (dialog.Combine) OpenCapsule(target, ActionKind.Combine, source: dialog.Pick);
        else
        {
            Field range = versions ? target with { Start = 0, End = target.Text.Length } : target;
            status.Text = Insert(target, range, dialog.Pick) ? "Готово." : "Текст изменился. Попробуйте ещё раз.";
            draft.Focus();
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg != 0x312 || bridge == null || busy) { base.WndProc(ref message); return; }
        var key = (Keys)(int)message.WParam;
        if (key == Keys.P) { TogglePause(); return; }
        if (paused) return;
        if (key == Keys.B) { ClipboardCapsule(); return; }
        if (key == Keys.Z)
        {
            var origin = NativeField.Focus();
            if (DesktopInput.ChatTargetFor(options, origin) is { } target) chat.RequestUndo(target);
            else if (bridge.Current(options, origin) is { } field) TryUndo(field);
            return;
        }
        if (key is Keys.Space or Keys.J) _ = HandleSelection(key);
    }

    private void ClipboardCapsule() => OpenCapsule(null, ActionKind.Chat, fromClipboard: new ClipboardSession());

    internal static ActionKind SelectionAction(string? app, bool hasTarget, string? selection)
    {
        if (string.Equals(app, "Telegram", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(app, "Discord", StringComparison.OrdinalIgnoreCase) ||
            (!hasTarget && string.IsNullOrEmpty(selection))) return ActionKind.Chat;
        return string.IsNullOrEmpty(selection) ? ActionKind.Thought : ActionKind.Proofread;
    }

    private async Task HandleSelection(Keys key)
    {
        if (bridge == null) return;
        var origin = NativeField.Focus();
        var target = bridge.Current(options, origin);
        var app = bridge.AllowedApp(options, origin.Pid);
        var selection = target?.Selection;
        if (target == null && app != null && !NativeField.Standard(origin.Control, out _))
        {
            BeginBusy();
            try { selection = await SelectionReader.FromFocus(origin); }
            finally { busy = false; }
            if (IsDisposed || paused || origin != NativeField.Focus() || !options.Allows(app)) return;
        }
        if (key == Keys.J) AddPocket(selection ?? "");
        else OpenCapsule(target, SelectionAction(app, target != null, selection),
            source: selection, app: app);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        if (keys == Keys.Escape && (wheelSource != null || replyAnchor != null))
        {
            FinishWheel(false); replyAnchor = null; draft.Capture = false; status.Text = Mode(); return true;
        }
        if (wheelSource != null && keys == Keys.Enter) { FinishWheel(true); return true; }
        if (keys == Keys.Escape) { Hide(); return true; }
        if (keys == (Keys.Control | Keys.Alt | Keys.Space)) { EditDraft(ActionKind.Thought); return true; }
        if (keys == (Keys.Control | Keys.Alt | Keys.B)) { ClipboardCapsule(); return true; }
        if (keys == (Keys.Control | Keys.Alt | Keys.Z))
        {
            if (NativeField.Read(draft.Handle) is not { } field || !TryUndo(field))
                status.Text = "Нет доступной отмены.";
            return true;
        }
        if (keys == (Keys.Control | Keys.Alt | Keys.J)) { AddPocket(draft.SelectedText); return true; }
        if (keys == (Keys.Control | Keys.Alt | Keys.P)) { TogglePause(); return true; }
        return base.ProcessCmdKey(ref msg, keys);
    }
}
