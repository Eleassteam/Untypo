using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using Untypo.Setup;

internal static class SetupUiTests
{
    static void WaitFor(Func<bool> condition)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(25)};
        timer.Tick+=(_,__)=>{if(condition() || clock.ElapsedMilliseconds>30000) frame.Continue=false;};
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
        if(!condition()) throw new Exception("UI action timed out");
    }

    // Drive the real confirmation button on an isolated copy. A managed launcher
    // refresh must not replace the active desktop app or its rollback history.
    internal static void UpdateCopy(Deployment install,Portable selected,Action<bool,string> check)
    {
        var window=new SetupForm(install,true){ShowInTaskbar=false,ShowActivated=false,Opacity=0};
        window.Show();
        window.UpdateLayout();
        void Click(string name)=>((Button)window.Part(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var current=install.Active;
            var backup=install.Previous;
            var exe=install.Installed ? install.Executable : null;
            if(selected==null)
            {
                check(((Button)window.Part("Update")).ToolTip.ToString()=="Обновить установщик",
                    "detect original unversioned 0.9.0 manager");
                Click("Update");
            }
            else window.OfferPortable(selected);
            window.UpdateLayout();
            check(window.Part("Prompt").IsVisible,"explicit upgrade confirmation");
            Click("Confirm");
            WaitFor(()=>window.Part("Progress").Visibility==Visibility.Collapsed);
            window.UpdateLayout();
            string status=((TextBlock)window.Part("Status")).Text;
            if(selected!=null)
            {
                check(selected.Backup!=null && window.Part("Prompt").IsVisible &&
                    !status.Contains("Обновляем"),"Portable completes and leaves the progress state");
            }
            else
            {
                check(install.Executable==exe && install.Active==current && install.Previous==backup &&
                    status.Contains("Установщик обновлён") &&
                    Payload.Hash(File.ReadAllBytes(install.Manager))==Payload.Hash(File.ReadAllBytes(typeof(SetupForm).Assembly.Location)),
                    "refresh setup only without consuming rollback");
            }
        }
        finally {window.Close();}
    }

    internal static void Run(Deployment install,bool ru,string stage,bool shots,Action<bool,string> check)
    {
        var window=new SetupForm(install,ru){ShowInTaskbar=false,ShowActivated=false,Opacity=0};
        var ui=(FrameworkElement)window.Content;
        var lang=ru ? "ru" : "en";
        Button B(string name)=>(Button)window.Part(name);
        string Text(string name)=>((TextBlock)window.Part(name)).Text;
        void Test(bool ok,string message)=>check(ok,lang+" "+stage+" "+message);
        void Click(string name)
        {
            if(!B(name).IsEnabled) throw new Exception("unexpected disabled control "+name);
            B(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
        }
        void Shot(string name,double scale=1)
        {
            if(!shots) return;
            window.UpdateLayout();
            double dpi=96*scale;
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(ui.ActualWidth*scale),
                (int)Math.Ceiling(ui.ActualHeight*scale),dpi,dpi,PixelFormats.Pbgra32);
            bitmap.Render(ui);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream=File.Create("Setup-"+name+"-"+lang+".png");
            encoder.Save(stream);
        }

        window.Show();
        window.UpdateLayout();
        try
        {
            Test(window.WindowStyle==WindowStyle.None && ((Border)ui).CornerRadius.TopLeft>=10 &&
                B("Dismiss").IsVisible,"borderless rounded surface and in-window close");
            Test(Text("LocationText")==install.Root && Text("LocationText")==(string)window.Part("LocationText").ToolTip,
                "full folder available without wrapping");
            var main=B("MainAction");
            var lower=new[]{"Update","Rollback","Remove"}.Select(B).ToArray();
            Test(main.ActualWidth>ui.ActualWidth*.85 && lower.All(b=>b.ActualWidth<main.ActualWidth*.34 &&
                b.TranslatePoint(new Point(),ui).Y>main.TranslatePoint(new Point(0,main.ActualHeight),ui).Y) &&
                lower.Select(b=>b.TranslatePoint(new Point(),ui).Y).Distinct().Count()==1,
                "one wide primary action above three aligned actions");
            Test(lower.Append(main).Append(B("Language")).Append(B("Dismiss")).All(b=>
                !string.IsNullOrEmpty(AutomationProperties.GetName(b)) && ((FrameworkElement)b.Content).ActualWidth<=b.ActualWidth-8),
                "actions fit and have accessible names");
            Test(B("Update").IsEnabled && B("Rollback").IsEnabled==(install.Previous!=null) &&
                B("Remove").IsEnabled==install.Installed,"availability follows deployment state");
            Shot(stage);
            if(stage=="install")
            {
                Test(Text("Platform").Contains(".NET 8") && Text("MainLabel")==(ru?"Установить":"Install"),"offline installation");
                Shot(stage+"-150",1.5);
                var restingHeight=ui.ActualHeight;
                Test(VisualStateManager.GoToState(main,"MouseOver",false),"hover state");
                main.UpdateLayout();
                var layer=(System.Windows.Controls.Border)main.Template.FindName("Hover",main);
                WaitFor(()=>layer.Opacity>.95);
                Test(layer.Opacity>.95 && layer.Background is SolidColorBrush fill && fill.Color.R>fill.Color.B,
                    "warm accent on hover");
                Shot("hover");
                VisualStateManager.GoToState(main,"Normal",false);
                WaitFor(()=>layer.Opacity<.1);
                var secondary=(Border)B("Update").Template.FindName("Hover",B("Update"));
                VisualStateManager.GoToState(B("Update"),"MouseOver",false);
                WaitFor(()=>secondary.Opacity>.95);
                Test(secondary.Background is SolidColorBrush warm && warm.Color.R>warm.Color.B,
                    "secondary hover stays dark and warm");
                Shot("update-hover");
                VisualStateManager.GoToState(B("Update"),"Normal",false);
                Click("Language");
                Test(Text("MainLabel")==(!ru?"Установить":"Install"),"switch language");
                Click("Language");
                Click("Update");
                Test(window.Part("Prompt").IsVisible && Text("PromptTitle").Contains("Portable") &&
                    !window.Part("Home").IsVisible && !install.Installed,"update can select portable without installing");
                Test(Math.Abs(ui.ActualHeight-restingHeight)<2,"portable prompt stays in place");
                Shot("portable");
                Click("Back");
                Test(!install.Installed && window.Part("Home").IsVisible,"cancel without changes");
            }
            else if(stage=="upgrade")
            {
                Test(Text("MainLabel").StartsWith(ru?"Обновить до ":"Update to ") &&
                    Text("Platform").Contains(install.Active) && Text("Platform").Contains(Payload.EmbeddedVersion()),
                    "managed update shows installed and incoming versions");
            }
            else if(stage=="installed")
            {
                Test(Text("MainLabel")== (ru?"Открыть Untypo":"Open Untypo"),"current build opens without reinstalling");
                if(!Untypo.Setup.Windows.Running())
                {
                    Click("Remove");
                    Test(window.Part("Prompt").IsVisible && install.Installed,"removal requires confirmation");
                    Shot("remove");
                    Click("Back");
                    Test(install.Installed,"cancel removal keeps installation");
                }
            }
            Click("Dismiss");
            Test(!window.IsVisible,"close button");
        }
        finally { if(window.IsVisible) window.Close(); }
    }
}
