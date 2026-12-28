using System.IO;
using System.Text.Json;
using Untypo.Rules;
using C = System.Windows.Controls;
using W = System.Windows;

namespace Untypo.Desktop;

internal partial class PanelOptions
{
    private bool first;
    private C.ComboBox[] AppPickers => [TelegramPick,DiscordPick,CodexPick,BrowsersPick,AllAppsPick];

    private string Demo()
    {
        var demo = new CorrectionEngine { AutoLayout = Layout.IsChecked == true };
        return Loc.T("WelcomeExample", demo.Correct(Loc.Language == "ru" ? "превет" : "teh"), demo.Correct("ghbdtn"));
    }

    internal void Welcome()
    {
        first = true;
        SettingsHeading.Text = Loc.T("WelcomeTitle");
        SelectPage(3);
        ModePick.Focus();
    }

    private void SetUpTools()
    {
        foreach (var box in AppPickers.Concat([ModePick,ReportApp,Problem]))
            box.PreviewMouseLeftButtonDown += (s,e) =>
            {
                if (!box.IsEnabled || box.IsDropDownOpen) return;
                box.Focus();
                box.IsDropDownOpen = true;
                e.Handled = true;
            };
        ReportApp.ItemsSource = LocalTools.Apps;
        ReportApp.SelectedIndex = 0;
        IncludePersonal.Checked += (_,_) => PrivacyNote.Text = Loc.T("BackupRisk");
        IncludePersonal.Unchecked += (_,_) => PrivacyNote.Text = Loc.T("BackupPrivacy");
        RefreshTools();
    }

    private static void Populate(C.ComboBox box, string[] labels)
    {
        int index = box.SelectedIndex;
        box.ItemsSource = labels;
        box.SelectedIndex = Math.Max(index,0);
    }

    private void RefreshTools()
    {
        SettingsHeading.Text = Loc.T(first ? "WelcomeTitle" : "SettingsTitle");
        string[] modes = Enum.GetNames<CorrectionMode>().Select(key => Loc.T("Mode"+key)).ToArray();
        Populate(ModePick,modes);
        foreach (var picker in AppPickers) Populate(picker,[Loc.T("UseGlobal"),..modes]);
        Populate(Problem,LocalTools.Categories.Select(key => Loc.T(key)).ToArray());
        PrivacyNote.Text = Loc.T(IncludePersonal.IsChecked == true ? "BackupRisk" : "BackupPrivacy");
        if (Active == 4) Detect();
    }

    private void LoadTools(Preferences values, bool motion)
    {
        first = false;
        SettingsHeading.Text = Loc.T("SettingsTitle");
        Codex.Load(values.CodexTyping,motion);
        ModePick.SelectedIndex = (int)values.Mode;
        CorrectionMode?[] modes = [values.TelegramMode,values.DiscordMode,values.CodexMode,values.BrowserMode,values.EditorMode];
        foreach (var (picker,mode) in AppPickers.Zip(modes)) picker.SelectedIndex = mode == null ? 0 : 1+(int)mode;
        IncludePersonal.Load(false,motion);
    }

    private static CorrectionMode? Choice(C.ComboBox box) =>
        box.SelectedIndex <= 0 ? null : (CorrectionMode)(box.SelectedIndex-1);

    private void DetectLanguageTool(object sender, W.RoutedEventArgs e) => Detect();
    private void Detect()
    {
        var (java,module) = LanguageReview.Detect();
        LTStatus.Text = java && module ? Loc.T("LTReady") :
            string.Join(" ", new[]{ Loc.T("LTBasic"), java ? "" : Loc.T("LTJava"), module ? "" : Loc.T("LTJar") }
                .Where(x => x.Length != 0));
    }

    private void ExportFile(object sender, W.RoutedEventArgs e)
    {
        if (Collect() is { } p) Write("Untypo-settings",LocalTools.Export(p,IncludePersonal.IsChecked == true));
    }

    private void SaveReport(object sender, W.RoutedEventArgs e)
    {
        if (ReportApp.SelectedIndex >= 0 && Problem.SelectedIndex >= 0)
            Write("Untypo-report",LocalTools.Report(ReportApp.SelectedIndex,Problem.SelectedIndex));
    }

    private void Write(string name, string json)
    {
        var pick = new Microsoft.Win32.SaveFileDialog { FileName=name+".json", Filter="JSON|*.json", OverwritePrompt=true };
        if (pick.ShowDialog(W.Window.GetWindow(this)) != true) return;
        try
        {
            File.WriteAllText(pick.FileName,json);
            Notice.Text = Loc.T("SavedFile");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Notice.Text = Loc.T("InvalidFile"); }
    }

    private void ImportFile(object sender, W.RoutedEventArgs e)
    {
        if (Collect() is not { } p) return;
        var pick = new Microsoft.Win32.OpenFileDialog { Filter="JSON|*.json",CheckFileExists=true };
        if (pick.ShowDialog(W.Window.GetWindow(this)) != true) return;
        try
        {
            if (new FileInfo(pick.FileName).Length > LocalTools.MaxBytes) throw new InvalidDataException();
            var staged = LocalTools.Import(File.ReadAllText(pick.FileName),p);
            var saved = initial;
            LoadValues(staged,animate);
            initial = saved; // Back must restore the original language and permissions.
            SelectPage(4);
            Notice.Text = Loc.T("Imported");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        { Notice.Text = Loc.T("InvalidFile"); }
    }
}
