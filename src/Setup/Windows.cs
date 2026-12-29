using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace Untypo.Setup;

internal static class Runtime
{
    internal const string Download = "https://dotnet.microsoft.com/download/dotnet/8.0";
    static bool Has(string root, string framework, string dll)
    {
        string dir = Path.Combine(root, "shared", framework);
        return Directory.Exists(dir) && Directory.EnumerateDirectories(dir, "8.0.*")
            .Any(path => Version.TryParse(Path.GetFileName(path), out var version)
                && version.Major == 8 && version.Minor == 0 && File.Exists(Path.Combine(path, dll)));
    }

    internal static bool FoundAt(string root) => !string.IsNullOrEmpty(root) &&
        File.Exists(Path.Combine(root, "dotnet.exe")) &&
        Has(root, "Microsoft.WindowsDesktop.App", "System.Windows.Forms.dll") &&
        Has(root, "Microsoft.NETCore.App", "System.Private.CoreLib.dll");

    internal static bool Ready(string version)
    {
        if (Deployment.Bundled(version)) return true;
        using var local = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var key = local.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64");
        return FoundAt((string)key?.GetValue("InstallLocation")) ||
               FoundAt(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet"));
    }
}

internal static class Windows
{
    const string RegistryEntry = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Untypo";
    static string Menu => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Untypo");
    internal static Deployment Default => new Deployment(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Untypo"));

    internal static void Links(string menu, string manager, bool add)
    {
        if (add) Directory.CreateDirectory(menu);
        if (!Directory.Exists(menu)) return;
        if ((File.GetAttributes(menu) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Start menu");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        foreach (string name in new[] { "Untypo", "Untypo Setup" })
        {
            string path = Path.Combine(menu, name + ".lnk");
            dynamic shortcut = shell.CreateShortcut(path);
            if (File.Exists(path) && !string.Equals(shortcut.TargetPath, manager, StringComparison.OrdinalIgnoreCase))
            {
                if (add) throw new IOException(path);
                continue;
            }
            if (add)
            {
                shortcut.TargetPath = manager;
                shortcut.Arguments = name == "Untypo" ? "--launch" : "";
                shortcut.WorkingDirectory = Path.GetDirectoryName(manager);
                shortcut.Save();
            }
            else File.Delete(path);
        }
        if (!add && !Directory.EnumerateFileSystemEntries(menu).Any()) Directory.Delete(menu);
    }

    static string Command(string path) => "\"" + path + "\" --uninstall";

    internal static void Register(Deployment install)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RegistryEntry);
        string command = Command(install.Manager);
        if (key.GetValue("UninstallString") is string prior && prior != command)
            throw new IOException("Untypo");
        Links(Menu, install.Manager, true);
        key.SetValue("DisplayName", "Untypo");
        key.SetValue("DisplayIcon", install.Manager);
        key.SetValue("InstallLocation", install.Root);
        key.SetValue("Publisher", "Eleassteam");
        key.SetValue("NoModify", 1);
        key.SetValue("NoRepair", 1);
        key.SetValue("UninstallString", command);
    }

    internal static void Unregister(Deployment install)
    {
        Links(Menu, install.Manager, false);
        if ((string)Registry.GetValue(@"HKEY_CURRENT_USER\" + RegistryEntry, "UninstallString", null) == Command(install.Manager))
            Registry.CurrentUser.DeleteSubKey(RegistryEntry, false);
    }

    internal static bool Running()
    {
        if (!Mutex.TryOpenExisting(@"Local\untypo.desktop", out var app)) return false;
        app.Dispose();
        return true;
    }

    internal static void Launch(Deployment install)
    {
        install.VerifyActive();
        Process.Start(new ProcessStartInfo(install.Executable)
        {
            WorkingDirectory = Path.GetDirectoryName(install.Executable), UseShellExecute = false
        });
    }
}
