using Untypo.Rules;
using Untypo.Writing;
using static Untypo.Desktop.Ui;

namespace Untypo.Desktop;

internal sealed class Capsule : Form
{
    private readonly TextBox source = Area("Source", Loc.T("OriginalTextLabel"));
    private readonly TextBox result = Area("Result", Loc.T("ResultLabel"));
    private readonly Button actions;
    private ActionKind current;
    private readonly Label hint = Note("");
    private readonly Button apply, copy, run, closeBtn, originalBtn;
    private readonly Label topNote, wheelNote;
    private readonly ContextMenuStrip menu;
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
        Text = Loc.T("CapsuleTitle");
        MinimumSize = new Size(540, 445);
        ClientSize = new Size(640, 470);
        StartPosition = FormStartPosition.CenterScreen;
        source.Text = (fromClipboard?.Read() ?? initial).ReplaceLineEndings();
        hint.Name = "Hint";
        source.PlaceholderText = Loc.T("CapsuleSourcePlaceholder");
        result.PlaceholderText = Loc.T("CapsuleResultPlaceholder");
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
        menu = TrayMenu();
        actions.ContextMenuStrip = menu;
        foreach (var kind in Enum.GetValues<ActionKind>())
        {
            var captured = kind;
            menu.Items.Add(Title(kind), null, (_, _) => { wheel = new(); Preview(captured, 1); });
        }
        Disposed += (_, _) => menu.Dispose();
        run = Btn(RunTitle(start), async () => await ProcessText());
        closeBtn = Btn(Loc.T("CloseButton"), Close);
        CancelButton = closeBtn;
        apply = Btn(insert == null ? Loc.T("CopyCloseButton") : Loc.T("InsertButton"), Insert);
        apply.BackColor = Color.FromArgb(235, 235, 238);
        apply.ForeColor = Color.FromArgb(18, 18, 20);
        apply.FlatAppearance.MouseOverBackColor = Color.White;
        apply.FlatAppearance.MouseDownBackColor = Color.Silver;
        copy = Btn(Loc.T("CopyButton"), () => CopyResult(true));
        topNote = Note("");
        wheelNote = Note(Loc.T("CapsuleWheelHint"));
        originalBtn = Btn(Loc.T("OriginalButton"), Original);
        Controls.Add(Stack((topNote, 0), (source, 44), (Row(actions, run, originalBtn), 0),
            (wheelNote, 0), (result, 56), (hint, 0), (Row(apply, copy, closeBtn), 0)));
        source.TextChanged += (_, _) =>
        {
            CancelRequest();
            wheel = new();
            result.Clear();
            hint.Text = Loc.T("CapsuleReadyHint");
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
                ? Loc.T("CapsuleNoSelectionHint")
                : Loc.T("CapsuleReadyHint"));
        }
        Shown += (_, _) => source.Focus();
        LocalizeChrome();
        Loc.LanguageChanged += OnLanguageChanged;
        Disposed += (_, _) => Loc.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged()
    {
        LocalizeChrome();
        hint.Text = Loc.T("CapsuleReadyHint");
    }

    private void LocalizeChrome()
    {
        Text = Loc.T("CapsuleTitle");
        source.AccessibleName = Loc.T("OriginalTextLabel");
        result.AccessibleName = Loc.T("ResultLabel");
        source.PlaceholderText = Loc.T("CapsuleSourcePlaceholder");
        result.PlaceholderText = Loc.T("CapsuleResultPlaceholder");
        topNote.Text = insert == null ? Loc.T("CapsuleCopyHint") : Loc.T("OriginalTextLabel");
        wheelNote.Text = Loc.T("CapsuleWheelHint");
        originalBtn.Text = Loc.T("OriginalButton");
        apply.Text = insert == null ? Loc.T("CopyCloseButton") : Loc.T("InsertButton");
        copy.Text = Loc.T("CopyButton");
        closeBtn.Text = Loc.T("CloseButton");
        actions.Text = Title(current);
        run.Text = RunTitle(current);
        for (int i = 0; i < menu.Items.Count && i < Enum.GetValues<ActionKind>().Length; i++)
            menu.Items[i].Text = Title((ActionKind)i);
        PerformLayout();
    }

    private string RunTitle(ActionKind kind) => kind == ActionKind.Chat ? Loc.T("RunLocal") :
        writer.HasModel ? Loc.T("RunOllama") : Loc.T("RunProcess");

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
        hint.Text = Loc.T("CapsuleCancelled");
        UpdateInsert();
    }

    private void Original()
    {
        CancelRequest();
        wheel = new();
        ShowResult(source.Text, Loc.T("CapsuleOriginal"));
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
        if (strength == 0) { ShowResult(text, Loc.T("CapsuleOriginal")); return; }
        if (kind == ActionKind.Chat)
        {
            string message = engine.CorrectMessage(text);
            ShowResult(message, message == text ? Loc.T("CapsuleNoTypos") : Loc.T("CapsuleCheckPreview"));
            return;
        }
        if (kind == ActionKind.Check)
        {
            string report = TextChecks.Inspect(text, DateTime.Today);
            ShowResult(report.Length == 0 ? Loc.T("CapsuleCheckEmpty") : report, Loc.T("CapsuleCheckNotice"));
            return;
        }
        string quick = kind == ActionKind.Proofread ? engine.Polish(text) : Writer.Quick(kind, text, strength);
        ShowResult(quick, quick == text
            ? writer.HasModel ? Loc.T("CapsuleNoQuickModel") : Loc.T("CapsuleNoQuickOffline")
            : Loc.T("CapsuleStrengthNotice", Title(kind), strength));
    }

    internal async Task ProcessText()
    {
        var kind = current;
        if (string.IsNullOrWhiteSpace(source.Text)) { hint.Text = Loc.T("CapsuleEnterText"); return; }
        if (kind == ActionKind.Chat || !writer.HasModel) { Preview(kind, level); return; }
        CancelRequest();
        using var request = new CancellationTokenSource();
        pending = request;
        hint.Text = Loc.T("CapsuleWaitingModel");
        UpdateInsert();
        try
        {
            var response = await writer.RewriteAsync(kind, source.Text, level, request.Token);
            if (pending != request || IsDisposed) return;
            pending = null;
            if (!response.UsedModel && edited)
            {
                hint.Text = Loc.T("CapsuleEditKept");
                UpdateInsert();
            }
            else if (!response.UsedModel && kind is ActionKind.Check or ActionKind.Proofread)
            {
                Preview(kind, level);
                hint.Text = Loc.T("CapsuleModelFallback");
            }
            else ShowResult(response.Text, response.Notice ?? Loc.T("CapsuleOllamaNotice"));
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
    }

    internal bool CopyResult(bool replace)
    {
        if (!copy.Enabled) return false;
        string? error = clipboard.Copy(result.Text, replace);
        hint.Text = error ?? Loc.T("CapsuleCopied");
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
        else hint.Text = Loc.T("CapsuleFieldChanged");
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
