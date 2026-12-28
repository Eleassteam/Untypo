using System.Runtime.InteropServices;
using W = System.Windows;
using C = System.Windows.Controls;
using K = System.Windows.Input;
using M = System.Windows.Media;
using A = System.Windows.Media.Animation;

namespace Untypo.Desktop;

internal enum TrayAction { None, Clipboard, Draft, Pockets, Dictionary, Settings, Pause }

// A one-shot transition. A new target takes over at the currently displayed
// value. Removing the animation on completion leaves the base value in place.
internal static class Motion
{
    internal static A.AnimationClock Sequence(A.IAnimatable target, W.DependencyProperty property, params (int Ms, double Value)[] keys)
    {
        var animation = new A.DoubleAnimationUsingKeyFrames();
        var easing = new A.CubicEase { EasingMode = A.EasingMode.EaseOut };
        foreach (var (ms, value) in keys)
            animation.KeyFrames.Add(new A.EasingDoubleKeyFrame(value, TimeSpan.FromMilliseconds(ms), easing));
        var clock = animation.CreateClock();
        target.ApplyAnimationClock(property, clock);
        clock.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, A.TimeSeekOrigin.BeginTime);
        return clock;
    }

    internal static void To(W.UIElement element, double opacity, bool animate, int duration, Action? finished = null) =>
        Change(element, W.UIElement.OpacityProperty, opacity, animate, duration, finished);
    internal static void Slide(M.TranslateTransform shift, double distance, bool animate, int duration, bool vertical = false) =>
        Change(shift, vertical ? M.TranslateTransform.YProperty : M.TranslateTransform.XProperty, distance, animate, duration);

    internal static A.AnimationClock? Change(A.IAnimatable target, W.DependencyProperty property, double end, bool animate, int duration,
        Action? finished = null)
    {
        var view = (W.DependencyObject)target;
        double start = (double)view.GetValue(property);
        target.BeginAnimation(property, null);
        view.SetValue(property, end);
        if (!animate || Math.Abs(start - end) < .001) { finished?.Invoke(); return null; }
        var transition = new A.DoubleAnimation(start, end, TimeSpan.FromMilliseconds(duration))
        {
            EasingFunction = new A.CubicEase { EasingMode = A.EasingMode.EaseOut },
            FillBehavior = A.FillBehavior.Stop
        }.CreateClock();
        if (finished != null) transition.Completed += (_, _) => finished();
        target.ApplyAnimationClock(property, transition);
        transition.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, A.TimeSeekOrigin.BeginTime);
        return transition;
    }
}

internal partial class TrayPanel : C.UserControl
{
    private const string ChatTerms = "чаты telegram discord телеграм дискорд codex chatgpt браузеры программы окна apps browsers chrome edge firefox";
    private sealed record Command(TrayAction Action, string Title, string Key, string Terms, string Icon, W.Thickness Gap = default);
    private Command[] all = [];
    private bool pausedState;
    private Preferences panelOptions = new();
    private readonly bool animate;
    private readonly M.TranslateTransform settingsShift = new();
    private bool pointing;
    private TrayAction result;
    internal Preferences? Saved { get; private set; }
    internal bool SettingsShown { get; private set; }
    internal TrayAction Selected => (Commands.SelectedItem as Command)?.Action ?? TrayAction.None;
    private W.Window? window;

    internal TrayPanel(Preferences options, bool paused, bool animate)
    {
        this.animate = animate;
        InitializeComponent();
        panelOptions = options;
        pausedState = paused;
        Options.RenderTransform = settingsShift;
        all = BuildCommands(paused);
        Loc.LanguageChanged += OnLanguageChanged;
        Unloaded += (_, _) => Loc.LanguageChanged -= OnLanguageChanged;
        Status.Text = StatusLine(paused, options);
        Signal.Opacity = paused ? .4 : 1;
        Options.LoadValues(options, animate);
        Options.GoBack = Back;
        Options.Commit = saved => { Saved = saved; Finish(TrayAction.None); };
        Refresh();
    }

    private static Command[] BuildCommands(bool paused) =>
    [
        new(TrayAction.Clipboard, Loc.T("CmdClipboard"), "B", "текст сообщение clipboard вставить fix clipboard text message insert",
            "M8,4 H5 Q3,4 3,6 V18 Q3,20 5,20 H16 Q18,20 18,18 V6 Q18,4 16,4 H14 M8,2 H13 Q14,2 14,3 V6 H7 V3 Q7,2 8,2 M7,13 L10,16 15,10"),
        new(TrayAction.Draft, Loc.T("CmdDraft"), "N", "редактор текст написать draft editor write text open",
            "M11,4 H5 Q3,4 3,6 V17 Q3,19 5,19 H16 Q18,19 18,17 V12 M9,14 L10,10 17,3 Q19,1 21,5 L13,13 Z M16,4 L19,7"),
        new(TrayAction.Pockets, Loc.T("CmdPockets"), "J", "вставки фрагменты pockets fragments snippets",
            "M3,4 H19 V11 Q19,16 11,20 Q3,16 3,11 Z M7,10 L11,14 15,10", new W.Thickness(0,20,0,0)),
        new(TrayAction.Dictionary, Loc.T("CmdDictionary"), "D", "dictionary замены исключения сокращения words snippets exceptions",
            "M5,3 H18 V19 H5 Q3,19 3,17 V5 Q3,3 5,3 M3,17 Q3,15 5,15 H18 M8,11 L10.5,6 13,11 M9,9 H12"),
        new(TrayAction.Settings, Loc.T("CmdSettings"), ",", "горячие клавиши ввод раскладка раскладку язык ru en модель ollama настройки settings language hotkeys input layout model preferences " + ChatTerms,
            "M3,6 H7 M13,6 H19 M3,16 H11 M17,16 H19 M13,6 A3,3 0 1 1 7,6 A3,3 0 1 1 13,6 M17,16 A3,3 0 1 1 11,16 A3,3 0 1 1 17,16"),
        new(TrayAction.Pause, paused ? Loc.T("CmdResume") : Loc.T("CmdPause"), "P", "пауза pause resume приостановить возобновить stop continue",
            paused ? "M6,3 L19,11 6,19 Z" : "M6,4 H9 V18 H6 Z M14,4 H17 V18 H14 Z")
    ];

    private static string StatusLine(bool paused, Preferences options) => paused ? Loc.T("StatusPaused") :
        !options.Automatic ? Loc.T("StatusManual") : options.AllApps ? Loc.T("StatusApps") :
        options.CodexTyping ? "Codex / ChatGPT" : options.Browsers ? Loc.T("StatusBrowser") : options.External ? Loc.T("StatusAuto") :
        options.TelegramTyping && options.DiscordTyping ? Loc.T("StatusTelegramDiscord") :
        options.TelegramTyping ? "Telegram" : options.DiscordTyping ? "Discord" : Loc.T("StatusDraftOnly");

    private void OnLanguageChanged()
    {
        all = BuildCommands(pausedState);
        Status.Text = StatusLine(pausedState, panelOptions);
        Refresh();
    }

    private void Filter(object sender, C.TextChangedEventArgs e) => Refresh();
    private void ClearSearch(object sender, W.RoutedEventArgs e) { Query.Clear(); Query.Focus(); }
    private void Dismiss(object sender, W.RoutedEventArgs e) => Finish(TrayAction.None);

    private void Refresh()
    {
        string term = Query.Text.Trim();
        bool full = term == "";
        pointing = false;
        Caption.Text = full ? Loc.T("CaptionQuick") : Loc.T("CaptionResults");
        Cue.Visibility = Query.Text.Length == 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        Divider.Visibility = full ? W.Visibility.Visible : W.Visibility.Collapsed;
        Commands.ItemsSource = full ? all : all.Where(c => (c.Title + " " + c.Terms)
            .Contains(term, StringComparison.OrdinalIgnoreCase)).Select(c => c with { Gap = default }).ToArray();
        bool empty = Commands.Items.Count == 0;
        Empty.Visibility = empty ? W.Visibility.Visible : W.Visibility.Collapsed;
        Highlight.Visibility = empty ? W.Visibility.Collapsed : W.Visibility.Visible;
        if (!empty) Commands.SelectedIndex = 0;
    }

    private void SelectRow(object sender, C.SelectionChangedEventArgs e)
    {
        int index = Commands.SelectedIndex;
        if (index < 0) return;
        double position = index * 42 + (index > 1 && Divider.Visibility == W.Visibility.Visible ? 20 : 0);
        Motion.Slide(Track, position, animate && pointing, 150, true);
    }

    private void Hover(object sender, K.MouseEventArgs e) =>
        PointTo(Commands.ItemContainerGenerator.IndexFromContainer((C.ListBoxItem)sender));

    internal void PointTo(int index)
    {
        if (index < 0 || index >= Commands.Items.Count) return;
        pointing = true;
        Commands.SelectedIndex = index;
    }

    private void ClickRow(object sender, K.MouseButtonEventArgs e)
    {
        if (sender is C.ListBoxItem { DataContext: Command row } item && item.IsMouseOver)
        {
            e.Handled = true;
            Choose(row.Action);
        }
    }

    internal void Move(int direction)
    {
        pointing = false;
        int count = Commands.Items.Count;
        if (count == 0) return;
        Commands.SelectedIndex = (Commands.SelectedIndex + direction + count) % count;
        Query.Focus();
    }

    internal void Back()
    {
        if (SettingsShown)
        {
            if (Options.BackDetail() || Options.HideModels()) return;
            Options.RevertLanguagePreview();
            SwitchPage(false);
            Query.Focus();
        }
        else if (Query.Text != "") { Query.Clear(); Query.Focus(); }
        else Finish(TrayAction.None);
    }

    private void SwitchPage(bool settings)
    {
        SettingsShown = settings;
        W.UIElement next = settings ? Options : Home;
        W.UIElement previous = settings ? Home : Options;
        var enter = settings ? settingsShift : HomeShift;
        var leave = settings ? HomeShift : settingsShift;
        int direction = settings ? 1 : -1;
        if (next.Visibility != W.Visibility.Visible)
        {
            Motion.To(next, 0, false, 0);
            Motion.Slide(enter, 16 * direction, false, 0);
            next.Visibility = W.Visibility.Visible;
        }
        // Disabling a native WPF list replaces its dark background with the
        // system disabled surface for a frame. Route input to the new page instead.
        next.IsHitTestVisible = true;
        previous.IsHitTestVisible = false;
        K.KeyboardNavigation.SetTabNavigation(next, K.KeyboardNavigationMode.Continue);
        K.KeyboardNavigation.SetTabNavigation(previous, K.KeyboardNavigationMode.None);
        Motion.Slide(leave, -16 * direction, animate, 150);
        Motion.To(previous, 0, animate, 150, () =>
        {
            if (!previous.IsHitTestVisible) previous.Visibility = W.Visibility.Collapsed;
        });
        Motion.To(next, 1, animate, 150);
        Motion.Slide(enter, 0, animate, 200);
    }

    internal void Choose(TrayAction action)
    {
        if (action == TrayAction.None) return;
        if (action is TrayAction.Dictionary or TrayAction.Settings)
        {
            Options.LoadValues(Options.Initial, animate);
            string term = Query.Text.Trim();
            bool chats = term.Length >= 2 && ChatTerms.Contains(term, StringComparison.OrdinalIgnoreCase);
            Options.SelectPage(action == TrayAction.Dictionary ? 1 : chats ? 3 : 0);
            SwitchPage(true);
            if (action == TrayAction.Dictionary) Options.Ignored.Focus();
            else if (chats) Options.ChatsTab.Focus();
            else Options.InputTab.Focus();
            return;
        }
        Finish(action);
    }

    private void KeyPressed(object sender, K.KeyEventArgs e)
    {
        if (e.Key == K.Key.Escape) { e.Handled = true; Back(); return; }
        if (SettingsShown) return;
        if (K.Keyboard.Modifiers == K.ModifierKeys.Control)
        {
            string key = e.Key == K.Key.OemComma ? "," : e.Key.ToString();
            if (all.FirstOrDefault(row => row.Key == key) is { } command)
            {
                e.Handled = true;
                Choose(command.Action);
            }
            return;
        }
        if (K.Keyboard.Modifiers != K.ModifierKeys.None) return;
        if (e.Key is K.Key.Up or K.Key.Down) { e.Handled = true; Move(e.Key == K.Key.Down ? 1 : -1); }
        if (e.Key == K.Key.Enter && (Query.IsKeyboardFocusWithin || Commands.IsKeyboardFocusWithin))
        { e.Handled = true; Choose(Selected); }
    }

    private void Finish(TrayAction action)
    {
        result = action;
        window?.Close();
    }

    internal void Enter()
    {
        if (!animate) return;
        Surface.Opacity = 0;
        Rise.Y = 9;
        Motion.To(Surface, 1, true, 160);
        Motion.Slide(Rise, 0, true, 200, true);
    }

    internal TrayAction Open(bool settings, bool welcome = false)
    {
        var popup = window = new W.Window
        {
            Title = "untypo", ShowInTaskbar = false, WindowStyle = W.WindowStyle.None,
            AllowsTransparency = true, Background = M.Brushes.Transparent, ResizeMode = W.ResizeMode.NoResize,
            SizeToContent = W.SizeToContent.WidthAndHeight, Content = this,
            WindowStartupLocation = W.WindowStartupLocation.Manual
        };
        var area = Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
        popup.SourceInitialized += (_, _) =>
        {
            nint handle = new System.Windows.Interop.WindowInteropHelper(popup).Handle;
            Position(handle, area);
            double scale = M.VisualTreeHelper.GetDpi(popup).DpiScaleX;
            double ratio = Math.Min(1, Math.Min((area.Width - 20) / (Width * scale), (area.Height - 20) / (Height * scale)));
            if (ratio < 1) LayoutTransform = new M.ScaleTransform(ratio, ratio);
        };
        popup.Loaded += (_, _) =>
        {
            Position(new System.Windows.Interop.WindowInteropHelper(popup).Handle, area);
            if (welcome)
            {
                Choose(TrayAction.Settings);
                Options.Welcome();
            }
            else if (settings) Choose(TrayAction.Settings);
            else { Query.Focus(); Enter(); }
        };
        bool closing = false;
        popup.Closing += (_, _) => closing = true;
        popup.Deactivated += (_, _) => { if (!closing && popup.IsVisible && !SettingsShown) popup.Close(); };
        popup.ShowDialog();
        window = null;
        return result;
    }

    private void Position(nint handle, Rectangle area)
    {
        var dpi = M.VisualTreeHelper.GetDpi(this);
        int width = (int)Math.Ceiling((ActualWidth > 0 ? ActualWidth : Width) * dpi.DpiScaleX * LayoutTransform.Value.M11);
        int height = (int)Math.Ceiling((ActualHeight > 0 ? ActualHeight : Height) * dpi.DpiScaleY * LayoutTransform.Value.M22);
        SetWindowPos(handle, 0, Math.Max(area.Left, area.Right - width - 12),
            Math.Max(area.Top, area.Bottom - height - 12), 0, 0, 0x0015);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
}
