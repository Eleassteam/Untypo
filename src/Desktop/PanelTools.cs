using System.IO;
using System.Text.Json;
using Untypo.Rules;
using C = System.Windows.Controls;
using W = System.Windows;

namespace Untypo.Desktop;

internal partial class PanelOptions
{
    private bool first, clearStored;
    private C.ComboBox[] AppPickers => [TelegramPick,DiscordPick,CodexPick,BrowsersPick,AllAppsPick];

    private string grammarFolder="";
    private bool trying;
    private const string Repo="https://github.com/Eleassteam/Untypo";
    private void TryExample(object sender,W.RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Trial.Text)) Trial.Text=Example;
        CheckTrial();
        Trial.Focus();
        Trial.CaretIndex=Trial.Text.Length;
    }

    private static string Example => Loc.Language=="ru" ? "мне ндо идти севодня" : "I wnat to check teh message";

    private void OnTrial(object sender,C.TextChangedEventArgs e)
    {
        if(!first || trying || Trial.Text.Length<2 || !char.IsWhiteSpace(Trial.Text[^1])) return;
        CheckTrial();
    }

    private void CheckTrial()
    {
        if(Collect() is not {} prefs) return;
        var demo=new CorrectionEngine();
        prefs.Apply(demo);
        var result=demo.CorrectMessage(Trial.Text);
        Notice.Text=Loc.T(result==Trial.Text?"TrialNoEdit":"TrialDone");
        if(result==Trial.Text) return;
        trying=true;
        try
        {
            Trial.Text=result;
            Trial.CaretIndex=result.Length;
            if(animate) {Trial.Opacity=.65;Motion.To(Trial,1,true,135);}
        }
        finally {trying=false;}
    }

    internal void Welcome()
    {
        first = true;
        SettingsHeading.Text = Loc.T("WelcomeTitle");
        SelectPage(3);
        Practice.Visibility=W.Visibility.Visible;
        AppsIntro.Visibility=W.Visibility.Collapsed;
        Trial.Text=Example;
        Trial.Focus(); Trial.CaretIndex=Trial.Text.Length;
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
        ReportApp.SelectionChanged+=(_,_)=>RenderReport();
        Problem.SelectionChanged+=(_,_)=>RenderReport();
        foreach (var field in new[]{Sample,Wanted,Got}) field.TextChanged+=(_,_)=>RenderReport();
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
        if (ReportPage.Visibility==W.Visibility.Visible) RenderReport();
    }

    private void LoadTools(Preferences values, bool motion)
    {
        first = clearStored = false;
        Practice.Visibility=W.Visibility.Collapsed;
        AppsIntro.Visibility=W.Visibility.Visible;
        Recent.Load(values.Recent,motion);
        SaveDraft.Load(values.SaveDraft,motion);
        SaveClips.Load(values.SavePockets,motion);
        grammarFolder=values.GrammarFolder;
        Trial.Clear();
        Detail(null);
        SettingsHeading.Text = Loc.T("SettingsTitle");
        Codex.Load(values.CodexTyping,motion);
        ModePick.SelectedIndex = (int)values.Mode;
        CorrectionMode?[] modes = [values.TelegramMode,values.DiscordMode,values.CodexMode,values.BrowserMode,values.EditorMode];
        foreach (var (picker,mode) in AppPickers.Zip(modes)) picker.SelectedIndex = mode == null ? 0 : 1+(int)mode;
        IncludePersonal.Load(false,motion);
    }

    private static CorrectionMode? Choice(C.ComboBox box) =>
        box.SelectedIndex <= 0 ? null : (CorrectionMode)(box.SelectedIndex-1);

    private void OpenDetail(object sender,W.RoutedEventArgs e) => Detail((string)((C.Button)sender).Tag);

    internal void Detail(string? name)
    {
        ServiceHome.Visibility=name==null ? W.Visibility.Visible : W.Visibility.Collapsed;
        DataPage.Visibility=name=="data" ? W.Visibility.Visible : W.Visibility.Collapsed;
        AboutPage.Visibility=name=="about" ? W.Visibility.Visible : W.Visibility.Collapsed;
        ReportPage.Visibility=name=="report" ? W.Visibility.Visible : W.Visibility.Collapsed;
        GrammarPage.Visibility=name=="grammar" ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (name=="grammar") Detect();
        if (name=="report") RenderReport();
        if (name=="about") BuildTitle.Text="Untypo   "+LocalTools.BuildVersion;
        if (Active==4) Notice.Text=Loc.T(name=="report" ? "ReportNotice" : name==null ? "ToolsNotice" : "BackNotice");
    }
    internal bool BackDetail()
    {
        if (BackExtra()) return true;
        if (Active!=4 || ServiceHome.Visibility==W.Visibility.Visible) return false;
        Detail(null); ToolsTab.Focus(); return true;
    }
    private void ClearStorage(object sender,W.RoutedEventArgs e)
    {
        clearStored=true;
        SaveDraft.IsChecked=SaveClips.IsChecked=false;
        Notice.Text=Loc.T("ClearOnSave");
    }
    private void ResetFolder(object sender,W.RoutedEventArgs e) { grammarFolder=""; Detect(); }
    private void PickFolder(object sender,W.RoutedEventArgs e)
    {
        var picker=new Microsoft.Win32.OpenFolderDialog { Title=Loc.T("ChooseFolder") };
        if (picker.ShowDialog(W.Window.GetWindow(this))!=true) return;
        grammarFolder=picker.FolderName;
        Detect();
    }
    private async void DetectLanguageTool(object sender, W.RoutedEventArgs e)
    {
        Detect();
        string folder=grammarFolder;
        if (LanguageReview.Detect(folder) is not (true,true)) return;
        Probe.IsEnabled=false;
        Available.Text=Loc.T("CheckWorking");
        using var timer=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        try
        {
            await LanguageReview.Check("I has a test.",timer.Token,folder);
            if (folder==grammarFolder) Available.Text=Loc.T("ModuleOK");
        }
        catch (Exception ex) when (LanguageReview.Unavailable(ex))
        {
            if (folder==grammarFolder) Available.Text=Loc.T("ModuleFailed");
        }
        finally { Probe.IsEnabled=true; }
    }
    private void Detect()
    {
        ModulePath.Text=grammarFolder.Length==0 ? Loc.T("DefaultFolder") : grammarFolder;
        ModulePath.ToolTip=grammarFolder;
        var (java,module)=LanguageReview.Detect(grammarFolder);
        Available.Text="Java  "+Loc.T(java?"Found":"NotFound")+"    ·    LanguageTool  "+Loc.T(module?"Found":"NotFound");
        LTStatus.Text = java && module ? Loc.T("LTReady") :
            string.Join(" ", new[]{ Loc.T("LTBasic"), java ? "" : Loc.T("LTJava"), module ? "" : Loc.T("LTJar") }
                .Where(x => x.Length != 0));
    }

    private void ExportFile(object sender, W.RoutedEventArgs e)
    {
        if (Collect() is { } p) Write("Untypo-settings",LocalTools.Export(p,IncludePersonal.IsChecked == true));
    }

    private void RenderReport()
    {
        if (ReportPage.Visibility!=W.Visibility.Visible || ReportApp.SelectedIndex<0 || Problem.SelectedIndex<0) return;
        var prefs=new Preferences { Mode=(CorrectionMode)Math.Max(0,ModePick.SelectedIndex),
            CodexMode=Choice(CodexPick), EditorMode=Choice(AllAppsPick), TelegramMode=Choice(TelegramPick),
            DiscordMode=Choice(DiscordPick), BrowserMode=Choice(BrowsersPick), GrammarFolder=grammarFolder,
            DictionaryOnly=DictionaryOnly.IsChecked==true };
        ReportView.Text=LocalTools.Report(ReportApp.SelectedIndex,Problem.SelectedIndex,prefs,
            Sample.Text.Length==0 ? null : Sample.Text,Wanted.Text,Got.Text);
    }

    private void SaveReport(object sender, W.RoutedEventArgs e)
    {
        if (ReportView.Text.Length>0) Write("Untypo-report",ReportView.Text);
    }
    private void CopyReport(object sender,W.RoutedEventArgs e) =>
        Notice.Text=Loc.T(Ui.Copy(ReportView.Text)?"CopiedShort":"CopyFailed");
    private void ShowIssues(object sender,W.RoutedEventArgs e)=>Open(Repo+"/issues/new/choose");
    private void ShowProject(object sender,W.RoutedEventArgs e)=>Open(Repo);
    private void ShowSupport(object sender, W.RoutedEventArgs e)
    {
        var dialog = new DonationWindow { Owner = W.Window.GetWindow(this) };
        dialog.ShowDialog();
        SupportButton.Focus();
    }

    private void ManageBuild(object sender,W.RoutedEventArgs e)
    {
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs","Untypo","UntypoSetup.exe");
        Open(File.Exists(path) ? path : Repo+"/releases");
    }
    private void Open(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target){UseShellExecute=true}); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        { Notice.Text=Loc.T("OpenFailed"); }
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
