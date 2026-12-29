using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using IconPath=System.Windows.Shapes.Path;

namespace Untypo.Setup;

internal sealed partial class SetupForm : Window
{
    readonly Deployment app;
    readonly string version = Payload.EmbeddedVersion();
    readonly FrameworkElement surface;
    bool russian, busy, writing, closed;
    Func<Task> pending;
    string T(string ru,string en) => russian ? ru : en;
    internal FrameworkElement Part(string name) => (FrameworkElement)surface.FindName(name);
    Button Button(string name) => (Button)Part(name);
    TextBlock Label(string name) => (TextBlock)Part(name);
    bool Prompting => Part("Prompt").Visibility==Visibility.Visible;

    internal SetupForm(Deployment deployment,bool ru)
    {
        app=deployment;
        russian=ru;
        Title="Untypo Setup";
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        SizeToContent=SizeToContent.WidthAndHeight;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        AllowsTransparency=true;
        Background=Brushes.Transparent;
        using (var markup=Assembly.GetExecutingAssembly().GetManifestResourceStream("setup.ui"))
            Content=surface=(FrameworkElement)XamlReader.Load(markup);
        Part("Header").MouseLeftButtonDown+=(_,e)=>{
            if(!e.Handled && e.ButtonState==MouseButtonState.Pressed) DragMove();
        };
        Button("Language").Click+=(_,__)=>{russian=!russian; RefreshState();};
        Button("Dismiss").Click+=(_,__)=>Close();
        Button("Back").Click+=(_,__)=>Home();
        Button("Confirm").Click+=async (_,__)=>{
            var action=pending;
            if(action!=null) await Execute(()=>{ Home(); return action(); });
        };
        Button("MainAction").Click+=async (_,__)=>await Execute(Install);
        Button("Update").Click+=async (_,__)=>await Execute(Update);
        Button("Rollback").Click+=async (_,__)=>await Execute(()=>{Rollback();return Task.CompletedTask;});
        Button("Remove").Click+=async (_,__)=>await RequestRemoval();
        PreviewKeyDown+=(_,e)=>{
            if(e.Key!=Key.Escape) return;
            e.Handled=true;
            if(Prompting) Home(); else Close();
        };
        Closing+=(_,e)=>e.Cancel=writing;
        Closed+=(_,__)=>closed=true;
        RefreshState();
        // Fit low-resolution or heavily scaled displays without clipping the last row.
        surface.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        var area=SystemParameters.WorkArea;
        double scale=Math.Min((area.Width-16)/surface.DesiredSize.Width,(area.Height-48)/surface.DesiredSize.Height);
        if(scale<1 && scale>0) surface.LayoutTransform=new ScaleTransform(scale,scale);
    }

    internal Task RequestRemoval() => Execute(()=>{Uninstall();return Task.CompletedTask;});

    void ActionLabel(string name,string text,string tip)
    {
        var button=Button(name);
        string label=name=="MainAction" ? "MainLabel" : name+"Label";
        Label(label).Text=text;
        AutomationProperties.SetName(button,text);
        button.ToolTip=tip;
        AutomationProperties.SetHelpText(button,tip);
    }

    internal void RefreshState()
    {
        string active=app.Active, previous=app.Previous;
        bool have=active!=null, newer=have && Feed.Newer(version,active);
        Label("Locale").Text=T("EN","RU");
        AutomationProperties.SetName(Button("Language"),T("Switch to English","Переключить на русский"));
        Button("Language").ToolTip=T("English","Русский");
        string close=T("Закрыть","Close");
        AutomationProperties.SetName(Button("Dismiss"),close);
        Button("Dismiss").ToolTip=close+"  ·  Esc";
        Label("Platform").Text=newer ? active+"    →    "+version :
            have ? T("Установлена версия ","Installed version ")+active :
            version+"    ·    Windows x64    ·    "+T(".NET 8 в комплекте",".NET 8 included");
        Label("LocationCaption").Text=T("Папка установки","Installation folder");
        Label("LocationText").Text=app.Root;
        Label("LocationText").ToolTip=app.Root;

        string main=!have ? T("Установить","Install") : newer ?
            T("Обновить до ","Update to ")+version : T("Открыть Untypo","Open Untypo");
        ActionLabel("MainAction",main,!have ? T("Только для текущего пользователя","For this Windows account only") :
            newer ? T("Обновить из этого файла. Настройки сохранятся.","Update from this file and keep your settings.") : main);
        ((IconPath)Part("MainIcon")).Data=Geometry.Parse(!have || newer ?
            "M9,1.5 V11 M4.8,7 L9,11.2 13.2,7 M2,11.5 V14.5 Q2,16 3.5,16 H14.5 Q16,16 16,14.5 V11.5" :
            "M3,15 L15,3 M5,3 H15 V13");
        ActionLabel("Update",newer ? T("Проверить","Check online") : T("Обновить","Update"),
            !have ? T("Выбрать существующую копию Untypo Portable","Choose an existing copy of Untypo Portable") :
            CanUpgradeManager() ? T("Обновить установщик","Update the installer") :
            T("Проверить обновления на GitHub","Check for updates on GitHub"));
        ActionLabel("Rollback",T("Откатить","Roll back"),previous==null ?
            T("Нет сохранённой версии","No saved version") : T("Вернуться к ","Return to ")+previous);
        ActionLabel("Remove",T("Удалить","Uninstall"),have ?
            T("Удалить Untypo и сохранить настройки","Remove Untypo and keep preferences") :
            T("Установленная копия не найдена","No installed copy found"));
        Button("Rollback").IsEnabled=previous!=null;
        Button("Remove").IsEnabled=have;
        Status(have ? T("Настройки сохранятся при обновлении и удалении.","Updates and removal keep your settings.") :
            T("Установщик без цифровой подписи","Unsigned installer"));
    }

    internal void Status(string text,bool error=false)
    {
        Label("Status").ToolTip=null;
        Label("Status").Foreground=new SolidColorBrush(error ? Color.FromRgb(255,179,173) : Color.FromRgb(170,170,170));
        Label("Status").Text=text;
    }

    void Home()
    {
        Part("Prompt").Visibility=Visibility.Collapsed;
        Part("Home").Visibility=Visibility.Visible;
        Button("Language").IsEnabled=!busy;
        Button("MainAction").IsDefault=true;
        pending=null;
        RefreshState();
    }

    internal void Ask(string title,string text,string verb,Func<Task> action)
    {
        pending=action;
        Part("Prompt").MinHeight=Math.Max(Part("Home").ActualHeight,Part("Home").DesiredSize.Height);
        ((ScrollViewer)Part("Details")).ScrollToTop();
        Label("PromptTitle").Text=title;
        Label("PromptText").Text=text;
        Button("Back").Content=T("Отмена","Cancel");
        Button("Confirm").Content=verb;
        Button("MainAction").IsDefault=false;
        Button("Language").IsEnabled=false;
        Part("Home").Visibility=Visibility.Collapsed;
        Part("Prompt").Visibility=Visibility.Visible;
        Button("Back").Focus();
    }

    async Task Execute(Func<Task> action)
    {
        if(busy || closed) return;
        busy=true;
        Part("Home").IsEnabled=false;
        Button("Language").IsEnabled=false;
        Part("Progress").Visibility=Visibility.Visible;
        try { await action(); }
        catch(Exception e)
        {
            if(closed) return;
            string detail=e is System.Net.Http.HttpRequestException || e is TaskCanceledException ?
                T("Не удалось подключиться к GitHub. Проверьте сеть.","Cannot reach GitHub. Check your connection.") :
                e is UnauthorizedAccessException ? T("Нет доступа к папке. Проверьте права на запись.","Check your write access to the folder.") :
                e is InvalidDataException ? T("Файлы не прошли проверку. Попробуйте исходный архив.","Files could not be verified. Try the original archive.") :
                e is IOException ? T("Проверьте папку и закройте Untypo перед повтором.","Check the folder and quit Untypo before retrying.") :
                T("Не удалось завершить действие.","The operation could not be completed.");
            Status(detail,true);
            Label("Status").ToolTip=e.Message;
        }
        finally
        {
            busy=writing=false;
            Part("Progress").Visibility=Visibility.Collapsed;
            Part("Home").IsEnabled=true;
            Button("Language").IsEnabled=!Prompting;
            Button("Dismiss").IsEnabled=true;
        }
    }
}
