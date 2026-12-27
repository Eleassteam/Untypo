using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using Untypo.Writing;

namespace Untypo.Desktop;

internal partial class PanelOptions : C.UserControl
{
    private bool animate;
    private const string RulesOnly = "Только правила";
    private Preferences initial = new();
    internal Preferences Initial => initial;
    internal Action? GoBack;
    internal Action<Preferences>? Commit;
    internal int Active { get; private set; }

    public PanelOptions()
    {
        InitializeComponent();
        foreach (var toggle in new[] { Auto, Layout, Drafts, Hotkeys, External, Telegram, Discord })
            toggle.Click += (_, _) =>
            {
                if (!animate || !toggle.IsMouseOver ||
                    toggle.Template.FindName("Knob", toggle) is not W.FrameworkElement knob) return;
                var old = (M.TranslateTransform)knob.RenderTransform;
                var shift = new M.TranslateTransform(old.X + (toggle.IsChecked == true ? -14 : 14), 0);
                knob.RenderTransform = shift;
                Motion.Slide(shift, 0, true, 150);
            };
    }

    internal void LoadValues(Preferences values, bool motion)
    {
        initial = values;
        Auto.IsChecked = values.Automatic;
        Layout.IsChecked = values.AutoLayout;
        External.IsChecked = values.External;
        Telegram.IsChecked = values.TelegramTyping;
        Discord.IsChecked = values.DiscordTyping;
        Hotkeys.IsChecked = values.Hotkeys;
        Drafts.IsChecked = values.KeepDrafts;
        Apps.Text = values.Applications;
        Ignored.Text = values.Ignored;
        Snippets.Text = values.Snippets;
        DefaultStyle.Text = values.Style;
        Styles.Text = values.Styles;
        Model.Text = values.Model == "" ? RulesOnly : values.Model;
        SelectPage(0);
        animate = motion;
    }

    private void TabChanged(object sender, W.RoutedEventArgs e) => SelectPage(int.Parse((string)((C.RadioButton)sender).Tag));

    internal void SelectPage(int index)
    {
        var tab = index switch { 1 => WordsTab, 2 => WritingTab, 3 => ChatsTab, _ => InputTab };
        if (tab.IsChecked != true) { tab.IsChecked = true; return; }
        Active = index;
        Input.Visibility = index == 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        Words.Visibility = index == 1 ? W.Visibility.Visible : W.Visibility.Collapsed;
        Writing.Visibility = index == 2 ? W.Visibility.Visible : W.Visibility.Collapsed;
        Chats.Visibility = index == 3 ? W.Visibility.Visible : W.Visibility.Collapsed;
        ModelMenu.Visibility = W.Visibility.Collapsed;
        Motion.Slide(TabShift, index * 130.5, animate && Visibility == W.Visibility.Visible, 180);
        Notice.Text = index switch
        {
            1 => "В исключениях разделяйте слова пробелами.",
            2 => "Локальный сервер 127.0.0.1:11434",
            3 => Auto.IsChecked == true ? "Приостановить правку можно в трее." :
                "Включите автозамену на вкладке «Ввод».",
            _ => "Избегайте программ, где вводите пароли."
        };
    }

    internal bool HideModels()
    {
        if (ModelMenu.Visibility != W.Visibility.Visible) return false;
        ModelMenu.Visibility = W.Visibility.Collapsed;
        return true;
    }

    private void Back(object sender, W.RoutedEventArgs e) => GoBack?.Invoke();

    internal Preferences? Collect()
    {
        if (!Preferences.TrySnippets(Snippets.Text, out _))
        {
            SelectPage(1);
            Notice.Text = "Проверьте записи вида слово=текст и уберите повторяющиеся ключи.";
            Snippets.Focus();
            return null;
        }
        return new Preferences
        {
            Automatic = Auto.IsChecked == true, AutoLayout = Layout.IsChecked == true,
            External = External.IsChecked == true, Hotkeys = Hotkeys.IsChecked == true,
            TelegramTyping = Telegram.IsChecked == true, DiscordTyping = Discord.IsChecked == true,
            KeepDrafts = Drafts.IsChecked == true, Applications = Apps.Text, Snippets = Snippets.Text,
            Ignored = Ignored.Text, Style = DefaultStyle.Text, Styles = Styles.Text,
            Model = Model.Text == RulesOnly ? "" : Model.Text
        };
    }

    private void Save(object sender, W.RoutedEventArgs e)
    {
        if (Collect() is not { } next) return;
        if (!next.Save()) { Notice.Text = "Не удалось записать настройки в LocalAppData."; return; }
        Commit?.Invoke(next);
    }

    private string[] found = [];
    private void ShowModels(object sender, W.RoutedEventArgs e)
    {
        if (HideModels()) return;
        Models.Children.Clear();
        foreach (var name in new[] { RulesOnly, initial.Model, Model.Text }.Concat(found).Where(n => n != "").Distinct())
        {
            var item = new C.Button { Content = new C.TextBlock { Text = name, TextTrimming = W.TextTrimming.CharacterEllipsis },
                ToolTip = name, Background = name == Model.Text ? new M.SolidColorBrush(M.Color.FromRgb(54,54,59)) : M.Brushes.Transparent };
            item.Click += (_, _) => { Model.Text = name; HideModels(); };
            Models.Children.Add(item);
        }
        ModelMenu.Visibility = W.Visibility.Visible;
    }

    private async void FindModels(object sender, W.RoutedEventArgs e)
    {
        HideModels();
        Refresh.IsEnabled = false;
        Notice.Text = "Ищу локальные модели…";
        found = await new Writer().ModelsAsync();
        Refresh.IsEnabled = true;
        if (!IsVisible || Active != 2) return;
        Notice.Text = found.Length == 0 ? "Нет доступных моделей. Проверьте Ollama." : "Выберите модель в списке.";
    }
}
