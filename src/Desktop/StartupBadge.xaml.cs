using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using W = System.Windows;
using M = System.Windows.Media;

namespace Untypo.Desktop;

// One short acknowledgement after tray registration. The host has no input
// controls, taskbar button or activation path. No permanent rendering timer.
internal partial class StartupBadge : W.Controls.UserControl
{
    internal StartupBadge(bool existing)
    {
        InitializeComponent();
        Status.Text = Loc.T(existing ? "BadgeExisting" : "BadgeRunning");
        Loc.LanguageChanged += OnLanguageChanged;
        Unloaded += (_, _) => Loc.LanguageChanged -= OnLanguageChanged;

        void OnLanguageChanged() => Status.Text = Loc.T(existing ? "BadgeExisting" : "BadgeRunning");
    }

    internal HwndSource CreateHost()
    {
        const int popup = unchecked((int)0x80000000);
        const int toolWindow = 0x80, noActivate = 0x08000000, transparent = 0x20;
        return new HwndSource(new HwndSourceParameters("untypo", (int)Width, (int)Height)
        {
            WindowStyle = popup,
            ExtendedWindowStyle = toolWindow | noActivate | transparent,
            UsesPerPixelOpacity = true
        }) { SizeToContent = W.SizeToContent.Manual, RootVisual = this };
    }

    internal M.Animation.AnimationClock[] StartMotion() =>
    [
        Motion.Sequence(Surface, OpacityProperty, (0, 0), (190, 1), (1430, 1), (1610, 0)),
        Motion.Sequence(Rise, M.TranslateTransform.YProperty, (0, 8), (240, 0), (1430, 0), (1610, 6)),
        Motion.Sequence(Mark, W.Shapes.Shape.StrokeDashOffsetProperty, (0, 17), (50, 17), (350, 0)),
        Motion.Sequence(Tick, W.Shapes.Shape.StrokeDashOffsetProperty, (0, 7), (225, 7), (470, 0)),
        Motion.Sequence(Status, OpacityProperty, (0, 0), (205, 0), (430, 1))
    ];

    internal void Play(bool animate, Action finished)
    {
        if (animate) StartMotion();
        // Dispose even if the compositor is paused or reduced motion is enabled.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1640) };
        timer.Tick += (_, _) => { timer.Stop(); finished(); };
        timer.Start();
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    internal static bool ShowOnce(bool existing)
    {
        if (Screen.PrimaryScreen is not { } primary) return false;
        HwndSource? host = null;
        try
        {
            var badge = new StartupBadge(existing);
            host = badge.CreateHost();
            var area = primary.WorkingArea;
            var scale = host.CompositionTarget.TransformToDevice;
            int width = (int)Math.Ceiling(badge.Width * scale.M11);
            int height = (int)Math.Ceiling(badge.Height * scale.M22);
            const uint noActivate = 0x10, show = 0x40;
            if (!SetWindowPos(host.Handle, -1, area.Right - width - (int)(14 * scale.M11),
                    area.Bottom - height - (int)(4 * scale.M22), width, height, noActivate | show))
            { host.Dispose(); return false; }
            badge.Play(W.SystemParameters.ClientAreaAnimation, () =>
            {
                host.Dispose();
                if (existing) Application.ExitThread();
            });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or COMException)
        {
            host?.Dispose();
            return false;
        }
    }
}
