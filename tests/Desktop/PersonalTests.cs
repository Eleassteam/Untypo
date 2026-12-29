using System.IO;
using Untypo.Desktop;
using Untypo.Rules;
using Untypo.Localization;
using W=System.Windows;
using M=System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class PersonalTests
{
    public static void Run(Action<string,bool> check,string? folder=null)
    {
        var scope=new Preferences{External=true,Applications="Codex.exe, telegram, chrome, Discord.exe, wordpad",CodexTyping=false};
        check("explicit app switches beat an old native list",!scope.Allows("Codex")&&!scope.Allows("Chrome")&&
            !scope.Allows("Discord")&&!scope.Allows("Telegram")&&scope.Allows("Wordpad"));
        var original=Loc.Language;
        try
        {
            foreach(string lang in new[]{"ru","en"})
            {
                Loc.SetLanguage(lang);
                var prefs=new Preferences{Language=lang,CodexTyping=true,Topics="gaming development",LearnPatterns=true};
                TypingStatus.Record(TypingStatus.Surface.Codex,ChatOutcome.Changed);
                TypingStatus.Publish();
                var panel=new TrayPanel(prefs,false,false);
                panel.Enter();
                panel.Choose(TrayAction.Settings);
                var ui=panel.Options;
                void Snapshot(string name)
                {
                    panel.Measure(new W.Size(panel.Width,panel.Height));
                    panel.Arrange(new W.Rect(0,0,panel.Width,panel.Height));
                    panel.UpdateLayout();
                    if(folder==null)return;
                    Directory.CreateDirectory(folder);
                    var image=new RenderTargetBitmap((int)panel.Width,(int)panel.Height,96,96,M.PixelFormats.Pbgra32);
                    image.Render(panel);
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    using var file=File.Create(Path.Combine(folder,lang+"-"+name+".png"));
                    encoder.Save(file);
                }
                ui.SelectPage(1);Snapshot("words");
                check(lang+" dictionary has room for personal replacements",ui.Snippets.ActualHeight>37);
                ui.ShowExtra("topics");
                check(lang+" packs loaded separately",ui.Gaming.IsChecked==true && ui.Ai.IsChecked==false);
                ui.CustomEnabled.IsChecked=true;
                check(lang+" no empty pack on save",ui.Collect()==null);
                ui.TopicName.Text=lang=="en"?"My studio":"Моя студия";
                ui.TopicWords.Text="Untypo Blender Inkscape";
                Snapshot("topics");
                check(lang+" pack has room for input",ui.TopicWords.ActualHeight>30);
                var staged=ui.Collect()!;
                var engine=new CorrectionEngine();
                staged.Apply(engine);
                check(lang+" custom protected and not in ignored text",engine.ProtectedTerms.Contains("untypo") &&
                      !engine.Ignored.Contains("untypo") && staged.Ignored=="");
                check(lang+" optional dictionary kept out of setting backup",!LocalTools.Export(staged).Contains("Inkscape"));
                panel.Back();
                check(lang+" Back leaves topics only",ui.Active==1 && ui.Words.Visibility==W.Visibility.Visible);
                ui.ShowExtra("profile");
                ui.BeforeWord.Text=lang=="ru"?"проврею":"writign";
                ui.AfterWord.Text=lang=="ru"?"проверю":"writing";
                ui.AutoPatterns.IsChecked=true;
                check(lang+" auto swaps are staged",ui.Collect()!.PersonalAuto);
                Snapshot("profile");
                ui.TeachExampleButton.RaiseEvent(new W.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                check(lang+" training is staged without retaining input",ui.Collect()!.PatternCounts.Values.Sum()==1 &&
                    prefs.PatternCounts.Count==0 && ui.BeforeWord.Text=="" && ui.AfterWord.Text=="");
                ui.ResetExampleButton.RaiseEvent(new W.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                check(lang+" can reset profile",ui.Collect()!.PatternCounts.Count==0 && !ui.Collect()!.PersonalAuto);
                ui.SelectPage(3);Snapshot("apps");
                ui.ShowExtra("diagnostic");Snapshot("diagnostic");
                check(lang+" selected reason is localised",ui.LastReason.Text==Loc.T("DiagnosticChanged"));
                ui.SurfacePick.SelectedIndex=1;
                check(lang+" missing permission is distinct",ui.LastReason.Text==Loc.T("DiagnosticDenied"));
                panel.Back();
                check(lang+" Back leaves diagnostic only",ui.Active==3 && ui.Chats.Visibility==W.Visibility.Visible);
                ui.Welcome(); Snapshot("welcome");
                ui.Trial.Text="ghbdtn севодня";
                ui.TryMessage.RaiseEvent(new W.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                check(lang+" onboarding checks what the user entered",ui.Trial.Text=="привет сегодня");
                ui.Trial.Text="teh.org";
                ui.TryMessage.RaiseEvent(new W.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                check(lang+" demo leaves technical text as-is",ui.Trial.Text=="teh.org");
                ui.Trial.Text="demo";
                ui.Ignored.Text="севодня";
                ui.Trial.Text="севодня ";
                check(lang+" onboarding observes staged dictionary",ui.Trial.Text=="севодня ");
            }
        }
        finally{Loc.SetLanguage(original);}
    }
}
