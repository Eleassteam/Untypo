using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using Untypo.Writing;

namespace Untypo.Desktop;

internal sealed class ToggleSwitch : C.CheckBox
{
    private bool animate;
    private SwitchFace? face;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        face = (SwitchFace)GetTemplateChild("Face");
        face.Move(IsChecked == true, false);
    }

    internal void Load(bool value, bool motion)
    {
        animate = false;
        IsChecked = value;
        face?.Move(value, false);
        animate = motion;
    }

    protected override void OnChecked(W.RoutedEventArgs e) { base.OnChecked(e); face?.Move(true, animate); }
    protected override void OnUnchecked(W.RoutedEventArgs e) { base.OnUnchecked(e); face?.Move(false, animate); }

    protected override void OnIsPressedChanged(W.DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        face?.Press(IsPressed, animate);
    }
}

internal partial class PanelOptions : C.UserControl
{
    private bool animate, modelRulesOnly, validationError, updatingLanguageList;
    private string RulesOnlyText => Loc.T("RulesOnly");
    private sealed record LanguageItem(string Code, string Name) { public override string ToString() => Name; }
    private Preferences initial = new();
    internal Preferences Initial => initial;
    internal Action? GoBack;
    internal Action<Preferences>? Commit;
    internal int Active { get; private set; }

    public PanelOptions()
    {
        InitializeComponent();
        BuildLanguageItems();
        SetUpTools();
        void OnTermEdit(object sender,C.TextChangedEventArgs e)
        {
            if(extra=="topics") Notice.Text=ExtraHelp();
        }
        TopicName.TextChanged+=OnTermEdit;
        TopicWords.TextChanged+=OnTermEdit;
        LanguageBox.SelectionChanged += LanguageSelected;
        LanguageBox.PreviewMouseLeftButtonDown += LanguageMouseDown;
        Loc.LanguageChanged += OnLanguageChanged;
        Unloaded += (_, _) => Loc.LanguageChanged -= OnLanguageChanged;
    }

    internal string SelectedLanguageCode() => LanguageBox.SelectedItem is LanguageItem item ? item.Code : "";

    internal void RevertLanguagePreview() => Loc.ApplyPreference(initial.Language);

    private void BuildLanguageItems()
    {
        updatingLanguageList = true;
        string selected = SelectedLanguageCode();
        var items = new List<LanguageItem> { new("", Loc.T("LangAuto")) };
        foreach (var code in Loc.SupportedLanguages) items.Add(new LanguageItem(code, Loc.NativeName(code)));
        LanguageBox.ItemsSource = items;
        LanguageBox.SelectedValue = selected;
        updatingLanguageList = false;
    }

    private void LanguageMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        LanguageBox.Focus();
        LanguageBox.IsDropDownOpen = !LanguageBox.IsDropDownOpen;
        e.Handled = true;
    }

    private void LanguageSelected(object sender, C.SelectionChangedEventArgs e)
    {
        if (updatingLanguageList || loadingLanguage) return;
        Loc.ApplyPreference(SelectedLanguageCode());
    }

    private void OnLanguageChanged()
    {
        BuildLanguageItems();
        RefreshTools();
        RefreshPersonal();
        if (modelRulesOnly) Model.Text = RulesOnlyText;
        if (!validationError && extra==null) Notice.Text = PageNotice(Active);
    }

    private bool loadingLanguage;

    internal void LoadValues(Preferences values, bool motion)
    {
        initial = values;
        LoadTools(values,motion);
        LoadPersonal(values,motion);
        Auto.Load(values.Automatic, motion);
        Layout.Load(values.AutoLayout, motion);
        Follow.Load(values.FollowLayout, motion);
        External.Load(values.External, motion);
        Telegram.Load(values.TelegramTyping, motion);
        Discord.Load(values.DiscordTyping, motion);
        AllApps.Load(values.AllApps, motion);
        Browsers.Load(values.Browsers, motion);
        DictionaryOnly.Load(values.DictionaryOnly, motion);
        ShowHints.Load(values.ShowHints, motion);
        Hotkeys.Load(values.Hotkeys, motion);
        Drafts.Load(values.KeepDrafts, motion);
        Apps.Text = values.Applications;
        Ignored.Text = values.Ignored;
        Snippets.Text = values.Snippets;
        DefaultStyle.Text = values.Style;
        Styles.Text = values.Styles;
        modelRulesOnly = values.Model == "";
        Model.Text = modelRulesOnly ? RulesOnlyText : values.Model;
        validationError = false;
        loadingLanguage = true;
        LanguageBox.SelectedValue = string.IsNullOrWhiteSpace(values.Language) ? "" : values.Language;
        if (LanguageBox.SelectedItem == null) LanguageBox.SelectedValue = "";
        loadingLanguage = false;
        if (Loc.Language != Loc.Resolve(values.Language)) Loc.ApplyPreference(values.Language);
        SelectPage(0);
        animate = motion;
    }

    private void TabChanged(object sender, W.RoutedEventArgs e) => SelectPage(int.Parse((string)((C.RadioButton)sender).Tag));

    internal void SelectPage(int index)
    {
        var tab = index switch { 1 => WordsTab, 2 => WritingTab, 3 => ChatsTab, 4 => ToolsTab, _ => InputTab };
        if (tab.IsChecked != true) { tab.IsChecked = true; return; }
        HideExtra();
        Active = index;
        Detail(null);
        Input.Visibility = index == 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        Words.Visibility = index == 1 ? W.Visibility.Visible : W.Visibility.Collapsed;
        Writing.Visibility = index == 2 ? W.Visibility.Visible : W.Visibility.Collapsed;
        Chats.Visibility = index == 3 ? W.Visibility.Visible : W.Visibility.Collapsed;
        ModelMenu.Visibility = W.Visibility.Collapsed;
        ToolsPage.Visibility = index == 4 ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (index == 4) Detect();
        Motion.Slide(TabShift, index * 104.4, animate && Visibility == W.Visibility.Visible, 180);
        validationError = false;
        Notice.Text = PageNotice(Active);
    }

    private string PageNotice(int index) => index switch
    {
        1 => Loc.T("NoticeWords"),
        2 => Loc.T("NoticeWriting"),
        4 => Loc.T("ToolsNotice"),
        3 when first => Loc.T("WelcomeKeys"),
        3 => Auto.IsChecked == true ? Loc.T("NoticeChatsReady") : Loc.T("NoticeChatsOff"),
        _ => Loc.T("NoticeInput")
    };

    internal bool HideModels()
    {
        if (ModelMenu.Visibility != W.Visibility.Visible) return false;
        ModelMenu.Visibility = W.Visibility.Collapsed;
        return true;
    }

    private void Back(object sender, W.RoutedEventArgs e) { if (BackDetail()) return; RevertLanguagePreview(); GoBack?.Invoke(); }

    internal Preferences? Collect()
    {
        if (!Preferences.TrySnippets(Snippets.Text, out _))
        {
            SelectPage(1);
            validationError = true;
            Notice.Text = Loc.T("NoticeInvalidSnippets");
            Snippets.Focus();
            return null;
        }
        if(!TryCreatePack(out var pack)) return null;
        return new Preferences
        {
            LearnPatterns=LearnPatterns.IsChecked==true, PatternCounts=patterns.Snapshot(),
            PersonalAuto=LearnPatterns.IsChecked==true && AutoPatterns.IsChecked==true,
            CustomTopic=pack, Topics=SelectedTopics(),
            ClearStored=clearStored, SaveDraft=SaveDraft.IsChecked==true, SavePockets=SaveClips.IsChecked==true,
            Recent=Recent.IsChecked==true, GrammarFolder=grammarFolder,
            Automatic = Auto.IsChecked == true, AutoLayout = Layout.IsChecked == true,
            FollowLayout = Follow.IsChecked == true,
            External = External.IsChecked == true, Hotkeys = Hotkeys.IsChecked == true,
            CodexTyping = Codex.IsChecked == true, Mode = (Untypo.Rules.CorrectionMode)Math.Max(0,ModePick.SelectedIndex),
            TelegramMode = Choice(TelegramPick), DiscordMode = Choice(DiscordPick),
            CodexMode = Choice(CodexPick), BrowserMode = Choice(BrowsersPick), EditorMode = Choice(AllAppsPick),
            TelegramTyping = Telegram.IsChecked == true, DiscordTyping = Discord.IsChecked == true,
            AllApps = AllApps.IsChecked == true, Browsers = Browsers.IsChecked == true,
            DictionaryOnly = DictionaryOnly.IsChecked == true,
            ShowHints = ShowHints.IsChecked == true,
            KeepDrafts = Drafts.IsChecked == true, Applications = Apps.Text, Snippets = Snippets.Text,
            Ignored = Ignored.Text, Style = DefaultStyle.Text, Styles = Styles.Text,
            Model = modelRulesOnly || Model.Text == RulesOnlyText ? "" : Model.Text,
            Language = SelectedLanguageCode()
        };
    }

    private void Save(object sender, W.RoutedEventArgs e)
    {
        if (Collect() is not { } next) return;
        if (!next.Save()) { validationError = true; Notice.Text = Loc.T("NoticeSaveFailed"); return; }
        Commit?.Invoke(next);
    }

    private string[] found = [];
    private void ShowModels(object sender, W.RoutedEventArgs e)
    {
        if (HideModels()) return;
        Models.Children.Clear();
        var codes = new List<string> { "" };
        foreach (var candidate in new[] { initial.Model, modelRulesOnly ? "" : Model.Text }.Concat(found))
            if (candidate != "" && !codes.Contains(candidate)) codes.Add(candidate);
        foreach (var code in codes)
        {
            string name = code == "" ? RulesOnlyText : code;
            bool chosen = code == "" ? modelRulesOnly : !modelRulesOnly && name == Model.Text;
            var item = new C.Button { Content = new C.TextBlock { Text = name, TextTrimming = W.TextTrimming.CharacterEllipsis },
                ToolTip = name, Background = chosen ? new M.SolidColorBrush(M.Color.FromRgb(54,54,59)) : M.Brushes.Transparent };
            var selectedCode = code;
            item.Click += (_, _) => { modelRulesOnly = selectedCode == ""; Model.Text = modelRulesOnly ? RulesOnlyText : selectedCode; HideModels(); };
            Models.Children.Add(item);
        }
        ModelMenu.Visibility = W.Visibility.Visible;
    }

    private async void FindModels(object sender, W.RoutedEventArgs e)
    {
        HideModels();
        Refresh.IsEnabled = false;
        validationError = false;
        Notice.Text = Loc.T("NoticeSearchingModels");
        found = await new Writer().ModelsAsync();
        Refresh.IsEnabled = true;
        if (!IsVisible || Active != 2) return;
        Notice.Text = found.Length == 0 ? Loc.T("NoticeNoModels") : Loc.T("NoticeChooseModel");
    }
}
