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
    private readonly ExternalHint external = new();
    private (nint Window,nint Control,uint Pid) lastFocus;
    private readonly TextBox draft = Area("Draft", Loc.T("DraftAutomation"));
    private readonly Label status = Note("");
    private readonly DraftButton pause, pockets, fromClipboardBtn, capsuleBtn, fixBtn, undoBtn;
    private readonly DraftButton versionsBtn, settingsBtn, editBtn, minimizeBtn, maximizeBtn, closeBtn, grammarBtn;
    private readonly ContextMenuStrip editMenu = Ui.TrayMenu();
    private readonly ToolTip tips = new() { ShowAlways = true, InitialDelay = 350 };
    private readonly ToolStripMenuItem menuCommands = new(), menuSettings = new(), menuPause = new(), menuExit = new();
    private readonly bool invalidFile;
    private readonly Scratchbook clips = new(30);
    private readonly Scratchbook history = new(40);
    private readonly System.Windows.Forms.Timer tick = new() { Interval = 95 };
    private readonly System.Windows.Forms.Timer remember = new() { Interval = 700 };
    private readonly NotifyIcon tray = new() { Icon = Brand, Text = "untypo" };
    private LocalWheel? filter;
    private DesktopInput? bridge;
    private bool paused, busy;

    private readonly Recovery disk;
    private bool dirty;
    private void SaveOwnDraft()
    {
        if (!dirty || !options.SaveDraft) return;
        dirty = !disk.SaveDraft(draft.Text);
        if (dirty) status.Text=Loc.T("StatusSaveFailed");
    }

    public Workbench(Preferences prefs, bool invalidFile = false, Recovery? storage = null)
    {
        options = prefs;
        this.invalidFile = invalidFile;
        disk = storage ?? Recovery.Default();
        Graphite(this);
        live = new(engine);
        chat = new(engine, new WindowsChatInput(), live.Decline);
        chat.Corrected += Record;
        chat.Accepted += LearnConfirmed;
        live.ApplyPreferences(options);
        Text = Loc.T("DraftTitle");
        KeyPreview = true;
        FormBorderStyle = FormBorderStyle.None;
        MinimumSize = new Size(590, 420);
        ClientSize = new Size(790, 530);
        StartPosition = FormStartPosition.CenterScreen;
        pause = Tool("Pause", TogglePause);
        pockets = Tool("Pockets", () => OpenMemory(false));
        pockets.AllowDrop = true;
        pockets.DragEnter += MemoryWindow.DragText;
        pockets.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.UnicodeText) is string value) AddPocket(value);
        };
        draft.PlaceholderText = Loc.T("DraftPlaceholder");
        bool recovered=disk.Load(options, clips, out var restored);
        draft.Text=restored;
        clips.Changed += () => {
            if (options.SavePockets && !disk.SavePockets(clips.Local)) status.Text=Loc.T("StatusSaveFailed");
        };
        draft.TextChanged += (_, _) =>
        {
            remember.Stop();
            if (options.SaveDraft) dirty=true;
            if (dirty || options.KeepDrafts && !paused) remember.Start();
        };
        remember.Tick += (_, _) => { remember.Stop(); SaveOwnDraft(); if (options.KeepDrafts && !paused) history.Remember(draft.Text); };
        tick.Tick += (_, _) => Poll();
        fromClipboardBtn = Tool("FromClipboard", ClipboardCapsule);
        capsuleBtn = Tool("Capsule", () => EditDraft(ActionKind.Thought));
        fixBtn = Tool("Fix", () => Transform(engine.Correct));
        undoBtn = Tool("Undo", Undo);
        versionsBtn = Tool("History", () => OpenMemory(true));
        grammarBtn = Tool("Grammar", () => _ = ReviewDraft());
        settingsBtn = Tool("Settings", Configure);
        editBtn = Tool("Edit", ShowEditMenu);
        minimizeBtn = Tool("Minimize", () => WindowState = FormWindowState.Minimized);
        maximizeBtn = Tool("Maximize", ToggleWindowSize);
        closeBtn = Tool("Close", Hide);
        SetupEditor();
        SetupHints();
        draft.MouseDown += StartReply;
        draft.MouseMove += MoveReply;
        draft.MouseUp += EndReply;
        KeyUp += (_, e) => { if (e.KeyCode == Keys.Menu && wheelSource != null) FinishWheel(true); };
        Deactivate += (_, _) => { StopHints(); FinishWheel(false); replyAnchor = null; };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenPanel(); };
        tray.ContextMenuStrip = TrayMenu();
        menuCommands.Text = Loc.T("TrayCommands"); menuCommands.Click += (_, _) => OpenPanel();
        menuSettings.Text = Loc.T("SettingsTitle"); menuSettings.Click += (_, _) => Configure();
        menuPause.Text = Loc.T("TrayPauseResume"); menuPause.Click += (_, _) => { if (!busy) TogglePause(); };
        menuExit.Text = Loc.T("TrayExit"); menuExit.Click += (_, _) => Application.ExitThread();
        tray.ContextMenuStrip.Items.Add(menuCommands);
        tray.ContextMenuStrip.Items.Add(menuSettings);
        tray.ContextMenuStrip.Items.Add(menuPause);
        tray.ContextMenuStrip.Items.Add(menuExit);
        Localize();
        if (!recovered) status.Text=Loc.T("RecoveryWarning");
        Loc.LanguageChanged += OnLanguageChanged;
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

    private string Mode() => paused ? Loc.T("ModePaused") :
        (options.Automatic ? Loc.T("ModeAuto") : Loc.T("ModeManual")) +
        (options.External || options.GeneralTyping ? Loc.T("ModeScopeExternal") :
            options.ChatTyping ? Loc.T("ModeScopeChats") : Loc.T("ModeScopeDraft")) +
        (options.Hotkeys ? Loc.T("ModeHotkeys") : "");

    private void OnLanguageChanged() => Localize();

    private void Localize()
    {
        StopHints();
        grammarBtn.Text = Loc.T("CheckGrammar");
        Text = Loc.T("DraftTitle");
        draft.AccessibleName = Loc.T("DraftAutomation");
        draft.PlaceholderText = Loc.T("DraftPlaceholder");
        fromClipboardBtn.Text = Loc.T("FromClipboardButton");
        capsuleBtn.Text = Loc.T("CapsuleButton");
        fixBtn.Text = Loc.T("FixButton");
        editBtn.Text = Loc.T("MoreTools");
        undoBtn.Text = Loc.T("UndoButton");
        versionsBtn.Text = Loc.T("VersionsButton");
        settingsBtn.Text = Loc.T("SettingsTitle");
        pause.Text = paused ? Loc.T("ResumeButton") : Loc.T("PauseButton");
        pockets.Text = clips.Items.Count == 0 ? Loc.T("CmdPockets") : Loc.T("PocketsCount", clips.Items.Count);
        LocalizeEditor();
        menuCommands.Text = Loc.T("TrayCommands");
        menuSettings.Text = Loc.T("SettingsTitle");
        menuPause.Text = Loc.T("TrayPauseResume");
        menuExit.Text = Loc.T("TrayExit");
        tray.Text = paused ? Loc.T("TrayPaused") : "untypo";
        status.Text = invalidFile ? Loc.T("InvalidSettingsFile") : Mode();
        PerformLayout();
    }

    internal static bool ShouldPoll(Preferences prefs, bool visible, bool paused) =>
        !paused && prefs.Automatic && (visible || prefs.External || prefs.ChatTyping || prefs.GeneralTyping);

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
            SaveOwnDraft();
            StopHints();
            chat.Reset();
            external.Dispose();
            if (IsHandleCreated) bridge?.Configure(Handle, false);
            if (filter != null) Application.RemoveMessageFilter(filter);
            tick.Dispose();
            remember.Dispose();
            tips.Dispose();
            editMenu.Dispose();
            Loc.LanguageChanged -= OnLanguageChanged;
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
        { tick.Interval=95; external.Clear(); chat.Reset(); return; }
        if (!options.External && !options.ChatTyping && !options.GeneralTyping && !draft.Focused) { tick.Interval=95; external.Clear(); live.Reset(); chat.Reset(); return; }
        var origin = NativeField.Focus();
        if (origin != lastFocus) { external.Clear(); lastFocus = origin; }
        if (DesktopInput.ChatTargetFor(options, origin) is { } target)
        {
            live.Reset();
            _ = PollEditor(target);
            return;
        }
        chat.Reset();
        var current = bridge?.Current(options, origin);
        if (current == null) { tick.Interval=95; external.Clear(); live.Reset(); return; }
        bool changed;
        try
        {
            if (current.Handle != draft.Handle)
                engine.Mode = (Preferences.IsCodex(bridge!.Origin(current)) ? options.CodexMode : options.EditorMode) ?? options.Mode;
            changed = live.Observe(current,true);
            tick.Interval=live.SuggestedInterval;
            TrackField(current,changed);
        }
        finally { engine.Mode = options.Mode; }
        if (current.Handle != draft.Handle && options.ShowHints && live.Suggestion is { } edit)
        {
            external.Offer(origin.Window,NativeField.Caret(current.Handle),edit,() =>
            {
                if (!paused && !busy && options.Automatic && options.ShowHints && NativeField.Focus() == origin &&
                    bridge?.Current(options,origin) == current && live.Suggestion == edit && live.Accept(current,true))
                    LearnConfirmed(edit);
            });
        }
        else if (current.Handle != draft.Handle && options.ShowHints && live.Feedback is { } note)
        {
            external.Offer(origin.Window,NativeField.Caret(current.Handle),note,() =>
            {
                if (busy || paused || NativeField.Focus() != origin || live.Feedback != note ||
                    bridge?.Current(options,origin) is not { } fresh) return;
                if (note.Before == note.After) SaveException(note.Before);
                else TryUndo(fresh);
            },true);
        }
        else external.Clear();
        if (current.Handle == draft.Handle) UpdateHints(current, changed);
        if (!changed) return;
        if (live.Feedback is { } item) Record(item);
        else undoEntry=null;
        KeyboardLayout.Request(origin, live.Language);
        status.Text = current.Handle == draft.Handle && live.Feedback is { } feedback
            ? feedback.Before + " → " + feedback.After + "    ·    " + Loc.T("UndoButton")
            : Loc.T("StatusFixed");
    }

    private void SaveException(string word)
    {
        if (!invalidFile && options.Remember(word,null,options.Save))
        {
            chat.Reset();
            live.ApplyPreferences(options);
            status.Text = Loc.T("HintSaved");
        }
        else status.Text = Loc.T("StatusSaveFailed");
    }

    private async Task PollEditor(ChatTarget target)
    {
        await chat.Poll(target,options.FollowLayout,options.ShowHints,options.For(target));
        if (IsDisposed || Disposing || busy || paused || !target.Focused) return;
        tick.Interval=chat.SuggestedInterval;
        TrackChat(target,chat.LastOutcome);
        if (options.ShowHints && chat.Feedback is { } note)
        {
            external.Offer(target.Window,chat.Anchor,note,() =>
            {
                if (busy || paused || chat.Feedback != note ||
                    DesktopInput.ChatTargetFor(options,NativeField.Focus()) != target) return;
                if (note.Before == note.After) SaveException(note.Before);
                else chat.RequestUndo(target);
            },true);
            return;
        }
        if (!options.ShowHints || chat.Suggestion is not { } suggestion) { external.Clear(); return; }
        external.Offer(target.Window,chat.Anchor,suggestion.Edit,() =>
        {
            if (!paused && !busy && options.ShowHints && chat.Suggestion == suggestion &&
                DesktopInput.ChatTargetFor(options,NativeField.Focus()) == target) _ = chat.Accept(target);
        });
    }

    private void TogglePause()
    {
        external.Clear();
        StopHints();
        paused = !paused;
        chat.Reset();
        RefreshTimer();
        SaveOwnDraft();
        remember.Stop();
        live.Reset();
        pause.Text = paused ? Loc.T("ResumeButton") : Loc.T("PauseButton");
        pause.Active = paused;
        pause.Invalidate();
        LayoutEditor();
        tray.Text = paused ? Loc.T("TrayPaused") : "untypo";
        var warning = bridge?.Configure(Handle, options.Hotkeys, paused);
        status.Text = string.IsNullOrEmpty(warning) ? Mode() : warning;
    }

    private void Configure() => OpenPanel(true);

    private void BeginBusy()
    {
        external.Clear();
        StopHints();
        busy = true;
        chat.Reset();
    }

    internal void Welcome() => OpenPanel(true,true);

    private void OpenPanel(bool settings = false, bool welcome = false)
    {
        if (busy) return;
        BeginBusy();
        RefreshTimer();
        TrayAction action;
        try
        {
            TypingStatus.Publish();
            var panel = new TrayPanel(options, paused, System.Windows.SystemParameters.ClientAreaAnimation);
            action = panel.Open(settings,welcome);
            if (panel.Saved is { } changed)
            {
                var previous = options;
                options = changed;
                if (!options.Recent) { recent.Clear(); undoEntry=null; }
                Loc.ApplyPreference(options.Language);
                Localize();
                live.ApplyPreferences(options);
                if (!options.KeepDrafts) history.Clear();
                var warning = bridge?.Configure(Handle, options.Hotkeys, paused);
                status.Text = string.IsNullOrEmpty(warning) ? Mode() : warning;
                var saved = disk.ApplySettings(previous,options,draft.Text,clips);
                if (!options.SaveDraft) dirty=false;
                else if (!saved.Draft) dirty=true;
                if ((!saved.Draft && !options.SaveDraft) || (!saved.Pockets && !options.SavePockets))
                {
                    status.Text=Loc.T("StatusClearFailed");
                    MessageBox.Show(status.Text,"untypo",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                }
                else if (!saved.Draft || !saved.Pockets) status.Text=Loc.T("StatusSaveFailed");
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
            status.Text = Loc.T("StatusUndone");
        }
        else status.Text = Loc.T("StatusNoUndo");
        draft.Focus();
    }

    private bool TryUndo(Field field)
    {
        if (!live.Undo(field, field.Handle != draft.Handle)) return false;
        undoEntry=null;
        status.Text = live.Learned == null ? Loc.T("StatusAutoUndone") : Loc.T("StatusAutoLearned");
        if (field.Handle == draft.Handle) draft.Focus();
        if (field.Handle == draft.Handle && live.Learned is { } learned && options.ShowHints &&
            learned.All(char.IsLetter) && NativeField.Read(draft.Handle) is { } restored)
            Offer(restored, new(0, learned, learned), HintPurpose.Exception, Loc.T("HintExcept"));
        return true;
    }

    private void IgnoreWord()
    {
        string word = draft.SelectedText.Trim();
        if (word.Length is 0 or > 64 || word.Any(char.IsWhiteSpace)) { status.Text = Loc.T("StatusSelectOneWord"); return; }
        options.Ignored = (options.Ignored + " " + word).Trim();
        engine.Ignored.Add(word);
        status.Text = options.Save() ? Loc.T("StatusWordIgnored") : Loc.T("StatusSaveFailed");
        draft.Focus();
    }

    private static Field WholeIfEmpty(Field field) => field.Start != field.End ? field :
        field with { Start = 0, End = field.Text.Length };

    private void Transform(Func<string, string> transform)
    {
        if (NativeField.Read(draft.Handle) is not { } field) return;
        var range = WholeIfEmpty(field);
        var result = transform(range.Selection);
        status.Text = result == range.Selection ? Loc.T("StatusNoReplacements") : Insert(field, range, result) ? Loc.T("StatusDone") : Loc.T("StatusCantChange");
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
            string? staged=null;
            var origin=NativeField.Focus();
            bool Submit(string value)
            {
                if (target==null) return false;
                if (target.Handle==draft.Handle) return Insert(target,range!,value);
                staged=value;
                return true;
            }
            using var dialog = new Capsule(writer, engine, source ?? range?.Selection ?? "",
                target == null ? null : Submit, start, fromClipboard);
            if (target?.Handle == draft.Handle) { dialog.ShowDialog(this); draft.Focus(); }
            else dialog.ShowDialog();
            if (staged!=null && target!=null)
            {
                string value=target.Normalize(staged);
                if (origin.Control!=target.Handle || NativeField.Focus()!=origin ||
                    bridge?.Current(options,origin)!=target || !NativeField.Replace(target,range!.Start,
                    range.End-range.Start,value,range.Start+value.Length,true))
                    MessageBox.Show(Loc.T("StatusTextChangedRetry"),"untypo");
            }
        }
        finally { live.Reset(); busy = false; }
    }

    private void AddPocket(string text, bool local=true)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 65536)
        { status.Text = Loc.T("StatusSelectRange"); return; }
        clips.Remember(text,local);
        pockets.Text = Loc.T("PocketsCount", clips.Items.Count);
        status.Text = Loc.T("StatusPocketAdded");
    }

    private void OpenMemory(bool versions)
    {
        if (versions && !options.KeepDrafts) { status.Text = Loc.T("StatusVersionsDisabled"); return; }
        var target = NativeField.Read(draft.Handle);
        using var dialog = new MemoryWindow(versions ? history : clips, versions);
        BeginBusy();
        try { dialog.ShowDialog(this); }
        finally { busy = false; live.Reset(); }
        pockets.Text = Loc.T("PocketsCount", clips.Items.Count);
        if (target == null || dialog.Pick == null) return;
        if (dialog.Combine) OpenCapsule(target, ActionKind.Combine, source: dialog.Pick);
        else
        {
            Field range = versions ? target with { Start = 0, End = target.Text.Length } : target;
            status.Text = Insert(target, range, dialog.Pick) ? Loc.T("StatusDone") : Loc.T("StatusTextChangedRetry");
            draft.Focus();
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg is 0x84 or 0xA3 && EditorHitTest(ref message)) return;
        if (message.Msg != 0x312 || bridge == null || busy) { base.WndProc(ref message); return; }
        var key = (Keys)(int)message.WParam;
        if (key == Keys.P) { TogglePause(); return; }
        if (paused) return;
        if (key == Keys.G) { _ = CheckSelection(); return; }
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
            try { selection = await SelectionReader.FromFocus(origin,DesktopInput.ChatTargetFor(options,origin)?.App); }
            finally { busy = false; }
            if (IsDisposed || paused || origin != NativeField.Focus() || !options.Allows(app)) return;
        }
        if (key == Keys.J) AddPocket(selection ?? "",origin.Control==draft.Handle);
        else OpenCapsule(target, SelectionAction(app, target != null, selection),
            source: selection, app: app);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        if (keys == (Keys.Control | Keys.Alt | Keys.G)) { _ = CheckSelection(); return true; }
        if (HandleHintKey(keys)) return true;
        if (keys == (Keys.Control | Keys.H)) { ShowRecent(); return true; }
        if (keys == (Keys.Control | Keys.E)) { ShowEditMenu(); return true; }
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
                status.Text = Loc.T("StatusNoUndo");
            return true;
        }
        if (keys == (Keys.Control | Keys.Alt | Keys.J)) { AddPocket(draft.SelectedText); return true; }
        if (keys == (Keys.Control | Keys.Alt | Keys.P)) { TogglePause(); return true; }
        return base.ProcessCmdKey(ref msg, keys);
    }
}
