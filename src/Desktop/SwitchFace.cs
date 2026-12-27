using W = System.Windows;
using M = System.Windows.Media;
using A = System.Windows.Media.Animation;

namespace Untypo.Desktop;

// Only the 42 x 22 drawing changes. The CheckBox owns focus, semantics and the full row hit area.
internal sealed class SwitchFace : W.FrameworkElement
{
    internal const int DurationMs = 340;
    private const double Duration = DurationMs / 1000d;
    private static readonly W.DependencyProperty TimeProperty = W.DependencyProperty.Register(
        "Time", typeof(double), typeof(SwitchFace), new W.FrameworkPropertyMetadata(Duration, W.FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly W.DependencyProperty PressureProperty = W.DependencyProperty.Register(
        "Pressure", typeof(double), typeof(SwitchFace), new W.FrameworkPropertyMetadata(0d, W.FrameworkPropertyMetadataOptions.AffectsRender));

    private double origin, velocity, goal;
    internal A.AnimationClock? Clock { get; private set; }

    // Closed form of a damped spring. Sampling the WPF clock keeps the same path at any
    // frame rate and preserves both position and velocity across a reversal.
    internal (double Position, double Velocity) State
    {
        get
        {
            double t = (double)GetValue(TimeProperty);
            if (t >= Duration) return (goal, 0);
            const double decay = 14, rate = 12.5;
            double offset = origin - goal, b = (velocity + decay * offset) / rate;
            double cos = Math.Cos(rate * t), sin = Math.Sin(rate * t), fade = Math.Exp(-decay * t);
            double displacement = fade * (offset * cos + b * sin);
            double speed = fade * (velocity * cos - (rate * offset + decay * b) * sin);

            // Fade the residual oscillation to rest before WPF drops the clock.
            // Include the envelope's derivative when handing velocity to a reversal.
            const double tail = .12;
            double u = Math.Clamp((Duration - t) / tail, 0, 1);
            double weight = u * u * (3 - 2 * u);
            return (goal + displacement * weight, speed * weight - displacement * 6 * u * (1 - u) / tail);
        }
    }

    internal void Move(bool on, bool smooth)
    {
        (origin, velocity) = State;
        goal = on ? 1 : 0;
        if (!smooth || (origin == goal && velocity == 0))
        {
            Clock = null;
            BeginAnimation(TimeProperty, null);
            Press(false, false);
            InvalidateVisual();
            return;
        }

        Clock = new A.DoubleAnimation(0, Duration, TimeSpan.FromSeconds(Duration)) { FillBehavior = A.FillBehavior.Stop }.CreateClock();
        ApplyAnimationClock(TimeProperty, Clock);
        Clock.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, A.TimeSeekOrigin.BeginTime);
    }

    internal A.AnimationClock? Press(bool down, bool smooth) =>
        Motion.Change(this, PressureProperty, down ? 1 : 0, smooth, down ? 105 : 145);

    internal W.Rect Thumb
    {
        get
        {
            double x = Math.Clamp(State.Position, -.05, 1.05), p = Math.Clamp(x, 0, 1);
            double stretch = 4.5 * (4 * p * (1 - p)) + 2.4 * (double)GetValue(PressureProperty);
            double h = 16 - .14 * stretch;
            return new(3 + 20 * x - p * stretch, 11 - h / 2, 16 + stretch, h);
        }
    }

    private static double Blend(double position, double start, double end)
    {
        double p = Math.Clamp((position - start) / (end - start), 0, 1);
        return p * p * (3 - 2 * p);
    }

    private static M.Color Gray(byte v) => M.Color.FromRgb(v, v, (byte)(v + 3));
    private static readonly M.Brush Track = new M.LinearGradientBrush(Gray(38), Gray(48), 90);
    private static readonly M.Pen Edge = new(new M.SolidColorBrush(Gray(73)), 1);
    private static readonly M.Brush Pearl = new M.LinearGradientBrush(Gray(251), Gray(219), 90);
    private static readonly M.Brush Ink = new M.SolidColorBrush(Gray(24));
    private static readonly M.Brush Shadow = new M.SolidColorBrush(M.Color.FromArgb(100, 0, 0, 0));
    private static readonly M.Pen Stroke = new(M.Brushes.White, 1.65)
        { StartLineCap = M.PenLineCap.Round, EndLineCap = M.PenLineCap.Round };

    protected override void OnRender(M.DrawingContext dc)
    {
        double p = Math.Clamp(State.Position, 0, 1);
        var box = Thumb;
        double cx = box.Left + box.Width / 2;
        dc.DrawRoundedRectangle(Track, Edge, new(.5, .5, 41, 21), 10.5, 10.5);
        if (p > 0)
        {
            dc.PushOpacity(Blend(p, .07, .93));
            dc.DrawRoundedRectangle(Pearl, null, new(0, 0, 22 + 20 * p, 22), 11, 11);
            dc.Pop();
        }

        // The dash expands into the dark thumb. A bright rim remains visible through
        // the midpoint, where cross-fading the entire thumb would lose contrast.
        double k = Blend(p, .06, .84);
        if (k < 1)
        {
            dc.PushOpacity(1 - k);
            dc.DrawRoundedRectangle(Shadow, null, new(box.X, box.Y + 1, box.Width, box.Height), 9, 9);
            dc.Pop();
            dc.DrawRoundedRectangle(Pearl, null, box, 9, 9);
        }
        double w = 6 + (box.Width - 6) * k, h = 1.6 + (box.Height - 1.6) * k;
        dc.DrawRoundedRectangle(Ink, null, new(cx - w / 2, 11 - h / 2, w, h), h / 2, h / 2);

        // Don't flash a dot when a toggle is reversed halfway across the track.
        double tick = Blend(p, .62, .99);
        if (tick <= 0) return;
        W.Point start = new(cx - 3.35, 10.85), bend = new(cx - .95, 13.3), end = new(cx + 3.6, 8.6);
        dc.PushOpacity(Blend(tick, 0, .3));
        dc.DrawLine(Stroke, start, start + (bend - start) * Math.Min(1, .5 + tick / .68));
        if (tick > .34) dc.DrawLine(Stroke, bend, bend + (end - bend) * ((tick - .34) / .66));
        dc.Pop();
    }
}
