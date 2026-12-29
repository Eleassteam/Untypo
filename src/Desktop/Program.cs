namespace Untypo.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Offline package smoke test. Never open the tray or touch a user's settings.
        if (args is ["--self-test"])
        {
            ApplicationConfiguration.Initialize();
            Loc.Initialize("ru");
            var options = new Preferences { Language="ru", Topics="development" };
            var rules = new Untypo.Rules.CorrectionEngine();
            options.Apply(rules);
            var panel = new TrayPanel(options,false,false);
            panel.Measure(new System.Windows.Size(panel.Width,panel.Height));
            using var box = new TextBox { Text="ghbdtn севодня" };
            Environment.ExitCode = Loc.T("CancelButton") == "Отмена" && panel.DesiredSize.Width>0 &&
                rules.ProtectedTerms.Count>0 && rules.CorrectMessage(box.Text)=="привет сегодня" ? 0 : 2;
            return;
        }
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
