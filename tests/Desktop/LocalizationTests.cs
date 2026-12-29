using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Untypo.Desktop;
using Untypo.Localization;
using Untypo.Rules;
using Untypo.Writing;
using W = System.Windows;
using C = System.Windows.Controls;

internal static class LocalizationTests
{
    private static Action<string, bool> check = null!;
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en");
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru");
    private static readonly Regex Cyrillic = new(@"[А-Яа-яЁё]");

    public static void Run(Action<string, bool> checkFn)
    {
        check = checkFn;
        try { Application.SetDefaultFont(new Font("Segoe UI", 10F)); } catch (InvalidOperationException) { }
        string original = Loc.Language;
        try
        {
            ResourceParity();
            DetectionAndFallback();
            PersistenceAndWiring();
            PanelLanguageSelectorAndLiveSwitch();
            AllSurfacesSwitchLiveAndUntranslatedCheck();
            LayoutFitsInBothLanguages();
        }
        finally
        {
            Loc.SetLanguage(original);
            Loc.SetLanguage("ru");
        }
    }

    private static void ResourceParity()
    {
        var en = Loc.Entries(En).ToDictionary(k => k.Key, v => v.Value);
        var ru = Loc.Entries(Ru).ToDictionary(k => k.Key, v => v.Value);
        check($"resource keys exist for EN and RU ({en.Count} keys)", en.Count >= 200 && ru.Count == en.Count && en.Keys.All(ru.ContainsKey));

        bool placeholdersMatch = en.All(kv =>
        {
            var a = Regex.Matches(kv.Value, @"\{(\d+)\}").Select(m => m.Groups[1].Value).OrderBy(x => x);
            var b = Regex.Matches(ru[kv.Key], @"\{(\d+)\}").Select(m => m.Groups[1].Value).OrderBy(x => x);
            return a.SequenceEqual(b);
        });
        check("format placeholders match between EN and RU", placeholdersMatch);
        check("no empty strings in EN or RU resources", en.Values.All(v => !string.IsNullOrWhiteSpace(v)) && ru.Values.All(v => !string.IsNullOrWhiteSpace(v)));
        check("English resources contain no Cyrillic", en.Values.All(v => !Cyrillic.IsMatch(v)));
        check("every EN key resolves non-key text via Loc.T",
            en.Keys.All(k => { Loc.SetLanguage("en"); return Loc.T(k) != k; }));
    }

    private static void DetectionAndFallback()
    {
        check("Russian Windows locales resolve to RU",
            Loc.ResolveCulture(new CultureInfo("ru-RU")) == "ru" && Loc.ResolveCulture(new CultureInfo("ru-BY")) == "ru");
        check("English Windows locales resolve to EN",
            Loc.ResolveCulture(new CultureInfo("en-US")) == "en" && Loc.ResolveCulture(new CultureInfo("en-GB")) == "en");
        bool unsupportedToEn = new[] { "de-DE", "fr-FR", "es-ES", "ja-JP", "zh-CN", "ko-KR", "uk-UA", "pl-PL", "pt-BR", "tr-TR" }
            .All(tag => Loc.ResolveCulture(new CultureInfo(tag)) == "en");
        check("unsupported Windows UI languages fall back to English", unsupportedToEn && Loc.ResolveCulture(null) == "en");

        check("Windows UI language detection matches CurrentUICulture on this machine",
            Loc.DetectWindowsLanguage() == Loc.ResolveCulture(CultureInfo.CurrentUICulture));
        check("auto preference follows Windows language and explicit preferences override it",
            Loc.Resolve("") == Loc.DetectWindowsLanguage() && Loc.Resolve("auto") == Loc.DetectWindowsLanguage() &&
            Loc.Resolve("ru-RU") == "ru" && Loc.Resolve("en-US") == "en" && Loc.Resolve("de-DE") == "en" &&
            Loc.Resolve("not-a-culture") == "en" && Loc.Resolve(null) == Loc.DetectWindowsLanguage());
        check("missing resource keys degrade safely instead of throwing", Loc.T("__no_such_key__") == "__no_such_key__");
        check("extension seam exposes language list and native names without code changes",
            Loc.SupportedLanguages.Count >= 2 && Loc.SupportedLanguages.Contains("ru") && Loc.SupportedLanguages.Contains("en") &&
            Loc.NativeName("ru") == "Русский" && Loc.NativeName("en") == "English");
    }

    private static void PersistenceAndWiring()
    {
        var legacy = JsonSerializer.Deserialize<Preferences>("{\"Automatic\":false,\"Model\":\"local:1\"}")!;
        check("settings saved before localization default to Windows auto language",
            legacy.Language == "" && legacy.Automatic == false);

        bool roundTrip = true;
        foreach (var lang in new[] { "", "ru", "en" })
        {
            var prefs = new Preferences { Language = lang, Automatic = true };
            var copy = JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(prefs))!;
            if (copy.Language != lang) roundTrip = false;
        }
        check("explicit language choice survives JSON save/load", roundTrip);

        // Resolve wiring in Program.cs without touching the user's settings.json on disk.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? root = null;
        while (dir != null) { if (Directory.Exists(Path.Combine(dir.FullName, "src/Desktop"))) { root = dir.FullName; break; } dir = dir.Parent; }
        string programText = File.ReadAllText(Path.Combine(root!, "src/Desktop/Program.cs"));
        check("startup initializes localization from saved Preferences.Language before creating windows",
            programText.Contains("Loc.Initialize(settings.Language)") && programText.IndexOf("Loc.Initialize(settings.Language)", StringComparison.Ordinal) < programText.IndexOf("new Workbench(settings", StringComparison.Ordinal));
    }

    private static void PanelLanguageSelectorAndLiveSwitch()
    {
        Loc.SetLanguage("en");
        var prefs = new Preferences { Language = "en", Model = "" };
        var panel = new TrayPanel(prefs, false, false);
        Layout(panel);
        check("command palette opens in saved English with English status",
            panel.Status.Text == Loc.T("StatusDraftOnly") && Loc.T("CmdSettings") == "Settings");

        panel.Choose(TrayAction.Settings);
        Layout(panel);
        check("language selector is preselected with saved language",
            panel.Options.SelectedLanguageCode() == "en" && panel.Options.LanguageBox.Items.Count == 1 + Loc.SupportedLanguages.Count);

        // Switch to Russian live through the actual selector control, no restart.
        panel.Options.LanguageBox.SelectedValue = "ru";
        Layout(panel);
        string tabText = panel.Options.InputTab.Content?.ToString() ?? "";
        check("selecting Russian switches settings labels immediately without restart",
            Loc.Language == "ru" && tabText == "Ввод" && panel.Options.Collect()!.Language == "ru" &&
            ItemName(panel.Options.LanguageBox.Items[1]) == "Русский");

        // Switch back to English live.
        panel.Options.LanguageBox.SelectedValue = "en";
        Layout(panel);
        check("selecting English switches settings labels back immediately without restart",
            Loc.Language == "en" && Equals(panel.Options.InputTab.Content, "Input") && panel.Options.Collect()!.Language == "en" &&
            ItemName(panel.Options.LanguageBox.Items[0]) == "Windows default");

        // Back (Cancel) discards unsaved language preview and restores persisted language ("en").
        panel.Options.LanguageBox.SelectedValue = "ru";
        check("unsaved Russian preview is active before cancel", Loc.Language == "ru");
        panel.Back();
        panel.Choose(TrayAction.Settings);
        Layout(panel);
        check("cancel/back restores previously saved language without saving Russian",
            Loc.Language == "en" && prefs.Language == "en" && panel.Options.LanguageBox.SelectedValue is string s && s == "en");

        // Escape/back from TrayPanel (not only the button) also reverts preview.
        panel.Options.LanguageBox.SelectedValue = "ru";
        panel.Back();
        check("panel-level back also reverts language preview", Loc.Language == "en");

        // Auto option stores empty string and follows Windows language.
        panel.Choose(TrayAction.Settings);
        panel.Options.LanguageBox.SelectedValue = "";
        check("selecting Windows default stores auto preference and applies Windows language",
            panel.Options.Collect()!.Language == "" && Loc.Language == Loc.DetectWindowsLanguage());
        panel.Back();

        // Model "Rules only" label updates on language switch too.
        Loc.SetLanguage("en");
        var p2 = new TrayPanel(new Preferences { Language = "ru", Model = "" }, false, false);
        p2.Choose(TrayAction.Settings);
        p2.Options.SelectPage(2);
        p2.Options.LanguageBox.SelectedValue = "en";
        check("model dropdown label 'Rules only' updates when switching from RU to EN",
            p2.Options.Model.Text == Loc.T("RulesOnly") && p2.Options.Model.Text == "Rules only");
        p2.Options.LanguageBox.SelectedValue = "ru";
        check("model dropdown label 'Только правила' updates when switching back to RU",
            p2.Options.Model.Text == "Только правила" && p2.Options.Collect()!.Model == "");
        Loc.SetLanguage("ru");
    }

    private static void AllSurfacesSwitchLiveAndUntranslatedCheck()
    {
        // WinForms Workbench: one instance switched RU -> EN -> RU -> EN, never recreated.
        Loc.SetLanguage("ru");
        using var workbench = new Workbench(new Preferences(), false);
        workbench.PerformLayout();
        string ruTitle = workbench.Text;
        Loc.SetLanguage("en");
        workbench.PerformLayout();
        string enTitle = workbench.Text;
        bool enClean = NoCyrillicWinForms(workbench);
        Loc.SetLanguage("ru");
        workbench.PerformLayout();
        string ruTitleBack = workbench.Text;
        Loc.SetLanguage("en");
        workbench.PerformLayout();
        check("Workbench title and all controls switch live without restart and are fully English",
            ruTitle == "untypo  /  Черновик" && enTitle == "untypo  /  Draft" && ruTitleBack == ruTitle &&
            enClean && DraftBox(workbench).PlaceholderText.Contains("ghbdtn"));

        // Capsule: one instance switched live; context menu, placeholders, run labels all localized.
        Loc.SetLanguage("en");
        using var capsule = new Capsule(new Writer(""), new CorrectionEngine(), "", null);
        CapsuleLayout(capsule);
        bool capEnClean = NoCyrillicWinForms(capsule) && MenuNoCyrillic(capsule);
        string capEnTitle = capsule.Text;
        Loc.SetLanguage("ru");
        CapsuleLayout(capsule);
        bool capRuOk = capsule.Text == "untypo  /  Капсула";
        Loc.SetLanguage("en");
        CapsuleLayout(capsule);
        check("Capsule switches live RU/EN with translated menus, buttons and placeholders",
            capEnClean && capEnTitle == "untypo  /  Capsule" && capRuOk && NoCyrillicWinForms(capsule));

        // MemoryWindow: live switch.
        Loc.SetLanguage("en");
        var book = new Scratchbook(30);
        book.Remember("First pocket fragment");
        using var mem = new MemoryWindow(book, false);
        PrepareWinForms(mem);
        string memEnTitle = mem.Text;
        bool memClean = NoCyrillicWinForms(mem);
        Loc.SetLanguage("ru");
        mem.PerformLayout();
        check("Memory window switches live and has no untranslated labels in EN",
            memClean && memEnTitle == "untypo  /  Pockets" && mem.Text == "untypo  /  Карманы");

        // WPF TrayPanel commands and tabs in EN: scan every TextBlock, button content, tooltip, automation name, cue.
        Loc.SetLanguage("en");
        var panel = new TrayPanel(new Preferences { Language = "en", Model = "" }, false, false);
        Layout(panel);
        var issues = new List<string>();
        CollectCyrillicWpf(panel, issues);
        // Switch language via Loc.SetLanguage live and inspect all 4 pages.
        panel.Choose(TrayAction.Settings);
        for (int page = 0; page < 5; page++)
        {
            panel.Options.SelectPage(page);
            Layout(panel);
            CollectCyrillicWpf(panel, issues);
        }
        panel.Options.SelectPage(1);
        Layout(panel);
        // Search in English finds settings command; Russian-only UI label absent.
        panel.Back();
        panel.Query.Text = "settings";
        Layout(panel);
        CollectCyrillicWpf(panel, issues);
        int found = panel.Commands.Items.Count;
        panel.Query.Text = "zzz-not-found";
        Layout(panel);
        check("command search works in English (finds 'settings' exactly)", found == 1);
        check("no Cyrillic labels, buttons, menus, tooltips or notices anywhere in English UI (excluding user-editable TextBox content)",
            issues.Count == 0);
        if (issues.Count > 0 && !issues.All(i => i.StartsWith("ALLOWED:")))
            throw new Exception("Untranslated EN items: " + string.Join(" | ", issues.Take(8)));
        Loc.SetLanguage("ru");
    }

    private static void LayoutFitsInBothLanguages()
    {
        foreach (var lang in new[] { "en", "ru" })
        {
            Loc.SetLanguage(lang);
            // WPF panel geometry on every page.
            var panel = new TrayPanel(new Preferences { Language = lang }, false, false);
            panel.Choose(TrayAction.Settings);
            for (int page = 0; page < 5; page++)
            {
                panel.Options.SelectPage(page);
                Layout(panel);
                var o = panel.Options;
                if (page == 3)
                {
                    double bottom = o.ScopeHint.TranslatePoint(new W.Point(0, o.ScopeHint.ActualHeight), o).Y;
                    check($"{lang} application warning fits above Save", bottom <= o.ActualHeight - 63);
                }
                double hintBottom = o.AccessHint.TranslatePoint(new W.Point(0, o.AccessHint.ActualHeight), o).Y;
                check($"{lang.ToUpper()} settings page {page}: access hint stays inside settings body",
                    hintBottom <= o.ActualHeight - 63 + 0.5);

                var box = o.LanguageBox;
                double boxLeft = box.TranslatePoint(new W.Point(0, 0), o).X;
                double boxRight = boxLeft + box.ActualWidth;
                double headLeft = o.SettingsHeading.TranslatePoint(new W.Point(0, 0), o).X;
                double headRight = headLeft + MeasureWpf(o.SettingsHeading.Text, o.SettingsHeading.FontFamily, o.SettingsHeading.FontSize, o.SettingsHeading.FontWeight);
                double brandLeft = o.BrandMark.TranslatePoint(new W.Point(0, 0), o).X;
                double boxTop = box.TranslatePoint(new W.Point(0, 0), o).Y;
                double boxBottom = boxTop + box.ActualHeight;
                check($"{lang.ToUpper()} settings page {page}: language dropdown fits header without overlap",
                    box.ActualWidth > 100 && box.ActualHeight >= 24 && boxLeft >= headRight + 8 && boxRight <= brandLeft - 4 &&
                    boxTop >= 0 && boxBottom <= o.ActualHeight - 63);
            }
            panel.Options.Detail("about");
            Layout(panel);
            var support = panel.Options.SupportButton;
            var corner = support.TranslatePoint(new W.Point(support.ActualWidth, support.ActualHeight), panel.Options);
            check($"{lang} support button is labeled and fits above the settings footer",
                support.ActualHeight >= 28 && support.Focusable &&
                AutomationProperties.GetName(support) == Loc.T("SupportAction") &&
                corner.X <= panel.Options.ActualWidth && corner.Y <= panel.Options.ActualHeight - 63);
            check($"{lang} return from support to tools",panel.Options.BackDetail());
            // Tab label widths fit each tab button cleanly (no clipping).
            C.RadioButton[] tabBtns = { o_InputTab(panel), panel.Options.WordsTab, panel.Options.WritingTab, panel.Options.ChatsTab, panel.Options.ToolsTab };
            bool tabsFit = true;
            for (int i = 0; i < tabBtns.Length; i++)
            {
                double w = MeasureWpf((string)tabBtns[i].Content, tabBtns[i].FontFamily, tabBtns[i].FontSize, tabBtns[i].FontWeight);
                if (w > tabBtns[i].ActualWidth - 18) tabsFit = false;
            }
            check($"{lang.ToUpper()} all tab labels fit inside tab buttons without clipping", tabsFit);

            // WinForms Workbench, Capsule, MemoryWindow geometry at default size.
            using var wb = new Workbench(new Preferences());
            wb.Font = new Font("Segoe UI", 10F);
            PrepareWinForms(wb);
            var input = DraftBox(wb);
            var previousSize = wb.ClientSize;
            input.Text = "редита, ghbdtn. " + new string('ю', 320);
            input.Select(0, 6);
            foreach (int width in new[] { wb.MinimumSize.Width, 790, 1150 })
            {
                wb.Width = width;
                wb.PerformLayout();
                var buttons = AllWin(wb).OfType<Button>().ToArray();
                check($"{lang} draft width {width}: keep selection and enough space to write",
                    input.SelectedText == "редита" && input.Height > wb.ClientSize.Height * 0.54);
                check($"{lang} draft width {width}: named, separate, reachable controls",
                    buttons.Length >= 8 && buttons.All(b => b.TabStop && b.Height >= 28 &&
                        (!string.IsNullOrEmpty(b.AccessibleName) || !string.IsNullOrEmpty(b.Text)) &&
                        b.Parent!.ClientRectangle.Contains(b.Bounds) &&
                        !buttons.Any(other => b != other && b.Parent == other.Parent && b.Bounds.IntersectsWith(other.Bounds))));
            }
            wb.ClientSize = previousSize;
            void ClickTool(string name)
            {
                var button = wb.Controls.Find(name, false).Single();
                typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic)!.Invoke(button, [EventArgs.Empty]);
            }
            input.Text = "редита ghbdtn";
            input.Select(7, 6);
            ClickTool("Fix");
            check($"{lang} draft fixes selection and leaves the rest in place", input.Text == "редита привет");
            ClickTool("Undo");
            check($"{lang} draft recovers original selection via undo", input.Text == "редита ghbdtn");
            ClickTool("Pause");
            check($"{lang} pause exposes resume", wb.Controls["Pause"]!.AccessibleName == Loc.T("ResumeButton"));
            ClickTool("Pause");
            check($"{lang} resume preserves text", wb.Controls["Pause"]!.AccessibleName == Loc.T("PauseButton") && input.Text == "редита ghbdtn");
            check($"{lang.ToUpper()} Workbench buttons and labels fit within client width without clipping (EN also single-row)",
                WinFormsRowsFit(wb, wb.ClientSize.Width - 28) && WinFormsLabelsFit(wb, wb.ClientSize.Width - 28) && (lang == "ru" || WinFormsTopRowsSingleLine(wb)));
            Loc.SetLanguage(lang); // ensure unchanged

            using var cap = new Capsule(new Writer(""), new CorrectionEngine(), "Sample draft text", null);
            cap.Font = new Font("Segoe UI", 10F);
            CapsuleLayout(cap);
            check($"{lang.ToUpper()} Capsule buttons and labels fit within client width without clipping",
                WinFormsRowsFit(cap, cap.ClientSize.Width - 28) && WinFormsLabelsFit(cap, cap.ClientSize.Width - 28));

            var bk = new Scratchbook(30);
            bk.Remember("Sample fragment one");
            using var mw = new MemoryWindow(bk, true);
            mw.Font = new Font("Segoe UI", 10F);
            PrepareWinForms(mw);
            check($"{lang.ToUpper()} MemoryWindow buttons and labels fit within client width without clipping",
                WinFormsRowsFit(mw, mw.ClientSize.Width - 28) && WinFormsLabelsFit(mw, mw.ClientSize.Width - 28));
        }
        Loc.SetLanguage("ru");
    }

    private static C.RadioButton o_InputTab(TrayPanel panel) => panel.Options.InputTab;
    private static string? ItemName(object item) => item?.GetType().GetProperty("Name")?.GetValue(item) as string;
    private static TextBox DraftBox(Workbench wb) => AllWin(wb).OfType<TextBox>().First(t => t.Name == "Draft");

    private static double MeasureWpf(string text, System.Windows.Media.FontFamily family, double size, System.Windows.FontWeight weight) =>
        new System.Windows.Media.FormattedText(text, CultureInfo.CurrentCulture, W.FlowDirection.LeftToRight,
            new Typeface(family, System.Windows.FontStyles.Normal, weight, System.Windows.FontStretches.Normal), size, System.Windows.Media.Brushes.Black,
            1.0).WidthIncludingTrailingWhitespace;

    private static void CapsuleLayout(Capsule cap) => PrepareWinForms(cap);

    private static void PrepareWinForms(Control c)
    {
        _ = c.Handle;
        foreach (Control child in c.Controls) PrepareWinForms(child);
        c.PerformLayout();
    }

    private static IEnumerable<Control> AllWin(Control root)
    {
        yield return root;
        foreach (Control child in root.Controls)
            foreach (var d in AllWin(child)) yield return d;
    }

    private static bool NoCyrillicWinForms(Control root) =>
        AllWin(root).All(c =>
        {
            string text = c is TextBox ? "" : (c.Text ?? ""); // user-editable content excluded; placeholder checked below
            bool okText = !Cyrillic.IsMatch(text) && !Cyrillic.IsMatch(c.AccessibleName ?? "");
            bool okPh = c is not TextBox tb || string.IsNullOrEmpty(tb.PlaceholderText) || !Cyrillic.IsMatch(tb.PlaceholderText);
            return okText && okPh;
        }) && AllContextMenusClean(root);

    private static bool AllContextMenusClean(Control root)
    {
        foreach (var c in AllWin(root))
        {
            if (c.ContextMenuStrip != null)
                foreach (ToolStripItem item in c.ContextMenuStrip.Items)
                    if (Cyrillic.IsMatch(item.Text ?? "")) return false;
        }
        return true;
    }

    private static bool MenuNoCyrillic(Capsule cap) =>
        AllWin(cap).OfType<Button>().Where(b => b.ContextMenuStrip != null).SelectMany(b => b.ContextMenuStrip!.Items.Cast<ToolStripItem>())
            .All(i => !Cyrillic.IsMatch(i.Text ?? ""));

    private static bool WinFormsRowsFit(Control root, int availableWidth)
    {
        foreach (var row in AllWin(root).OfType<FlowLayoutPanel>())
        {
            foreach (Control child in row.Controls)
                if (child.Right > row.ClientSize.Width + 2) return false;
            if (row.Parent != null && row.Width > availableWidth + 60) return false;
        }
        return true;
    }

    private static bool WinFormsTopRowsSingleLine(Control root) =>
        AllWin(root).OfType<FlowLayoutPanel>().Where(p => p.Controls.OfType<Button>().Count() >= 5)
            .All(row => row.Controls.Cast<Control>().Select(c => c.Top).Distinct().Count() == 1);

    private static bool WinFormsLabelsFit(Control root, int availableWidth)
    {
        foreach (var lbl in AllWin(root).OfType<Label>())
        {
            if (string.IsNullOrEmpty(lbl.Text) || lbl.Width < 20) continue;
            var size = TextRenderer.MeasureText(lbl.Text, lbl.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            if (size.Width > lbl.ClientSize.Width + 4 && size.Width > availableWidth) return false;
        }
        return true;
    }

    private static void Layout(TrayPanel panel)
    {
        panel.Measure(new W.Size(panel.Width, panel.Height));
        panel.Arrange(new W.Rect(0, 0, panel.Width, panel.Height));
        panel.UpdateLayout();
    }

    private static IEnumerable<W.FrameworkElement> Walk(W.DependencyObject root)
    {
        if (root is W.FrameworkElement fe) yield return fe;
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
            foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static IEnumerable<C.TextBlock> FindTextBlocks(W.DependencyObject root) =>
        Walk(root).OfType<C.TextBlock>();

    private static void CollectCyrillicWpf(W.DependencyObject root, List<string> issues)
    {
        foreach (var fe in Walk(root))
        {
            if (fe.Visibility != W.Visibility.Visible) continue;
            string? name = AutomationProperties.GetName(fe);
            if (!string.IsNullOrEmpty(name) && Cyrillic.IsMatch(name)) issues.Add($"AutomationName: {name}");
            string? tip = fe.ToolTip?.ToString();
            if (fe.ToolTip != null && !string.IsNullOrEmpty(tip) && Cyrillic.IsMatch(tip)) issues.Add($"ToolTip: {tip}");
            if (fe is C.TextBox or C.PasswordBox) continue; // user-editable content; placeholders checked via Cue
            if (fe is C.TextBlock tb && !string.IsNullOrEmpty(tb.Text) && Cyrillic.IsMatch(tb.Text)) issues.Add($"TextBlock: {tb.Text}");
            if (fe is C.ContentControl cc && fe is not C.ListBoxItem && cc.Content is string s && !string.IsNullOrEmpty(s) && Cyrillic.IsMatch(s))
                issues.Add($"Content: {s}");
        }
    }

    // ---------------- Real screenshot rendering for GitHub ----------------

    public static void RenderBoth(string rootFolder)
    {
        try { Application.SetDefaultFont(new Font("Segoe UI", 10F)); } catch (InvalidOperationException) { }
        foreach (var lang in new[] { "en", "ru" })
        {
            string dir = Path.Combine(rootFolder, lang);
            Directory.CreateDirectory(dir);
            string suffix = lang == "en" ? "-en" : "-ru";
            Loc.SetLanguage(lang);

            var prefs = new Preferences { Language = lang, Model = "" };
            prefs.EnableChats();
            var panel = new TrayPanel(prefs, false, false);
            SaveWpf(panel, Path.Combine(dir, "menu" + suffix + ".png"));
            panel.Query.Text = lang == "en" ? "settings" : "настройки";
            Layout(panel);
            SaveWpf(panel, Path.Combine(dir, "search" + suffix + ".png"));
            panel.Query.Clear();
            panel.Choose(TrayAction.Settings);
            panel.Options.LanguageBox.SelectedValue = lang; // show selected language explicitly in the dropdown
            Layout(panel);
            SaveWpf(panel, Path.Combine(dir, "settings-input" + suffix + ".png"));
            panel.Options.SelectPage(1);
            Layout(panel);
            SaveWpf(panel, Path.Combine(dir, "settings-dictionary" + suffix + ".png"));
            panel.Options.SelectPage(2);
            Layout(panel);
            SaveWpf(panel, Path.Combine(dir, "settings-writing" + suffix + ".png"));
            panel.Options.SelectPage(3);
            Layout(panel);
            SaveWpf(panel, Path.Combine(dir, "settings-chats" + suffix + ".png"));
            panel.Options.SelectPage(4);
            Layout(panel);
            SaveWpf(panel, Path.Combine(dir, "settings-tools" + suffix + ".png"));
            panel.Options.LoadValues(new Preferences { Language = lang },false);
            panel.Options.SelectPage(4);
            foreach(var page in new[]{"data","report","about","grammar"})
            {
                panel.Options.Detail(page);
                Layout(panel);
                SaveWpf(panel,Path.Combine(dir,page+suffix+".png"));
            }
            panel.Options.Welcome();
            Layout(panel);
            SaveWpf(panel, Path.Combine(dir, "welcome" + suffix + ".png"));

            // Startup badge rendered on the real surface background.
            var badge = new StartupBadge(false);
            Loc.SetLanguage(lang);
            var scene = new W.Controls.Grid { Width = 276, Height = 134, Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(35, 35, 37)), Children = { badge } };
            badge.Margin = new W.Thickness(0, 10, 0, 0);
            scene.Measure(new W.Size(276, 134));
            scene.Arrange(new W.Rect(0, 0, 276, 134));
            scene.UpdateLayout();
            SaveElement(scene, 276, 134, Path.Combine(dir, "badge" + suffix + ".png"));

            using var editor = new Workbench(new Preferences { Language = lang });
            using var capsule = new Capsule(new Writer(""), new CorrectionEngine(), "", null);
            Loc.SetLanguage(lang);
            string draftInput = lang == "en" ? "Teh meeting is schedueled for Monday at 15:00. Let's review the quarterly plan together." :
                "Севодня мы обсудим план на неделю. Давайте проверим важные пункты перед встречей.";
            string fixedDraft = new CorrectionEngine().Correct(draftInput);
            string capSource = lang == "en" ? "Teh meeting starts at 15:00 on Monday. Please review the budget and teh timeline." :
                "Севодня обсудим смету проекта и сроки. @teh";

            DraftBox(editor).Text = fixedDraft;
            DraftBox(editor).SelectionStart = 0;
            foreach (Control c in AllWin(capsule))
                if (c is TextBox sb && c.Name == "Source") { sb.Text = capSource; sb.SelectionStart = 0; }
            foreach (Control c in AllWin(capsule))
                if (c is TextBox rb && c.Name == "Result") { rb.Text = new CorrectionEngine().Correct(capSource); rb.SelectionStart = 0; }
            foreach (Form form in new Form[] { editor, capsule })
            {
                PrepareWinForms(form);
                form.Font = new Font("Segoe UI", 10);
                PrepareWinForms(form);
                string file = Path.Combine(dir, (form == editor ? "draft" : "capsule") + suffix + ".png");
                using var bmp = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
                bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }

            var area = DraftBox(editor);
            foreach (bool worst in new[] {false,true})
            {
                editor.Width = worst ? editor.MinimumSize.Width : 790;
                string sentence = lang == "ru" ? "Я думаю что " : "She are ";
                area.Text = lang == "ru" ? "Привет! Как тебе новая версия?\r\n\r\n" + sentence :
                    "How did the interview go?\r\n\r\n" + sentence;
                area.SelectionStart = area.TextLength;
                editor.UpdateHints(NativeField.Read(area.Handle)!,false);
                if (worst)
                {
                    area.Text = string.Join("\r\n", Enumerable.Repeat("Aleksandra Wiśniewska-Kowalczyk · редактор документа", 9)) +
                        "\r\nПроверяем в узком окне согласование глагола. Она пришёл домой.";
                    editor.StartReview([new(new(area.Text.LastIndexOf("Она", StringComparison.Ordinal),
                        "Она пришёл","Она пришла"), "Согласование сказуемого с подлежащим в прошедшем времени")]);
                }
                var overlay = editor.Controls["Hint"]!;
                if (editor.Controls.GetChildIndex(overlay) != 0 || string.IsNullOrEmpty(overlay.Text))
                    throw new InvalidOperationException("Missing foreground card");
                // DrawToBitmap paints overlapping WinForms children in reverse z order.
                overlay.SendToBack();
                using var demo = new Bitmap(editor.Width, editor.Height);
                editor.DrawToBitmap(demo,new Rectangle(Point.Empty,demo.Size));
                overlay.BringToFront();
                demo.Save(Path.Combine(dir,(worst ? "review-narrow" : "hint") + suffix + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }

            var bk = new Scratchbook(30);
            bk.Remember(lang == "en" ? "Meeting notes: review budget and timeline" : "Заметки встречи: бюджет и сроки");
            bk.Remember(lang == "en" ? "Follow-up draft for Friday" : "Продолжение черновика на пятницу");
            using var mem = new MemoryWindow(bk, false);
            PrepareWinForms(mem);
            using var mbmp = new Bitmap(mem.Width, mem.Height);
            mem.DrawToBitmap(mbmp, new Rectangle(Point.Empty, mbmp.Size));
            mbmp.Save(Path.Combine(dir, "pockets" + suffix + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Loc.SetLanguage("ru");
    }

    private static void SaveWpf(W.FrameworkElement el, string path)
    {
        el.Measure(new W.Size(el.Width, el.Height));
        el.Arrange(new W.Rect(0, 0, el.Width, el.Height));
        el.UpdateLayout();
        SaveElement(el, (int)el.Width, (int)el.Height, path);
    }

    private static void SaveElement(System.Windows.Media.Visual visual, int w, int h, string path)
    {
        var frame = new RenderTargetBitmap(w * 2, h * 2, 192, 192, PixelFormats.Pbgra32);
        frame.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(frame));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
