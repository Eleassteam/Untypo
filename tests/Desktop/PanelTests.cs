using Untypo.Desktop;
using W = System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using M = System.Windows.Media;

internal static class PanelTests
{
    // Opt-in: publish the tray icon briefly. Never load user preferences,
    // read external controls, register hotkeys or show a window.
    internal static int TraySmoke()
    {
        using var host = new Workbench(new Preferences());
        bool shown = false, activated = false, quiet = false;
        host.VisibleChanged += (_, _) => shown |= host.Visible;
        host.Activated += (_, _) => activated = true;
        using var timer = new System.Windows.Forms.Timer { Interval = 900 };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            quiet = host.TrayVisible && !host.Polling && !shown && !activated;
            Console.WriteLine($"Tray requested={host.TrayVisible}, polling={host.Polling}, shown={shown}, activated={activated}");
            Application.ExitThread();
        };
        host.StartTray();
        timer.Start();
        Application.Run();
        return quiet ? 0 : 1;
    }

    internal static void Run(Action<string, bool> check)
    {
        var prefs = new Preferences();
        using var host = new Workbench(prefs);
        host.StartTray(false);
        check("start hidden with no timer or visible editor", host.IsHandleCreated && !host.Visible && !host.Polling);
        check("hidden draft survives close", HiddenFields.Command(host, Keys.Escape) && !host.Visible && !host.IsDisposed);
        check("polling gated by access and visibility", !Workbench.ShouldPoll(prefs, false, false) &&
            Workbench.ShouldPoll(prefs, true, false) && Workbench.ShouldPoll(new Preferences { External = true }, false, false));
        check("pause and manual mode stop the timer", !Workbench.ShouldPoll(prefs, true, true) &&
            !Workbench.ShouldPoll(new Preferences { Automatic = false, External = true }, true, false));
        check("messenger access stays opt-in", !prefs.ChatTyping && !prefs.External);
        var telegram = new Preferences { TelegramTyping = true };
        check("standalone Telegram permission", Workbench.ShouldPoll(telegram, false, false) &&
            telegram.ChatFor("Telegram") == Messenger.Telegram && telegram.ChatFor("Discord") == null &&
            telegram.ChatFor("TelegramHelper") == null && !telegram.External && !telegram.Hotkeys);
        check("separate Discord permission", new Preferences { DiscordTyping = true }.ChatFor("Discord") == Messenger.Discord &&
            new Preferences { DiscordTyping = true }.ChatFor("Chrome") == null);
        check("general allowlist does not enable typing", new Preferences { External = true, Applications = "discord" }
            .ChatFor("Discord") == null);
        var chats = new Preferences();
        chats.EnableChats();
        var old = System.Text.Json.JsonSerializer.Deserialize<Preferences>("{\"AutoLayout\":true}");
        check("layout switching opt in even for existing settings and launcher",
            !prefs.FollowLayout && !chats.FollowLayout && old is { AutoLayout: true, FollowLayout: false });
        check("chat launcher leaves other program access off", chats.ChatTyping && !chats.External && !chats.Hotkeys &&
            chats.Model == "" && chats.Automatic);
        check("manual mode overrides chat settings", !Workbench.ShouldPoll(new Preferences { TelegramTyping = true,
            Automatic = false }, false, false) && !Workbench.ShouldPoll(chats, false, true));
        var enabled = new TrayPanel(chats, false, false);
        check("tray reflects enabled chat scope", enabled.Status.Text == "Telegram и Discord");
        check("pause overrides chat scope", new TrayPanel(chats, true, false).Status.Text == "На паузе");
        var panel = new TrayPanel(prefs, false, false);
        check("new panel starts on first command", panel.Selected == TrayAction.Clipboard);
        panel.Move(-1);
        check("up wraps to pause", panel.Selected == TrayAction.Pause);
        panel.Move(1);
        check("down wraps to first", panel.Selected == TrayAction.Clipboard);
        panel.Query.Text = "НАСТР";
        check("settings filter", panel.Selected == TrayAction.Settings);
        foreach (var term in new[] { "Telegram", "discord", "чаты", "телеграм", "дискорд" })
        {
            panel.Query.Text = term;
            panel.Choose(panel.Selected);
            check($"chat search {term} opens correct permission directly", panel.Selected == TrayAction.Settings &&
                panel.SettingsShown && panel.Options.Active == 3);
            panel.Back();
        }
        panel.Query.Text = "zzzz";
        check("no result means no command", panel.Selected == TrayAction.None);
        panel.Back();
        check("escape clears search first", panel.Query.Text == "" && panel.Selected == TrayAction.Clipboard);
        panel.Query.Text = "dictionary";
        check("english search", panel.Selected == TrayAction.Dictionary);
        panel.Choose(panel.Selected);
        check("dictionary opens editable settings", panel.SettingsShown && panel.Options.Active == 1);
        panel.Options.Snippets.Text = "/bad";
        check("malformed replacement stays in editor", panel.Options.Collect() == null && panel.Options.Active == 1);
        panel.Options.Snippets.Text = "/ok=да";
        var saved = panel.Options.Collect();
        check("collect without mutating live settings", saved?.Snippets == "/ok=да" && prefs.Snippets != saved.Snippets && !saved.External && !saved.Hotkeys);
        panel.Back();
        check("settings return to search", !panel.SettingsShown && panel.Selected == TrayAction.Dictionary);
        var paused = new TrayPanel(prefs, true, false);
        paused.Query.Text = "возобнов";
        check("paused mode offers resume", paused.Selected == TrayAction.Pause);
        var full = new Preferences
        {
            FollowLayout = true,
            TelegramTyping = true, DiscordTyping = true,
            Applications = "notepad, Telegram.exe, Discord, SampleEditorWithAnUnusuallyLongProcessName, Writer",
            External = true, Hotkeys = true, KeepDrafts = true, Automatic = false, AutoLayout = false,
            Ignored = "оригинал " + new string('м', 350), Style = new string('я', 500), Styles = "Telegram=Пиши кратко",
            Model = "example:local", Snippets = "гитхаб=GitHub\r\n/brb=be right back"
        };
        var populated = new TrayPanel(full, false, false);
        populated.Choose(TrayAction.Settings);
        Layout(populated);
        var restored = populated.Options.Collect();
        check("round trip all settings without disk or network",
            System.Text.Json.JsonSerializer.Serialize(restored) == System.Text.Json.JsonSerializer.Serialize(full));
        var tip = populated.Options.AccessHint;
        check("switch disabled without layout detection but choice retained",
            !populated.Options.Follow.IsEnabled && populated.Options.Follow.IsChecked == true);
        populated.Options.Layout.IsChecked = true;
        check("switch disabled when automatic corrections off", !populated.Options.Follow.IsEnabled);
        populated.Options.Auto.IsChecked = true;
        check("switch available for automatic layout correction", populated.Options.Follow.IsEnabled);
        populated.Options.Follow.IsChecked = false;
        check("new option independent of text correction", populated.Options.Collect() is { AutoLayout: true,
            FollowLayout: false } && full.FollowLayout);
        var instant = populated.Options.Follow;
        check("reduced motion switch settles immediately", instant.Travel.X == 0 && !instant.Travel.HasAnimatedProperties);
        check("access hint is inside the settings body",
            tip.TranslatePoint(new W.Point(0, tip.ActualHeight), populated.Options).Y <= populated.Options.ActualHeight - 63);
        populated.Options.Apps.Text = "different";
        populated.Back();
        populated.Choose(TrayAction.Settings);
        check("back discards unsaved settings", populated.Options.Apps.Text == full.Applications);
        populated.Options.SelectPage(3);
        Layout(populated);
        check("chat page has independent toggles", populated.Options.Telegram.IsChecked == true &&
            populated.Options.Discord.IsChecked == true && populated.Options.Active == 3);
        populated.Options.Discord.IsChecked = false;
        var oneChat = populated.Options.Collect();
        check("changing one app does not edit other permissions", oneChat is { TelegramTyping:true, DiscordTyping:false,
            External:true, Automatic:false } && full.DiscordTyping);
        populated.Back();
        populated.Query.Text = new string('ж', 120);
        Layout(populated);
        check("long search keeps frame and offers empty state", populated.ActualWidth == populated.Width &&
            populated.Empty.Visibility == W.Visibility.Visible && populated.Selected == TrayAction.None);
        panel.PointTo(5);
        check("reduced motion moves instantly", !panel.Track.HasAnimatedProperties);
        TestMotion(check);
        TestStartup(check);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int Style(nint window, int index);

    private static void TestStartup(Action<string,bool> check)
    {
        var badge = new StartupBadge(false);
        using (var host = badge.CreateHost())
        {
            int styles = Style(host.Handle, -20);
            check("startup host hidden during tests", (Style(host.Handle, -16) & 0x10000000) == 0);
            check("startup host layered, no activation, tool window and click-through",
                (styles & 0x080800A0) == 0x080800A0 && !badge.Focusable && !badge.IsHitTestVisible);
        }
        badge = new StartupBadge(false);
        badge.Measure(new W.Size(badge.Width, badge.Height));
        badge.Arrange(new W.Rect(0, 0, badge.Width, badge.Height));
        int finished = 0;
        var staticBadge = new StartupBadge(true);
        // Check short stages against the animation timeline. A dispatcher tick
        // can arrive after an entire stage on a busy machine.
        var clocks = badge.StartMotion();
        void At(int milliseconds)
        {
            foreach (var clock in clocks)
                clock.Controller!.SeekAlignedToLastTick(TimeSpan.FromMilliseconds(milliseconds),
                    M.Animation.TimeSeekOrigin.BeginTime);
        }
        staticBadge.Play(false, () => finished++);
        check("second launch explains existing instance", staticBadge.Status.Text == "Уже в трее");
        check("static startup does not animate", !staticBadge.Surface.HasAnimatedProperties &&
            !staticBadge.Mark.HasAnimatedProperties && !staticBadge.Tick.HasAnimatedProperties &&
            staticBadge.Surface.Opacity == 1 && staticBadge.Tick.StrokeDashOffset == 0);
        At(100);
        check("first launch draws u before tick", badge.Surface.Opacity is > 0 and < 1 &&
            badge.Mark.StrokeDashOffset is > 0 and < 17 && badge.Tick.StrokeDashOffset == 7);
        At(300);
        check("checkmark follows the curve", badge.Tick.StrokeDashOffset is > 0 and < 7);
        At(1530);
        check("exit fades and moves down", badge.Surface.Opacity is > 0 and < 1 && badge.Rise.Y > 0);
        badge.Play(true, () => finished++);
        Pump(620);
        check("startup is readable at rest", badge.Status.Opacity == 1 && badge.Surface.Opacity == 1 &&
            badge.Rise.Y == 0 && badge.Tick.StrokeDashOffset == 0 && badge.Mark.StrokeDashOffset == 0 &&
            badge.Status.ActualWidth >= badge.Status.DesiredSize.Width - 1);
        Pump(1130);
        check("both startup modes dismiss once", finished == 2 && badge.Surface.Opacity == 0);
    }

    private static void Pump(int ms)
    {
        static void Draw(object? sender, EventArgs args) { }
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        M.CompositionTarget.Rendering += Draw;
        try { Dispatcher.PushFrame(frame); }
        finally { M.CompositionTarget.Rendering -= Draw; }
    }

    private static void TestMotion(Action<string, bool> check)
    {
        var animated = new TrayPanel(new Preferences(), false, true);
        Layout(animated);
        animated.Enter();
        animated.PointTo(4);
        Pump(320);
        check("panel remains visible after entrance", animated.Surface.Opacity == 1 && animated.Rise.Y == 0);
        check("hover settles over settings", animated.Track.Y == 188);
        animated.Choose(TrayAction.Settings);
        Layout(animated);
        var transition = new RenderTargetBitmap(568, 444, 96, 96, M.PixelFormats.Pbgra32);
        transition.Render(animated);
        byte[] pixel = new byte[4];
        transition.CopyPixels(new W.Int32Rect(360, 215, 1, 1), pixel, 4, 0);
        check("outgoing command list stays graphite", pixel[1] < 65);
        Pump(55);
        check("incoming and outgoing panels overlap without blank frame", animated.Home.Opacity > 0 &&
            animated.Options.Opacity > 0 && !animated.Home.IsHitTestVisible && animated.Options.IsHitTestVisible);
        animated.Back();
        Pump(45);
        animated.Choose(TrayAction.Dictionary);
        Pump(260);
        check("fast reversals leave one interactive page", animated.SettingsShown && animated.Options.Opacity == 1 &&
            animated.Options.Active == 1 && animated.Home.Visibility == W.Visibility.Collapsed);
        animated.Options.SelectPage(3);
        Pump(60);
        check("chat tab highlight in motion", animated.Options.TabShift.X is > 130.5 and < 391.5);
        animated.Options.SelectPage(0);
        animated.Options.SelectPage(3);
        Pump(260);
        check("chat tab settles after interruption", animated.Options.TabShift.X == 391.5 &&
            animated.Options.Chats.Visibility == W.Visibility.Visible && animated.Options.Input.Visibility == W.Visibility.Collapsed);
        animated.Options.SelectPage(0);
        Layout(animated);
        var follow = animated.Options.Follow;
        var on = (W.UIElement)follow.Template.FindName("TrackOn", follow);
        var dark = (W.UIElement)follow.Template.FindName("KnobOn", follow);
        check("switch initially off", follow.Travel.X == 0 && on.Opacity == 0 && dark.Opacity == 0);
        follow.IsChecked = true;
        Pump(60);
        double at = follow.Travel.X, shade = on.Opacity;
        check("switch knob, colour and track interpolate without mouse", at is > 0 and < 14 &&
            shade is > 0 and < 1 && dark.Opacity is > 0 and < 1);
        follow.IsChecked = false;
        check("switch reversal begins from displayed state", Math.Abs(follow.Travel.X - at) < .4 &&
            Math.Abs(on.Opacity - shade) < .06);
        Pump(40);
        check("switch reverses direction", follow.Travel.X < at);
        follow.IsChecked = true;
        Pump(280);
        check("switch ends on after rapid toggle", follow.Travel.X == 14 && on.Opacity == 1 && dark.Opacity == 1);
        animated.Options.LoadValues(new Preferences(), true);
        check("cancelled changes reset without animation", follow.Travel.X == 0 && on.Opacity == 0);
        var shift = new M.TranslateTransform();
        Motion.Slide(shift, 100, true, 240);
        Pump(65);
        double midway = shift.X;
        check($"motion advances on WPF clock ({midway:F2})", midway is > 0 and < 100);
        Motion.Slide(shift, 0, true, 150);
        check("reversing starts from displayed position", Math.Abs(shift.X - midway) < 1);
        Pump(220);
        check("interrupted animation settles", shift.X == 0);
        Motion.Slide(shift, 132, true, 160);
        Motion.Slide(shift, 20, false, 0);
        Pump(180);
        check("no stale animation after immediate keyboard change", shift.X == 20);
    }

    private static void Layout(TrayPanel panel)
    {
        panel.Measure(new W.Size(panel.Width, panel.Height));
        panel.Arrange(new W.Rect(0, 0, panel.Width, panel.Height));
        panel.UpdateLayout();
    }

    internal static void Render(string folder)
    {
        Directory.CreateDirectory(folder);
        var preview = new Preferences();
        preview.EnableChats();
        var panel = new TrayPanel(preview, false, false);
        void Save(string name)
        {
            Layout(panel);
            var frame = new RenderTargetBitmap((int)panel.Width * 2, (int)panel.Height * 2, 192, 192,
                System.Windows.Media.PixelFormats.Pbgra32);
            frame.Render(panel);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(frame));
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            encoder.Save(file);
        }
        Save("menu");
        panel.Query.Text = "настр";
        Save("search");
        panel.Query.Clear();
        panel.Choose(TrayAction.Settings);
        Save("input");
        panel.Options.SelectPage(1);
        Save("dictionary");
        panel.Options.SelectPage(2);
        Save("writing");
        panel.Options.SelectPage(3);
        Save("chats");
        using var editor = new Workbench(new Preferences());
        using var capsule = new Capsule(new Untypo.Writing.Writer(""), new Untypo.Rules.CorrectionEngine(),
            "превет  @teh\r\n**ghbdtn** /спс в 15:40", null, Untypo.Writing.ActionKind.Chat);
        static void Prepare(Control control)
        {
            _ = control.Handle;
            foreach (Control child in control.Controls) Prepare(child);
            control.PerformLayout();
        }
        foreach (Form form in new Form[] { editor, capsule })
        {
            form.Font = new Font("Segoe UI", 10);
            Prepare(form);
            using var surface = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(surface, new Rectangle(Point.Empty, surface.Size));
            surface.Save(Path.Combine(folder, form == editor ? "draft.png" : "chat.png"));
        }
        Record(folder);
        RecordStartup(folder);
    }

    private static void RecordStartup(string folder)
    {
        var badge = new StartupBadge(false);
        var scene = new W.Controls.Grid
        {
            Width = 276, Height = 134, Background = new M.SolidColorBrush(M.Color.FromRgb(35, 35, 37)),
            Children = { badge }
        };
        badge.Margin = new W.Thickness(0, 10, 0, 0);
        scene.Measure(new W.Size(scene.Width, scene.Height));
        scene.Arrange(new W.Rect(0, 0, scene.Width, scene.Height));
        var frames = new List<(BitmapSource Image, int Delay)>();
        static void KeepClock(object? sender, EventArgs e) { }
        M.CompositionTarget.Rendering += KeepClock;
        Pump(55);
        badge.Play(true, () => { });
        var time = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            long previous = time.ElapsedMilliseconds;
            var image = new RenderTargetBitmap((int)scene.Width * 2, (int)scene.Height * 2, 192, 192, M.PixelFormats.Pbgra32);
            image.Render(scene);
            image.Freeze();
            bool still = previous is >= 550 and < 1380;
            Pump(still ? 1380 - (int)previous : Math.Max(1, 18 - (int)(time.ElapsedMilliseconds - previous)));
            frames.Add((image, Math.Max(2, (int)Math.Round((time.ElapsedMilliseconds - previous) / 10.0))));
        } while (time.ElapsedMilliseconds < 1650);
        M.CompositionTarget.Rendering -= KeepClock;
        frames[^1] = (frames[^1].Image, 58);
        SaveGif(Path.Combine(folder, "startup.gif"), frames);
    }

    // Render real controls against the WPF animation clock, with no display,
    // user settings, clipboard, model, foreground input or tray registration.
    private static void Record(string folder)
    {
        var preview = new Preferences();
        preview.EnableChats();
        var panel = new TrayPanel(preview, false, true);
        var frames = new List<(BitmapSource Image, int Delay)>();
        void Capture(int delay)
        {
            Layout(panel);
            var image = new RenderTargetBitmap((int)panel.Width, (int)panel.Height, 96, 96, M.PixelFormats.Pbgra32);
            image.Render(panel);
            image.Freeze();
            frames.Add((image, delay));
        }
        void Step(Action change, int pause)
        {
            change();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 210)
            {
                long start = watch.ElapsedMilliseconds;
                Capture(2);
                Pump(Math.Max(1, 16 - (int)(watch.ElapsedMilliseconds - start)));
                int delay = Math.Max(2, (int)Math.Round((watch.ElapsedMilliseconds - start) / 10.0));
                frames[^1] = (frames[^1].Image, delay);
            }
            Capture(pause);
        }
        Capture(1);
        frames.Clear();
        static void KeepClock(object? sender, EventArgs e) { }
        M.CompositionTarget.Rendering += KeepClock;
        Pump(60);
        Step(panel.Enter, 65);
        Step(() => panel.PointTo(4), 32);
        Step(() => panel.Choose(TrayAction.Settings), 80);
        Step(() => panel.Options.Follow.IsChecked = true, 85);
        Step(() => panel.Options.Follow.IsChecked = false, 55);
        Step(() => panel.Options.SelectPage(3), 130);
        Step(panel.Back, 42);
        Step(() => panel.PointTo(0), 58);
        M.CompositionTarget.Rendering -= KeepClock;
        SaveGif(Path.Combine(folder, "panel.gif"), frames);
    }

    private static void SaveGif(string path, List<(BitmapSource Image, int Delay)> frames)
    {
        var palette = new BitmapPalette(Enumerable.Range(0, 256).Select(i =>
            M.Color.FromRgb((byte)i, (byte)i, (byte)Math.Min(255, i + (i == 0 ? 0 : 2)))).ToArray());
        // WIC does not preserve per-frame timing when encoding a multi-frame GIF.
        // Keep its indexed image blocks, adding explicit timing and looping.
        using var output = File.Create(path);
        foreach (var (image, delay) in frames)
        {
            var gif = new GifBitmapEncoder();
            int width = image.PixelWidth, height = image.PixelHeight;
            var data = new byte[width * height * 4];
            image.CopyPixels(data, width * 4, 0);
            for (int i = 0; i < width * height; i++) data[i] = data[i * 4 + 1];
            var pixels = BitmapSource.Create(width, height, 96, 96, M.PixelFormats.Indexed8, palette, data, width);
            gif.Frames.Add(BitmapFrame.Create(pixels));
            using var stream = new MemoryStream();
            gif.Save(stream);
            var bytes = stream.ToArray();
            if (bytes[13] != 0x2C || (bytes[10] & 0x80) != 0 || bytes[^1] != 0x3B)
                throw new InvalidDataException("Expected a GIF image with its own palette");
            if (output.Position == 0)
            {
                output.Write(bytes, 0, 13);
                output.Write([0x21, 0xFF, 11]);
                output.Write("NETSCAPE2.0"u8);
                output.Write([3, 1, 0, 0, 0]);
            }
            output.Write([0x21, 0xF9, 4, 4, (byte)delay, (byte)(delay >> 8), 0, 0]);
            output.Write(bytes, 13, bytes.Length - 14);
        }
        output.WriteByte(0x3B);
        Console.WriteLine($"Rendered {frames.Count} WPF frames");
    }
}
