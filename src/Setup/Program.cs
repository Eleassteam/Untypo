using System;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Windows;

[assembly: AssemblyFileVersion("0.9.0.1")]

namespace Untypo.Setup;

internal static class Program
{
    [STAThread] static int Main(string[] args)
    {
        bool ru=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru";
        try
        {
            var app=Windows.Default;
            using var lease = new Mutex(false,@"Local\Untypo.Setup");
            if (!lease.WaitOne(4000)) return 1;
            try
            {
                if (args.Length==1 && args[0]=="--launch" && app.Installed && Runtime.Ready(app.Active))
                    Windows.Launch(app);
                else
                {
                    var form=new SetupForm(app,ru);
                    if (args.Length==1 && args[0]=="--uninstall") form.Loaded+=async (_,__)=>await form.RequestRemoval();
                    form.ShowDialog();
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
