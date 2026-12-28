using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Untypo.Setup;

internal static class Program
{
    [STAThread] static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool ru=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru";
        try
        {
            var app=Windows.Default;
            using var lease = new Mutex(false,@"Local\Untypo.Setup");
            if (!lease.WaitOne(4000)) return 1;
            try
            {
                if (args.Length==1 && args[0]=="--launch" && app.Installed && Runtime.Ready())
                    Windows.Launch(app);
                else
                {
                    using var form=new SetupForm(app,ru);
                    if (args.Length==1 && args[0]=="--uninstall") form.Shown+=(_,__)=>form.Uninstall();
                    Application.Run(form);
                }
            }
            finally { lease.ReleaseMutex(); }
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show((ru?"Не удалось открыть установщик. ":"Could not open setup. ")+ex.Message,"Untypo");
            return 1;
        }
    }
}

internal sealed class SetupForm : Form
{
    readonly Deployment app;
    readonly bool russian;
    readonly Payload payload;
    readonly Label title, info, status;
    readonly Button install, update, rollback, remove, language;
    bool busy;
    string T(string ru,string en)=>russianOverride??russian ? ru : en;
    bool? russianOverride;

    protected override bool ShowWithoutActivation => Opacity==0;
    internal SetupForm(Deployment deployment,bool ru)
    {
        app=deployment;
        russian=ru;
        payload=Payload.Read();
        Font=new Font("Segoe UI",10f);
        Text="Untypo Setup";
        FormBorderStyle=FormBorderStyle.FixedDialog;
        StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=false;
        ClientSize=new Size(562,332);
        BackColor=Color.FromArgb(15,15,17);
        ForeColor=Color.WhiteSmoke;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Label LabelAt(int y,int height,float size)
        {
            var item=new Label {Left=24,Top=y,Width=514,Height=height,Font=new Font("Segoe UI",size),UseMnemonic=false};
            Controls.Add(item);
            return item;
        }
        title=LabelAt(20,44,17);
        title.Width=445;
        info=LabelAt(78,92,10);
        info.ForeColor=Color.FromArgb(195,195,201);
        status=LabelAt(172,54,10);
        Button ActionAt(int x,int y,int width,Action action)
        {
            var b=new Button{Left=x,Top=y,Width=width,Height=36,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(36,36,40)};
            b.FlatAppearance.BorderColor=Color.FromArgb(57,57,62);
            b.Click+=(_,__)=>{try{action();}catch(Exception e){Error(e);}};
            Controls.Add(b);
            return b;
        }
        install=ActionAt(24,229,252,Install);
        install.ForeColor=Color.Black;
        install.BackColor=Color.WhiteSmoke;
        update=ActionAt(286,229,252,async ()=>await UpdateFromGitHub());
        rollback=ActionAt(24,275,252,Rollback);
        remove=ActionAt(286,275,252,Uninstall);
        language=ActionAt(476,24,62,()=>{russianOverride=!(russianOverride??russian);RefreshState();});
        language.BringToFront();
        FormClosing+=(_,e)=>e.Cancel=busy;
        RefreshState();
    }

    void RefreshState()
    {
        bool ready=Runtime.Ready();
        string current=app.Active;
        bool have=current!=null;
        language.Text=T("EN","RU");
        title.Text=have ? "Untypo   "+current : "Untypo   "+payload.Version;
        info.Text=ready ? T("Установка для текущего пользователя Windows x64. Файл без цифровой подписи.",
            "Installs for your Windows x64 account. This file is unsigned.")+"\n"+app.Root :
            T("Нужен .NET 8 Desktop Runtime x64. Установите его с сайта Microsoft и снова запустите установщик.",
            "Install .NET 8 Desktop Runtime x64 from Microsoft, then restart Setup.");
        status.Text=T("Настройки сохраняются при обновлении и удалении.",
            "Your settings survive updates and removal.");
        install.Text=!ready ? T("Сайт Microsoft","Open Microsoft") :
            !have ? T("Установить","Install") : Feed.Newer(payload.Version,current) ?
            T("Обновить до ","Update to ")+payload.Version : T("Запустить Untypo","Open Untypo");
        update.Text=T("Проверить на GitHub","Check GitHub for updates");
        rollback.Text=T("Откатить","Roll back")+(app.Previous==null?"":" · "+app.Previous);
        remove.Text=T("Удалить","Uninstall");
        update.Enabled=have && ready;
        rollback.Enabled=app.Previous!=null && ready;
        remove.Enabled=have;
    }

    bool ClosedApp()
    {
        if (!Windows.Running()) return true;
        status.Text=T("Выйдите из Untypo через меню в трее и повторите действие.",
            "Quit Untypo from the tray and try again.");
        return false;
    }

    bool Confirm(string text)=>MessageBox.Show(this,text,"Untypo",MessageBoxButtons.YesNo,
        MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    void Error(Exception e)
    {
        status.Text=T("Не удалось завершить действие. ","Could not finish. ")+e.Message;
    }
    void Apply(Payload package)
    {
        if (!ClosedApp()) return;
        bool clean=!app.Installed;
        try { app.Apply(package,()=>Windows.Register(app)); }
        catch { if (clean) Windows.Unregister(app); throw; }
        RefreshState();
        status.Text=T("Установлено. Запустите Untypo кнопкой ниже.","Installed. Open Untypo below.");
    }
    void Install()
    {
        if (!Runtime.Ready()) { Process.Start(Runtime.Download); return; }
        if (!app.Installed || Feed.Newer(payload.Version,app.Active)) Apply(payload);
        else { Windows.Launch(app); Close(); }
    }
    void Rollback()
    {
        if (!ClosedApp() || !Confirm(T("Вернуться к версии ","Return to version ")+app.Previous+"?")) return;
        app.Rollback();
        RefreshState();
    }
    internal void Uninstall()
    {
        try
        {
            if (!app.Installed || !ClosedApp()) return;
            string self=Assembly.GetExecutingAssembly().Location;
            // The running manager is locked. Run the same uninstall UI
            // from a unique temp copy so Windows can remove all managed files.
            if (string.Equals(self,app.Manager,StringComparison.OrdinalIgnoreCase))
            {
                string temp=Path.Combine(Path.GetTempPath(),"Untypo-maintenance-"+Guid.NewGuid().ToString("N")+".exe");
                File.Copy(self,temp);
                Process.Start(temp,"--uninstall");
                Close();
                return;
            }
            if (!Confirm(T("Удалить Untypo? Личные данные и настройки останутся.",
                    "Remove Untypo? Workspace data and preferences will remain."))) return;
            app.Remove();
            Windows.Unregister(app);
            Close();
        }
        catch(Exception e){ Error(e); }
    }
    async Task UpdateFromGitHub()
    {
        if (busy) return;
        busy=true;
        try
        {
            foreach(var b in new[]{language,install,update,rollback,remove}) b.Enabled=false;
            status.Text=T("Проверяю версии…","Checking releases…");
            var feed=await Feed.FindAsync(app.Active);
            if(feed==null) {status.Text=T("Более свежих сборок с SHA-256 нет.","No newer build with a SHA-256 digest.");return;}
            status.Text=T("Доступна версия ","Available version ")+feed.Version;
            if(!Confirm(T("Скачать и установить ","Download and install ")+feed.Version+"?\nSHA-256\n"+feed.Sha))return;
            if (!ClosedApp()) return;
            status.Text=T("Скачиваю и проверяю архив…","Downloading and verifying the archive…");
            Apply(await feed.DownloadAsync());
        }
        catch(Exception e){Error(e);}
        finally
        {
            busy=false;
            language.Enabled=install.Enabled=update.Enabled=remove.Enabled=true;
            rollback.Enabled=app.Previous!=null;
        }
    }
}
