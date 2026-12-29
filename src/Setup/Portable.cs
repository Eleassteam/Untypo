using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Untypo.Setup;

// Only a user-selected copy. No discovery, system registration or app launch.
internal sealed class Portable
{
    internal string Version { get; }
    internal string Root { get; }
    internal string Backup { get; private set; }
    readonly string fingerprint;

    Portable(string root, string version, string digest)
    {
        Root = root;
        Version = version;
        fingerprint = digest;
    }

    // Preview builds shipped multiple DLLs next to the app. Only retire those
    // files when the entire build matches an original archive, in Deployment order.
    static bool OriginalPreview(string version, string digest) => version switch
    {
        "0.7.0-preview.8" => digest == "71d89caf6353a78358af8cedf158ce205a5813231c41403c12a903c4f98492aa",
        "0.7.0-preview.9" => digest == "05673169a9ec5b4d410e6246e0ca72f4347ec75a4ecaa793e942617fd3ca356c",
        "0.7.0-preview.10" => digest == "c35e5616381116ef9f5b0788830119e4f5e5031008dc63cb11b564dec018b5fe" ||
                              digest == "aabdb9244b8769f9a98854f46d8ea9a6197e3b5aee9c636b99bd2ed1085cbde5",
        _ => false
    };

    static void CheckPath(string root)
    {
        var parents = new Stack<string>();
        for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent)
            parents.Push(dir.FullName);
        string managed = Windows.Default.Root;
        foreach (string dir in parents)
        {
            Deployment.RejectLink(dir);
            if (dir.Equals(managed,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Managed install");
        }
        // A launcher next to the chosen folder can simply be a downloaded Setup.
        var parent = Directory.GetParent(root);
        if (parent == null || File.Exists(Path.Combine(root,"installed.txt")) ||
            File.Exists(Path.Combine(parent.FullName,"installed.txt")))
            throw new InvalidDataException("Managed install");
    }

    internal static Portable Select(string pathToUntypoExe)
    {
        if (string.IsNullOrWhiteSpace(pathToUntypoExe) || !Path.IsPathRooted(pathToUntypoExe))
            throw new InvalidDataException("untypo.exe");
        string path = Path.GetFullPath(pathToUntypoExe);
        if (path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !Path.GetFileName(path).Equals("untypo.exe",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("untypo.exe");
        string root = Path.GetDirectoryName(path);
        CheckPath(root);
        Deployment.RejectLink(path);
        var info = FileVersionInfo.GetVersionInfo(path);
        string version = info.ProductVersion?.Split('+')[0];
        if (info.ProductName != "untypo" || info.OriginalFilename != "untypo.dll" || !Feed.Valid(version))
            throw new InvalidDataException("Untypo Portable");
        string digest;
        try { digest = Deployment.Fingerprint(root,version); }
        catch (FileNotFoundException e) { throw new InvalidDataException("Incomplete Portable",e); }
        catch (DirectoryNotFoundException e) { throw new InvalidDataException("Incomplete Portable",e); }
        bool valid = Deployment.Bundled(version)
            ? new FileInfo(path).Length >= 32 * 1024 * 1024 &&
              File.ReadLines(Path.Combine(root,"NOTICE")).FirstOrDefault() == "Untypo"
            : OriginalPreview(version,digest);
        if (!valid)
            throw new InvalidDataException("Untypo Portable");
        return new Portable(root, version, digest);
    }

    internal void Update(Payload package)
    {
        if (!Deployment.Bundled(package.Version) || !Feed.Newer(package.Version,Version))
            throw new InvalidDataException("Portable version");
        CheckPath(Root);
        string id = Guid.NewGuid().ToString("N");
        string stage = Path.Combine(Root, ".untypo-" + id);
        string backup = Path.Combine(Root, "Untypo-backup-" + Version + "-" + id.Substring(0,8));
        if (Directory.Exists(stage) || Directory.Exists(backup)) throw new IOException("Portable backup");
        var undo = new Stack<Action>();
        void Move(string from, string to, string name)
        {
            string source = Path.Combine(from,name), dest = Path.Combine(to,name);
            Deployment.RejectLink(source);
            File.Move(source,dest); // Never overwrite files created by someone else.
            undo.Push(() => File.Move(dest,source));
        }

        try
        {
            Deployment.Extract(package, stage);
            // The user may have changed the selection's contents while confirming.
            var current = Select(Path.Combine(Root,"untypo.exe"));
            if (current.Version != Version || current.fingerprint != fingerprint)
                throw new InvalidDataException("Portable changed");
            var incoming = Deployment.Files(package.Version);
            var old = Deployment.Files(Version);
            foreach (string name in incoming.Except(old))
                if (File.Exists(Path.Combine(Root,name)) || Directory.Exists(Path.Combine(Root,name)))
                    throw new InvalidDataException(name);
            Directory.CreateDirectory(backup);
            Deployment.RejectLink(backup);
            if (!Deployment.Bundled(Version))
            {
                string ru = Path.Combine(backup,"ru");
                Directory.CreateDirectory(ru);
                Deployment.RejectLink(ru);
            }
            try
            {
                // Retire the old executable first and expose the new one last.
                foreach (string name in old) Move(Root,backup,name);
                foreach (string name in incoming.Reverse()) Move(stage,Root,name);
                Backup = backup;
            }
            catch
            {
                while (undo.Count != 0) undo.Pop()();
                if (!Deployment.Bundled(Version)) Directory.Delete(Path.Combine(backup,"ru"));
                Directory.Delete(backup);
                throw;
            }
        }
        finally { Deployment.RemoveBuild(stage,package.Version); }
    }
}
