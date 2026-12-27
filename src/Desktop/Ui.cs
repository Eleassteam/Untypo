using System.Runtime.InteropServices;
using Untypo.Localization;
using Untypo.Writing;

namespace Untypo.Desktop;

// Keep the native edit handles and their undo history in the secondary windows.
internal static class Ui
{
    private static readonly Color Surface = Color.FromArgb(15, 15, 17);
    private static readonly Color Field = Color.FromArgb(27, 27, 30);
    private static readonly Color Ink = Color.FromArgb(237, 237, 241);
    internal static readonly Icon Brand = new(typeof(Ui).Assembly.GetManifestResourceStream("untypo.ico")!, 32, 32);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    public static void Graphite(Form form)
    {
        form.Icon = Brand;
        form.BackColor = Surface;
        form.ForeColor = Ink;
        form.HandleCreated += (_, _) =>
        {
            int useDark = 1;
            DwmSetWindowAttribute(form.Handle, 20, ref useDark, sizeof(int));
        };
    }

    public static ContextMenuStrip TrayMenu() => new()
    {
        ShowImageMargin = false, BackColor = Field, ForeColor = Ink,
        Renderer = new ToolStripProfessionalRenderer(new GraphiteMenu()) { RoundedEdges = false }
    };

    private sealed class GraphiteMenu : ProfessionalColorTable
    {
        public override Color MenuItemSelected => Color.FromArgb(53, 53, 58);
        public override Color MenuItemBorder => MenuItemSelected;
        public override Color MenuBorder => MenuItemSelected;
        public override Color ToolStripDropDownBackground => Field;
    }

    public static TableLayoutPanel Stack(params (Control Control, float Weight)[] rows)
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length,
            Padding = new Padding(14), AutoScroll = true
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < rows.Length; i++)
        {
            var (control, weight) = rows[i];
            grid.RowStyles.Add(weight > 0 ? new RowStyle(SizeType.Percent, weight) : new RowStyle(SizeType.AutoSize));
            control.Dock = DockStyle.Fill;
            control.TabIndex = i;
            grid.Controls.Add(control, 0, i);
        }
        return grid;
    }

    public static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        row.Controls.AddRange(controls);
        return row;
    }

    public static Label Note(string text) => new()
    {
        Text = text, AutoSize = true, UseMnemonic = false, Padding = new Padding(0, 6, 0, 6),
        ForeColor = Color.FromArgb(187,187,194)
    };

    public static Button Btn(string title, Action click)
    {
        var b = new Button { Text = title, AutoSize = true, Padding = new Padding(5, 2, 5, 2),
            FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = Ink, Cursor = Cursors.Hand };
        b.FlatAppearance.BorderColor = Color.FromArgb(52, 52, 56);
        b.FlatAppearance.MouseOverBackColor = Color.FromArgb(43, 43, 47);
        b.FlatAppearance.MouseDownBackColor = Color.FromArgb(59, 59, 64);
        b.Click += (_, _) => click();
        return b;
    }

    public static TextBox Area(string name, string label, string text = "") => new()
    {
        Name = name, AccessibleName = label, Multiline = true, MaxLength = 65536,
        BorderStyle = BorderStyle.FixedSingle, ForeColor = Ink, BackColor = Field,
        HideSelection = false, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true,
        Text = text.ReplaceLineEndings(), MinimumSize = new Size(100, 56)
    };

    public static bool Copy(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        try { Clipboard.SetText(value); return true; }
        catch (ExternalException) { return false; }
    }

    public static string Title(ActionKind kind) => kind switch
    {
        ActionKind.Shorten => Loc.T("Action_Shorten"), ActionKind.Expand => Loc.T("Action_Expand"),
        ActionKind.Formal => Loc.T("Action_Formal"), ActionKind.Casual => Loc.T("Action_Casual"),
        ActionKind.Synonym => Loc.T("Action_Synonym"), ActionKind.Thought => Loc.T("Action_Thought"),
        ActionKind.ReplyYes => Loc.T("Action_ReplyYes"), ActionKind.ReplyNo => Loc.T("Action_ReplyNo"),
        ActionKind.ReplyClarify => Loc.T("Action_ReplyClarify"), ActionKind.ReplyLater => Loc.T("Action_ReplyLater"),
        ActionKind.Proofread => Loc.T("Action_Proofread"), ActionKind.Translate => Loc.T("Action_Translate"),
        ActionKind.Continue => Loc.T("Action_Continue"), ActionKind.Summarize => Loc.T("Action_Summarize"),
        ActionKind.Explain => Loc.T("Action_Explain"), ActionKind.Soften => Loc.T("Action_Soften"),
        ActionKind.Confident => Loc.T("Action_Confident"), ActionKind.Check => Loc.T("Action_Check"),
        ActionKind.Combine => Loc.T("Action_Combine"), ActionKind.Chat => Loc.T("Action_Chat"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
