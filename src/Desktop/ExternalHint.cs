using System.Runtime.InteropServices;
using Untypo.Rules;

namespace Untypo.Desktop;

// A tool window with no activation, no key hooks and no focus transfer to the editor.
internal sealed class ExternalHint : Form
{
    private readonly HintCard card = new() { External = true };
    private readonly System.Windows.Forms.Timer expiry = new() { Interval = 8000 };
    private TextEdit? shown;
    private Action? apply;

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out BoundsRect rect);
    [StructLayout(LayoutKind.Sequential)]
    private struct BoundsRect { internal int Left, Top, Right, Bottom; }

    internal ExternalHint()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        BackColor = card.BackColor;
        Controls.Add(card);
        expiry.Tick += (_,_) => Dismiss();
        card.Pick += action =>
        {
            var accept = apply;
            Dismiss();
            if (action == 0) accept?.Invoke();
        };
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return p;
        }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = 3; return; }
        base.WndProc(ref m);
    }

    private void Dismiss()
    {
        expiry.Stop();
        apply = null;
        if (Visible) Hide();
        card.Text = "";
        card.AccessibleName = "";
    }

    internal void Clear()
    {
        if (shown == null) return;
        shown = null;
        Dismiss();
    }

    internal static Point Place(Rectangle area, Rectangle caret, Size size)
    {
        int y = caret.Bottom + 7;
        if (y + size.Height > area.Bottom) y = caret.Top - size.Height - 7;
        return new(Math.Clamp(caret.Left - 10,area.Left,Math.Max(area.Left,area.Right-size.Width)),
            Math.Clamp(y,area.Top,Math.Max(area.Top,area.Bottom-size.Height)));
    }

    internal void Offer(nint window, Rectangle anchor, TextEdit edit, Action accept, bool feedback = false)
    {
        // A dismissed hint stays dismissed until a new typing observation.
        if (ReferenceEquals(shown,edit)) return;
        Clear();
        if (NativeField.Focus().Window != window || !GetWindowRect(window,out var r)) return;
        var bounds = Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
        if (anchor.IsEmpty || !bounds.IntersectsWith(anchor))
            anchor = new Rectangle(bounds.Left + 20,bounds.Bottom - 18,1,16);
        var area = Screen.FromRectangle(anchor).WorkingArea;
        if (!area.IntersectsWith(anchor)) return;
        Prepare(area,anchor,edit,accept,feedback);
        expiry.Interval = feedback && edit.After != edit.Before ? 2800 : 8000;
        if (NativeField.Focus().Window != window) { Clear(); return; }
        Show();
        expiry.Start();
    }

    internal void Prepare(Rectangle area, Rectangle anchor, TextEdit edit, Action accept, bool feedback = false)
    {
        shown = edit;
        apply = accept;
        Location = anchor.Location;
        _ = Handle;
        _ = card.Handle;
        bool exclude = feedback && edit.Before == edit.After;
        string value = feedback && !exclude ? edit.Before + " → " + edit.After : edit.After;
        string detail = Loc.T(!feedback ? "ExternalHint" : exclude ? "HintExcept" : "ClickUndo");
        card.Present(new Rectangle(Point.Empty,area.Size),Point.Empty,0,value,detail,false);
        card.Location = Point.Empty;
        ClientSize = card.Size;
        var old = Region;
        Region = card.Region?.Clone();
        old?.Dispose();
        Location = Place(area,anchor,Size);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) expiry.Dispose();
        base.Dispose(disposing);
    }
}
