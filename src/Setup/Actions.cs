using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Untypo.Setup;

internal sealed partial class SetupForm
{
    static string Self => Assembly.GetExecutingAssembly().Location;

    bool QuitBeforeChange()
    {
        if(!Windows.Running()) return true;
        Status(T("Закройте Untypo через меню в трее и повторите действие.",
            "Quit Untypo from the tray and try again."),true);
        return false;
    }

    async Task Change(string message,Action action)
    {
        writing=true;
        Button("Dismiss").IsEnabled=false;
        Status(message);
        await Task.Run(action);
    }

    async Task Install()
    {
        if(!app.Installed || Feed.Newer(version,app.Active))
            await Apply(null);
        else
        {
            await Change(T("Запускаем Untypo…","Opening Untypo…"),()=>Windows.Launch(app));
            CloseAfterChange();
        }
    }

    void CloseAfterChange()
    {
        writing=false;
        Close();
    }

    async Task Apply(Payload download)
    {
        if(!QuitBeforeChange()) return;
        bool clean=!app.Installed;
        await Change(clean ? T("Устанавливаем Untypo…","Installing Untypo…") : T("Обновляем Untypo…","Updating Untypo…"),()=>{
            var package=download ?? Payload.Read();
            if(app.Installed && !Feed.Newer(package.Version,app.Active)) throw new InvalidDataException("Version");
            try { app.Apply(package,()=>Windows.Register(app)); }
            catch { if(clean) Windows.Unregister(app); throw; }
        });
        RefreshState();
        Status(clean ? T("Готово. Untypo можно запустить.","Untypo is ready to open.") :
            T("Обновление завершено. Настройки сохранены.","Update complete. Your settings were kept."));
    }

    // The original 0.9.0 package has the same application as this Setup.
    // Upgrade its launcher independently so the rollback slot stays intact.
    bool CanUpgradeManager() => app.Active==version && File.Exists(app.Manager) &&
        !string.Equals(Self,app.Manager,StringComparison.OrdinalIgnoreCase) &&
        FileVersionInfo.GetVersionInfo(app.Manager).FileVersion is null or "" or "0.0.0.0";

    internal static void UpgradeManager(Deployment install)
    {
        install.VerifyActive();
        Deployment.RejectLink(install.Manager);
        if(install.Active!=Payload.EmbeddedVersion() ||
            FileVersionInfo.GetVersionInfo(install.Manager).FileVersion is not (null or "" or "0.0.0.0"))
            throw new InvalidDataException("Manager changed");
        var temp=Path.Combine(install.Root,Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            File.Copy(Self,temp);
            File.Replace(temp,install.Manager,null);
        }
        finally { File.Delete(temp); }
    }

    async Task Update()
    {
        if(!app.Installed)
        {
            Ask(T("Обновить Portable","Update Portable"),
                T("Выберите untypo.exe в папке Portable. Обновим файлы на месте и сохраним копию прежней версии.",
                  "Choose untypo.exe in your Portable folder. Setup will update the files there and back up the old version."),
                T("Выбрать untypo.exe","Choose untypo.exe"),PickPortable);
            return;
        }
        if(CanUpgradeManager())
        {
            Ask(T("Обновить установщик?","Update the installer?"),
                T("У вас уже есть Untypo ","You already have Untypo ")+version+
                T(". Заменим только установщик. Приложение, настройки и версия для отката сохранятся.",
                  ". Only Setup will change. Your app, preferences and previous version will be kept."),
                T("Обновить","Update"),async ()=>{
                    await Change(T("Обновляем установщик…","Updating Setup…"),()=>UpgradeManager(app));
                    RefreshState();
                    Status(T("Установщик обновлён. Теперь можно проверить GitHub.","Setup updated. You can now check GitHub."));
                });
            return;
        }
        await FindUpdate(null);
    }

    async Task PickPortable()
    {
        var dialog=new OpenFileDialog{Title=T("Выберите Untypo Portable","Choose Untypo Portable"),
            Filter="Untypo Portable|untypo.exe",CheckFileExists=true,Multiselect=false};
        if(dialog.ShowDialog(this)!=true) return;
        var path=dialog.FileName;
        Status(T("Проверяем Portable…","Checking Portable…"));
        Portable selected;
        try { selected=await Task.Run(()=>Portable.Select(path)); }
        catch(Exception e) when(e is IOException || e is InvalidDataException || e is UnauthorizedAccessException)
        {
            Status(T("Выберите untypo.exe из полной распакованной копии Portable.",
                     "Choose untypo.exe from a complete, extracted Portable folder."),true);
            return;
        }
        if(!closed) OfferPortable(selected);
    }

    internal void OfferPortable(Portable selected)
    {
        RefreshState();
        if(!Feed.Newer(version,selected.Version))
        {
            Ask(T("Portable уже обновлён","Portable is up to date"),
                T("Текущая версия ","Current version ")+selected.Version+"\n"+selected.Root+"\n\n"+
                T("В этом установщике нет более новой версии. Проверить обновления на GitHub?",
                  "This installer has no newer version. Check GitHub for updates?"),
                T("Проверить на GitHub","Check GitHub"),()=>FindUpdate(selected));
            return;
        }
        OfferUpdate(selected,null);
    }

    void OfferUpdate(Portable selected,Feed feed)
    {
        var target=feed?.Version ?? version;
        string details=(selected?.Version ?? app.Active)+"   →   "+target+"\n"+(selected?.Root??app.Root);
        if(selected!=null) details+=T("\n\nРезервная копия останется рядом с untypo.exe.",
            "\n\nA backup will be kept next to untypo.exe.");
        if(feed!=null) details+="\n\nGitHub   ·   SHA-256\n"+feed.Sha;
        Ask(selected!=null ? T("Обновить Portable?","Update Portable?") : T("Обновить Untypo?","Update Untypo?"),
            details,T("Обновить до ","Update to ")+target,async ()=>{
                if(!QuitBeforeChange()) return;
                Payload package=null;
                if(feed!=null)
                {
                    Status(T("Загружаем и проверяем архив…","Downloading and checking the archive…"));
                    package=await feed.DownloadAsync();
                    if(closed || !QuitBeforeChange()) return;
                }
                if(selected==null) { await Apply(package); return; }
                await Change(T("Обновляем Portable…","Updating Portable…"),()=>selected.Update(package??Payload.Read()));
                Status(T("Настройки сохранены.","Your settings were kept."));
                Ask(T("Portable обновлён","Portable updated"),
                    T("Версия ","Version ")+target+"\n"+selected.Root+"\n\n"+
                    T("Копия рядом с приложением","Backup in the app folder")+"\n"+Path.GetFileName(selected.Backup),
                    T("Готово","Done"),()=>{Close();return Task.CompletedTask;});
                Button("Back").Content=T("Назад","Back");
            });
    }

    async Task FindUpdate(Portable selected)
    {
        Status(T("Проверяем версии на GitHub…","Checking GitHub releases…"));
        var current=selected?.Version ?? app.Active;
        string baseline=Feed.Newer(version,current) ? version : current;
        var feed=await Feed.FindAsync(baseline);
        if(closed) return;
        if(feed==null)
        {
            Status(T("На GitHub нет подходящей версии новее ","No compatible release on GitHub is newer than ")+baseline+".");
            return;
        }
        RefreshState();
        OfferUpdate(selected,feed);
    }

    void Rollback()
    {
        string previous=app.Previous;
        if(previous==null || !QuitBeforeChange()) return;
        if(!Runtime.Ready(previous))
        {
            Ask(T("Нужен .NET 8","This version needs .NET 8"),
                T("Для старой версии нужен .NET 8 Desktop Runtime x64.",
                    "The previous release requires .NET 8 Desktop Runtime x64."),
                T("Открыть сайт Microsoft","Open Microsoft"),()=>{
                    Process.Start(Runtime.Download);return Task.CompletedTask;
                });
            return;
        }
        Ask(T("Вернуться к версии ","Return to version ")+previous+"?",
            T("Настройки сохранятся. Текущую версию можно будет вернуть.",
                "Your settings will be kept. You can restore this version later."),
            T("Откатить","Roll back"),async ()=>{
                if(!QuitBeforeChange() || previous!=app.Previous) return;
                await Change(T("Возвращаем предыдущую версию…","Restoring previous version…"),app.Rollback);
                RefreshState();
                Status(T("Восстановлена версия ","Restored version ")+app.Active+".");
            });
    }

    void Uninstall()
    {
        if(!app.Installed || !QuitBeforeChange()) return;
        if(string.Equals(Self,app.Manager,StringComparison.OrdinalIgnoreCase))
        {
            // Windows locks the running manager. Use an external copy for confirmation.
            string temp=Path.Combine(Path.GetTempPath(),"Untypo-maintenance-"+Guid.NewGuid().ToString("N")+".exe");
            File.Copy(Self,temp);
            Process.Start(temp,"--uninstall");
            Close();
            return;
        }
        Ask(T("Удалить Untypo?","Uninstall Untypo?"),
            T("Приложение и его ярлыки будут удалены. Настройки, словари и черновики останутся на компьютере.",
                "This removes the app and its shortcuts. Your settings, dictionaries and drafts will stay on this PC."),
            T("Удалить","Uninstall"),async ()=>{
                if(!QuitBeforeChange()) return;
                await Change(T("Удаляем Untypo…","Removing Untypo…"),()=>{app.Remove();Windows.Unregister(app);});
                CloseAfterChange();
            });
    }
}
