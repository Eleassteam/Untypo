using System.Drawing.Drawing2D;

namespace Untypo.Desktop;

// Shared by the draft and the non-activating external suggestion window.
internal sealed class HintCard : Control
{
    private string detail = "", label = "";
    private readonly System.Windows.Forms.Timer reveal = new() { Interval=15 };
    private long started;
    private const int RevealMs=110;
    private bool multiple;
    private int hot = -1;
    private readonly Font primary = new("Segoe UI", 11F, FontStyle.Bold);
    private readonly Font caption = new("Segoe UI", 9.25F);
    private readonly ToolTip tooltip = new();
    internal event Action<int>? Pick;
    internal bool External { get; init; }

    protected override void WndProc(ref Message m)
    {
        if (External && m.Msg == 0x21) { m.Result = 3; return; } // MA_NOACTIVATE
        base.WndProc(ref m);
    }

    internal HintCard()
    {
        Name = "Hint";
        AccessibleRole = AccessibleRole.PushButton;
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        DoubleBuffered = true;
        reveal.Tick+=(_,_)=>{
            if(!Visible || Environment.TickCount64-started>=RevealMs) reveal.Stop();
            Invalidate();
        };
        VisibleChanged+=(_,_)=>{
            reveal.Stop();
            if(!Visible || !System.Windows.SystemParameters.ClientAreaAnimation) return;
            started=Environment.TickCount64;
            reveal.Start();
        };
        BackColor = Color.FromArgb(30,30,34);
        ForeColor = Color.FromArgb(245,245,248);
        Cursor = Cursors.Hand;
        Visible = false;
    }

    private int D(int n) => LogicalToDeviceUnits(n);

    internal void Present(Rectangle area, Point anchor, int lineHeight, string value, string note, bool next, string? original=null)
    {
        multiple = next;
        hot = -1;
        Text = value;
        detail = note;
        label=string.IsNullOrEmpty(original) || original==value ? value : original+"  →  "+value;
        AccessibleName = label + ". " + note;
        tooltip.SetToolTip(this, AccessibleName);
        int natural = TextRenderer.MeasureText(label, primary).Width + D(next ? 145 : 116);
        int w = Math.Min(area.Width, Math.Clamp(natural, D(314), D(480)));
        if(natural>w) label=value;
        int h = D(71);
        int x = Math.Clamp(anchor.X - D(10), area.Left, area.Right - w);
        int y = anchor.Y + lineHeight + D(6);
        if (y + h > area.Bottom) y = anchor.Y - h - D(5);
        y = Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - h));
        SetBounds(x,y,w,h);
        using var shape = Outline(0);
        var previous = Region;
        Region = new Region(shape);
        previous?.Dispose();
        BringToFront();
        Visible = true;
        Invalidate();
    }

    private GraphicsPath Outline(int pad)
    {
        int d = D(20);
        int x = Width - pad - d, y = Height - pad - d;
        var path = new GraphicsPath();
        path.AddArc(pad,pad,d,d,180,90); path.AddArc(x,pad,d,d,270,90);
        path.AddArc(x,y,d,d,0,90); path.AddArc(pad,y,d,d,90,90);
        path.CloseFigure();
        return path;
    }

    internal void Forget()
    {
        reveal.Stop();
        label=detail=Text="";
        AccessibleName="";
        tooltip.SetToolTip(this,null);
    }

    private int Hit(int x) => x >= Width-D(35) ? 2 : multiple && x >= Width-D(67) ? 1 : 0;
    protected override void OnMouseMove(MouseEventArgs e)
    {
        int part = Hit(e.X);
        if (part == hot) return;
        hot = part;
        tooltip.SetToolTip(this, part == 0 ? AccessibleName : Loc.T(part == 1 ? "NextHint" : "HintDismiss"));
        Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)) Pick?.Invoke(Hit(e.X));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (hot == 0) g.Clear(Color.FromArgb(39,39,44));
        using var edge = new Pen(Color.FromArgb(76,76,84));
        using var outline = Outline(1);
        g.DrawPath(edge, outline);
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        int right = Width - D(multiple ? 69 : 36);
        int key = External ? right : right-D(49);
        var muted = Color.FromArgb(181,181,193);
        // Keep the click regions still. Only the label settles into place.
        double progress=reveal.Enabled ? Math.Clamp((Environment.TickCount64-started)/(double)RevealMs,0,1) : 1;
        int rise=(int)Math.Round(D(4)*Math.Pow(1-progress,3));
        TextRenderer.DrawText(g,label,primary,new Rectangle(D(15),D(7)+rise,key-D(22),D(27)),ForeColor,flags);
        TextRenderer.DrawText(g,detail,caption,new Rectangle(D(15),D(35),right-D(20),D(24)),muted,flags);
        if (!External)
        {
            g.DrawRectangle(edge,key,D(10),D(40),D(21));
            TextRenderer.DrawText(g,"Tab",caption,new Rectangle(key,D(10),D(40),D(21)),ForeColor,
                flags|TextFormatFlags.HorizontalCenter);
        }
        using var cross = new Pen(hot == 2 ? ForeColor : muted,D(1)+.4f);
        int x = Width-D(21), y = D(21), a = D(5);
        g.DrawLine(cross,x-a,y-a,x+a,y+a);
        g.DrawLine(cross,x+a,y-a,x-a,y+a);
        if (!multiple) return;
        using var arrow = new Pen(hot == 1 ? ForeColor : muted,D(1)+.5f);
        x -= D(30);
        g.DrawLine(arrow,x-a/2,y-a,x+a/2,y);
        g.DrawLine(arrow,x+a/2,y,x-a/2,y+a);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { reveal.Dispose(); primary.Dispose(); caption.Dispose(); tooltip.Dispose(); }
        base.Dispose(disposing);
    }
}
