using System.IO;
using Untypo.Rules;
using W = System.Windows;
using C = System.Windows.Controls;

namespace Untypo.Desktop;

internal partial class PanelOptions
{
    private TypoProfile patterns = new();
    private string? extra;
    private (string Key,ToggleSwitch Toggle)[] Topics =>
        [("gaming",Gaming),("development",Development),("ai",Ai),("internet",Internet),("custom",CustomEnabled)];
    private string SelectedTopics() => string.Join(' ',Topics.Where(x=>x.Toggle.IsChecked==true).Select(x=>x.Key));

    private void LoadPersonal(Preferences p,bool motion)
    {
        LearnPatterns.Load(p.LearnPatterns,motion);
        AutoPatterns.Load(p.PersonalAuto,motion);
        patterns=new TypoProfile(p.PatternCounts);
        var selected = p.Topics.Split([' ', ','],StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        foreach(var (name,toggle) in Topics) toggle.Load(selected.Contains(name),motion);
        ShowPack(p.CustomTopic.Length>0 ? TopicPacks.Parse(p.CustomTopic) : null);
        BeforeWord.Clear(); AfterWord.Clear();
        RefreshPersonal();
    }

    private void RefreshPersonal()
    {
        LearnedCount.Text=Loc.T("PatternCount")+"  "+patterns.Count;
        Populate(SurfacePick,["Codex / ChatGPT","Telegram Desktop","Discord",Loc.T("SurfaceBrowser"),
            Loc.T("SurfaceStandard"),Loc.T("SurfaceOther"),Loc.T("SurfaceDraft")]);
        UpdateReason();
        if(extra!=null) Notice.Text=ExtraHelp();
    }

    private string ExtraHelp()=>Loc.T(extra switch {
        "topics"=>"PackWords","profile"=>"ProfileNotice",_=>"DiagnosticNotice" });

    private void OpenExtra(object sender,W.RoutedEventArgs e) => ShowExtra((string)((C.Button)sender).Tag);
    internal void ShowExtra(string name)
    {
        SelectPage(name=="diagnostic"?3:1);
        extra=name;
        Words.Visibility=Chats.Visibility=W.Visibility.Collapsed;
        if(name=="topics"){TopicsPage.Visibility=W.Visibility.Visible; Gaming.Focus();}
        if(name=="profile"){ProfilePage.Visibility=W.Visibility.Visible; LearnPatterns.Focus();}
        if(name=="diagnostic"){DiagnosisPage.Visibility=W.Visibility.Visible;UpdateReason(); SurfacePick.Focus();}
        Notice.Text=ExtraHelp();
    }
    private void HideExtra()
    {
        if(extra==null)return;
        TopicsPage.Visibility=ProfilePage.Visibility=DiagnosisPage.Visibility=W.Visibility.Collapsed;
        extra=null;
    }
    private bool BackExtra()
    {
        if(extra==null)return false;
        var origin=extra=="topics"?TopicsOpen:extra=="profile"?ProfileOpen:DiagnoseOpen;
        SelectPage(Active);
        origin.Focus();
        return true;
    }

    private void UpdateReason()
    {
        if(SurfacePick.SelectedIndex<0 || LastReason==null)return;
        LastReason.Text=Loc.T(TypingStatus.Status((TypingStatus.Surface)SurfacePick.SelectedIndex,initial));
    }
    private void SelectSurface(object sender,C.SelectionChangedEventArgs e)=>UpdateReason();
    private void ResetProfile(object sender,W.RoutedEventArgs e)
    {
        AutoPatterns.IsChecked=false;
        patterns=new(); BeforeWord.Clear();AfterWord.Clear();RefreshPersonal();
        Notice.Text=Loc.T("ProfileCleared");
    }
    private void Teach(object sender,W.RoutedEventArgs e)
    {
        if(!patterns.Learn(BeforeWord.Text.Trim(),AfterWord.Text.Trim()))
        { Notice.Text=Loc.T("ExampleInvalid"); return; }
        BeforeWord.Clear(); AfterWord.Clear(); BeforeWord.Focus(); RefreshPersonal();
    }
    private void ShowPack(TopicPack? pack)
    {
        TopicName.Text=pack?.Name??"";
        TopicWords.Text=pack==null?"":string.Join(' ',pack.Words);
    }
    private void ClearTopic(object sender,W.RoutedEventArgs e)
    {
        ShowPack(null); CustomEnabled.IsChecked=false;
        Notice.Text=Loc.T("PackCleared");
    }
    private bool TryCreatePack(out string json,bool required=false)
    {
        json="";
        if(!required && CustomEnabled.IsChecked!=true &&
            string.IsNullOrWhiteSpace(TopicName.Text) && string.IsNullOrWhiteSpace(TopicWords.Text))return true;
        try
        {
            json=TopicPacks.Export(TopicPacks.Create(TopicName.Text,TopicWords.Text));
            return true;
        }
        catch(FormatException)
        {
            ShowExtra("topics");
            Notice.Text=Loc.T("InvalidTopic");
            if(TopicName.Text.Length==0) TopicName.Focus(); else TopicWords.Focus();
            return false;
        }
    }
    private void ExportTopic(object sender,W.RoutedEventArgs e)
    {
        if(TryCreatePack(out var json,true)) Write("Untypo-words",json);
    }
    private void ImportTopic(object sender,W.RoutedEventArgs e)
    {
        var pick=new Microsoft.Win32.OpenFileDialog {Filter="JSON|*.json",CheckFileExists=true};
        if(pick.ShowDialog(W.Window.GetWindow(this))!=true)return;
        try
        {
            if(new FileInfo(pick.FileName).Length>TopicPacks.MaxBytes)throw new FormatException();
            var pack=TopicPacks.Parse(File.ReadAllText(pick.FileName));
            ShowPack(pack);
            CustomEnabled.IsChecked=true;
            Notice.Text=Loc.T("Imported");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or FormatException)
        {Notice.Text=Loc.T("InvalidTopic");}
    }
}
