using System.Drawing.Drawing2D;
using Untypo.Rules;
using Untypo.Writing;

namespace Untypo.Desktop;

// The editor stays a native EDIT. Its selection, undo buffer and wheel gestures
// survive resizes, language changes and opening the command menu.
internal sealed partial class Workbench
{
    private readonly Label counter = new() { TextAlign = ContentAlignment.MiddleRight };
    private readonly Font heading = new("Segoe UI", 11F, FontStyle.Bold);
    private readonly Font bodyFace = new("Segoe UI", 12.5F);
    private readonly Font smallFace = new("Segoe UI", 9.5F);
    private bool editorReady;

    private static DraftButton Tool(string name, Action click)
    {
        var button = new DraftButton { Name = name, UseMnemonic = false };
        button.Click += (_, _) => click();
        return button;
    }

    private int Px(int n) => LogicalToDeviceUnits(n);

    private void SetupEditor()
    {
        SuspendLayout();
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(14, 14, 16);
        draft.BorderStyle = BorderStyle.None;
        draft.BackColor = BackColor;
        draft.Font = bodyFace;
        draft.ScrollBars = ScrollBars.None;
        draft.TextChanged += (_, _) => UpdateCount();
        status.Padding = Padding.Empty;
        status.AutoSize = false;
        status.AutoEllipsis = true;
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.Font = counter.Font = smallFace;
        status.ForeColor = counter.ForeColor = Color.FromArgb(174, 174, 182);
        status.TextChanged += (_, _) => tips.SetToolTip(status, status.Text);
        Control[] items = [draft, fixBtn, capsuleBtn, fromClipboardBtn, editBtn, undoBtn, pockets,
            versionsBtn, grammarBtn, pause, settingsBtn, minimizeBtn, maximizeBtn, closeBtn, status, counter];
        for (int i = 0; i < items.Length; i++) items[i].TabIndex = i;
        Controls.AddRange(items);
        editMenu.Font = smallFace;
        editMenu.ShowImageMargin = false;
        void Item(string label, Action apply, string shortcut = "")
        {
            var item = new ToolStripMenuItem { Name = label, ForeColor = ForeColor,
                ShortcutKeyDisplayString = shortcut, Padding = new Padding(7, 6, 7, 6) };
            item.Click += (_, _) => apply();
            editMenu.Items.Add(item);
        }
        Item("SmartTitle", () => { draft.Focus(); _ = CheckSelection(); }, "Ctrl + Alt + G");
        Item("CheckGrammar", () => _ = ReviewDraft(), "F7");
        Item("PolishButton", () => EditDraft(ActionKind.Proofread));
        Item("TranslitButton", PreviewTranslit);
        Item("LayoutButton", () => Transform(CorrectionEngine.SwitchLayout));
        Item("CaseButton", () => Transform(TextChecks.ToggleCase));
        Item("Action_Check", () => EditDraft(ActionKind.Check));
        editMenu.Items.Add(new ToolStripSeparator());
        Item("AddPocketButton", () => AddPocket(draft.SelectedText), "Ctrl + Alt + J");
        Item("ToDictionaryButton", IgnoreWord);
        Item("RecentTitle", ShowRecent,"Ctrl + H");
        Resize += (_, _) => LayoutEditor();
        DpiChanged += (_, _) => LayoutEditor();
        pockets.TextChanged += (_, _) => LayoutEditor();
        Disposed += (_, _) => { bodyFace.Dispose(); smallFace.Dispose(); heading.Dispose(); };
        editorReady = true;
        ResumeLayout();
    }

    private void UpdateCount() => counter.Text = Loc.T("DraftCount", draft.TextLength);

    private void LocalizeEditor()
    {
        foreach (var item in editMenu.Items.OfType<ToolStripMenuItem>()) item.Text = Loc.T(item.Name!);
        minimizeBtn.Text = Loc.T("DraftMinimize");
        closeBtn.Text = Loc.T("DraftHide");
        pause.Active = paused;
        UpdateCount();
        LayoutEditor();
    }

    private void ShowEditMenu() => editMenu.Show(editBtn, new Point(0, editBtn.Height + Px(4)));

    private void ToggleWindowSize()
    {
        if (WindowState == FormWindowState.Maximized) { WindowState = FormWindowState.Normal; return; }
        MaximizedBounds = Screen.FromControl(this).WorkingArea;
        WindowState = FormWindowState.Maximized;
    }

    private void LayoutEditor()
    {
        if (!editorReady || IsDisposed || Disposing || WindowState == FormWindowState.Minimized) return;
        int w = ClientSize.Width, h = ClientSize.Height;
        int left = Px(15), right = w - Px(15);
        bool narrow = w < Px(705);
        maximizeBtn.Active = WindowState == FormWindowState.Maximized;
        maximizeBtn.Text = Loc.T(maximizeBtn.Active ? "DraftRestore" : "DraftMaximize");
        void Place(DraftButton b, int top, bool end = false, bool icon = false, string shortcut = "")
        {
            b.IconOnly = icon;
            b.AccessibleName = b.Text;
            tips.SetToolTip(b, b.Text + (shortcut == "" ? "" : "   " + shortcut) +
                (b == editBtn ? "\n" + Loc.T("DraftHint") : ""));
            int width = Px(icon ? 37 : b == editBtn ? 65 : 51) +
                (icon ? 0 : TextRenderer.MeasureText(b.Text, b.Font, Size.Empty, TextFormatFlags.NoPadding).Width);
            if (end) right -= width;
            b.SetBounds(end ? right : left, top, width, Px(34));
            if (end) right -= Px(4); else left += width + Px(4);
            b.Invalidate();
        }
        Place(closeBtn, Px(10), true, true);
        Place(maximizeBtn, Px(10), true, true);
        Place(minimizeBtn, Px(10), true, true);
        right = w - Px(15);
        Place(fixBtn, Px(65));
        Place(capsuleBtn, Px(65), shortcut: "Ctrl + Alt + Space");
        Place(fromClipboardBtn, Px(65), icon: narrow, shortcut: "Ctrl + Alt + B");
        Place(editBtn, Px(65), shortcut: "Ctrl + E");
        Place(undoBtn, Px(65), true, narrow);
        left = Px(15); right = w - Px(15);
        Place(pockets, h - Px(82));
        Place(versionsBtn, h - Px(82));
        Place(grammarBtn, h - Px(82), icon: narrow, shortcut: "F7");
        tips.SetToolTip(grammarBtn, Loc.T("CheckHint"));
        Place(settingsBtn, h - Px(82), true, true);
        Place(pause, h - Px(82), true, narrow, "Ctrl + Alt + P");
        int inset = Px(26);
        draft.SetBounds(inset, Px(124), w - inset * 2, Math.Max(Px(56), h - Px(230)));
        status.SetBounds(Px(38), h - Px(36), w - Px(208), Px(31));
        counter.SetBounds(w - Px(164), h - Px(36), Px(139), Px(31));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!editorReady) return;
        var g = e.Graphics;
        int w = ClientSize.Width, h = ClientSize.Height;
        using var edge = new Pen(Color.FromArgb(44, 44, 48));
        g.DrawLine(edge, 0, Px(54), w, Px(54));
        g.DrawLine(edge, Px(25), h - Px(95), w - Px(25), h - Px(95));
        g.DrawLine(edge, 0, h - Px(39), w, h - Px(39));
        using var border = new Pen(Color.FromArgb(62, 62, 68));
        g.DrawRectangle(border, 0, 0, w - 1, h - 1);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var dot = new SolidBrush(paused || !options.Automatic ? Color.Gray : Color.FromArgb(219,219,224));
        g.FillEllipse(dot, Px(24), h - Px(26), Px(6), Px(6));
        var state = g.Save();
        g.TranslateTransform(Px(21), Px(14));
        g.ScaleTransform(Px(26)/24f,Px(26)/24f);
        using var stroke = new Pen(ForeColor, 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(stroke, new Point[] {new Point(12,11),new Point(15,14),new Point(22,6)});
        g.DrawLine(stroke,4,5,4,12);
        g.DrawArc(stroke,4,6,11,12,0,180);
        g.DrawLine(stroke,15,5,15,12);
        g.Restore(state);
        var format = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g,"untypo",heading,new Rectangle(Px(55),0,Px(87),Px(54)),ForeColor,format);
        TextRenderer.DrawText(g,"/  " + Loc.T("DraftAutomation"), Font,
            new Rectangle(Px(117),0,Px(277),Px(54)), Color.FromArgb(180,180,188),format);
    }

    // Use native caption dragging and resize hit tests on the borderless form.
    private bool EditorHitTest(ref Message m)
    {
        if (!editorReady) return false;
        if (m.Msg == 0xA3 && m.WParam == 2)
        {
            ToggleWindowSize();
            m.Result = 0;
            return true;
        }
        if (m.Msg != 0x84) return false;
        var p = PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
        int grip = Px(7);
        bool l = p.X < grip, r = p.X >= Width-grip, t = p.Y < grip, b = p.Y >= Height-grip;
        int hit = WindowState != FormWindowState.Normal ? 0 :
            t ? l ? 13 : r ? 14 : 12 : b ? l ? 16 : r ? 17 : 15 : l ? 10 : r ? 11 : 0;
        if (hit == 0 && p.Y < Px(54)) hit = 2;
        if (hit == 0) return false;
        m.Result = hit;
        return true;
    }
}

internal sealed class DraftButton : Button
{
    private bool hover, pressed;
    public bool Active { get; set; }
    public bool IconOnly { get; set; }

    public DraftButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); pressed = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int D(int n) => LogicalToDeviceUnits(n);
        var ink = !Enabled ? Color.Gray : (hover || Name == "Fix" || Focused)
            ? Color.White : Color.FromArgb(201,201,208);
        if (hover || pressed || Name == "Fix" || Focused)
        {
            using var outline = new GraphicsPath();
            int d = D(14), x = Width-2-d, y = Height-2-d;
            outline.AddArc(1,1,d,d,180,90); outline.AddArc(x,1,d,d,270,90);
            outline.AddArc(x,y,d,d,0,90); outline.AddArc(1,y,d,d,90,90);
            outline.CloseFigure();
            using var fill = new SolidBrush(pressed ? Color.FromArgb(30,30,33) :
                hover ? Color.FromArgb(49,49,54) : Color.FromArgb(36,36,39));
            using var edge = new Pen(Focused && ShowFocusCues ? ink : Color.FromArgb(59,59,65));
            g.FillPath(fill,outline);
            g.DrawPath(edge,outline);
        }
        var state = g.Save();
        int icon = D(20);
        g.TranslateTransform(IconOnly ? (Width-icon)/2f : D(11), (Height-icon)/2f);
        g.ScaleTransform(icon / 22f, icon / 22f);
        using var pen = new Pen(ink,1.55f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        void Line(int x1,int y1,int x2,int y2) => g.DrawLine(pen,x1,y1,x2,y2);
        switch(Name)
        {
            case "FromClipboard":
                g.DrawRectangle(pen,4,5,14,15); g.DrawRectangle(pen,8,2,6,4);
                Line(8,12,10,14); Line(10,14,14,10); break;
            case "Fix":
                Line(4,7,8,11); Line(8,11,17,3); Line(4,17,18,17); break;
            case "Grammar":
                Line(2,15,7,3); Line(7,3,12,15); Line(4,10,10,10);
                Line(11,17,14,20); Line(14,20,21,12); break;
            case "Capsule":
                g.DrawArc(pen,2,9,10,10,45,180); g.DrawArc(pen,9,2,10,10,225,180);
                Line(3,11,11,3); Line(10,18,18,10); Line(7,7,14,14); break;
            case "Edit":
                Line(4,6,18,6); Line(4,11,15,11); Line(4,16,11,16); break;
            case "Undo":
                Line(8,4,3,9); Line(3,9,8,14); Line(3,9,13,9);
                g.DrawArc(pen,8,9,10,10,-90,165); break;
            case "Pockets":
                Line(3,4,19,4); Line(3,4,3,11); Line(19,4,19,11);
                g.DrawArc(pen,3,3,16,16,0,180); Line(7,10,11,13); Line(11,13,15,10); break;
            case "History":
                g.DrawArc(pen,3,3,16,16,202,315); Line(3,3,3,9); Line(3,9,8,9);
                Line(11,7,11,12); Line(11,12,14,14); break;
            case "Pause" when Active: Line(6,4,17,11); Line(17,11,6,18); Line(6,18,6,4); break;
            case "Pause": g.DrawRectangle(pen,5,4,3,14); g.DrawRectangle(pen,14,4,3,14); break;
            case "Settings":
                Line(2,6,6,6); Line(12,6,20,6); g.DrawEllipse(pen,6,3,6,6);
                Line(2,16,10,16); Line(16,16,20,16); g.DrawEllipse(pen,10,13,6,6); break;
            case "Minimize": Line(5,11,17,11); break;
            case "Maximize" when Active:
                g.DrawRectangle(pen,4,8,10,10); Line(8,8,8,4); Line(8,4,18,4); Line(18,4,18,14); Line(18,14,14,14); break;
            case "Maximize": g.DrawRectangle(pen,5,5,12,12); break;
            case "Close": Line(5,5,17,17); Line(17,5,5,17); break;
        }
        g.Restore(state);
        if (IconOnly) return;
        TextRenderer.DrawText(g,Text,Font,new Rectangle(D(38),0,Width-D(40),Height),ink,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        if (Name=="Edit")
            g.DrawLines(pen, new Point[] {new Point(Width-D(20),D(15)),new Point(Width-D(16),D(19)),new Point(Width-D(12),D(15))});
    }
}
