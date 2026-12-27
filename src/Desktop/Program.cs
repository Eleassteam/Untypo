namespace Untypo.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        using var instance = new Mutex(true, @"Local\untypo.desktop", out bool first);
        if (!first) return;
        ApplicationConfiguration.Initialize();
        var settings = Preferences.Load(out bool invalid);
        using var workbench = new Workbench(settings, invalid);
        workbench.StartTray();
        Application.Run();
    }
}
