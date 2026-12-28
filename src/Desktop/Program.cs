namespace Untypo.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        using var instance = new Mutex(true, @"Local\untypo.desktop", out bool first);
        ApplicationConfiguration.Initialize();
        if (!first)
        {
            Loc.Initialize(Preferences.Load(out _).Language);
            if (StartupBadge.ShowOnce(true)) Application.Run();
            return;
        }
        var settings = Preferences.Load(out bool invalid);
        Loc.Initialize(settings.Language);
        if (!invalid && args is ["--chats"]) settings.EnableChats();
        using var workbench = new Workbench(settings, invalid);
        workbench.StartTray();
        if (args.Length == 0 && !invalid && Preferences.FirstRun)
            workbench.BeginInvoke(workbench.Welcome);
        else StartupBadge.ShowOnce(false);
        Application.Run();
    }
}
