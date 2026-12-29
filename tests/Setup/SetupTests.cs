using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using Untypo.Setup;

// Compile with the same sources and payload as Setup. No shell integration or real profile changes.
static class SetupTests
{
    static int count;
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
        Console.WriteLine("PASS " + reason);
        count++;
    }

    static void Reject(Action call, string reason)
    {
        try { call(); }
        catch (InvalidDataException) { Check(true, reason); return; }
        throw new Exception("accepted " + reason);
    }

    [STAThread] static int Main(string[] args)
    {
        // WScript.Shell.CreateShortcut needs a path representable in the Windows ANSI code page.
        // Keep exercising Cyrillic paths on machines that support them, and Unicode for Portable below.
        var ansi = System.Text.Encoding.Default;
        string sample = ansi.GetString(ansi.GetBytes("тест")) == "тест" ? "тест" : "test";
        string test = Path.Combine(Path.GetTempPath(), "Untypo setup " + sample + " " + Guid.NewGuid().ToString("N"));
        Console.WriteLine("Windows shortcut fixture code page: " + ansi.CodePage);
        try
        {
            Directory.CreateDirectory(test);
            string root = Path.Combine(test, "Programs", "Untypo");
            string settings = Path.Combine(test, "untypo", "settings.json");
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            File.WriteAllText(settings, "synthetic data");
            var install = new Deployment(root);
            var payload = Payload.Read();
            var bytes = payload.Bytes;
            Check(!install.Installed && bytes.Length > 1000, "setup embeds an offline package");
            Check(Payload.Hash(bytes) == payload.Sha, "embedded package digest matches the build output");
            Check(!Runtime.FoundAt(test), "no runtime installed in the sandbox");
            Check(Deployment.Bundled(payload.Version) && Runtime.Ready(payload.Version) && !Deployment.Bundled("0.7.0-preview.10"),
                "only legacy versions require a system runtime");
            Check(Feed.Newer("0.7.0-preview.10", "0.7.0-preview.9")
                && !Feed.Newer("0.7.0-preview.9", "0.7.0-preview.10")
                && Feed.Newer("0.7.0", "0.7.0-preview.9")
                && !Feed.Newer("0.7.0-preview.9", "0.7.0"), "numeric prerelease order and stable promotion");

            string release = @"[{""tag_name"":""v0.7.0-preview.9"",""draft"":false,""assets"":[{""name"":""Untypo-Portable-0.7.0-preview.9-x64.zip"",""digest"":""sha256:" + payload.Sha + @"""}]}]";
            Check(Feed.Select(release, "0.7.0-preview.8").Sha == payload.Sha
                && Feed.Select(release, "0.7.0-preview.9") == null, "only a newer Windows release is offered");
            Check(Feed.Select(release.Replace("false", "true"), "0.7.0-preview.8") == null
                && Feed.Select(release.Replace("sha256:", "x:"), "0.7.0-preview.8") == null
                && Feed.Select(release.Replace("x64", "arm64"), "0.7.0-preview.8") == null, "no drafts, wrong architecture or missing checksums");
            string stable = release.Replace("0.7.0-preview.9", "0.9.0");
            string flagged = stable.Replace("\"draft\":false", "\"prerelease\":true");
            string future = release.Replace("0.7.0-preview.9", "1.0.0-preview.1");
            Check(Feed.Select(future, "0.9.0") == null && Feed.Select(flagged, "0.8.0") == null,
                "stable installs ignore preview tags and GitHub prerelease flags");
            Check(Feed.Select(future.TrimEnd(']') + "," + stable.TrimStart('['), "0.8.0")?.Version == "0.9.0"
                && Feed.Select(stable, "0.7.0-preview.10")?.Version == "0.9.0", "select stable upgrade across channels");
            using (var bundle = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
                Check(bundle.GetEntry("untypo.exe")?.Length > 32 * 1024 * 1024 && bundle.GetEntry("DOTNET-LICENSE.txt") != null
                    && bundle.GetEntry("untypo.runtimeconfig.json") == null, "standalone Windows x64 bundle with runtime notices");

            System.Threading.SynchronizationContext.SetSynchronizationContext(
                new System.Windows.Threading.DispatcherSynchronizationContext());
            bool shots=args.Contains("--shots");
            foreach(bool ru in new[]{true,false})
                SetupUiTests.Run(install,ru,"install",shots,Check);

            byte[] damaged = (byte[])bytes.Clone();
            damaged[5] ^= 1;
            Reject(() => install.Apply(new Payload(payload.Version, damaged, payload.Sha)), "bad SHA-256 before staging");
            Reject(() => install.Apply(new Payload("3.9.1", bytes, payload.Sha)), "package version differs from release tag");
            using (var stream = new MemoryStream())
            {
                stream.Write(bytes, 0, bytes.Length);
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, true)) zip.CreateEntry("../escape");
                byte[] extra = stream.ToArray();
                Reject(() => install.Apply(new Payload(payload.Version, extra, Payload.Hash(extra))), "path traversal entry");
            }
            Check(!install.Installed && !File.Exists(Path.Combine(root, "escape")), "invalid package never becomes active");

            string older = args.FirstOrDefault(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
            Payload first = payload;
            if (older != null)
            {
                var zip = File.ReadAllBytes(older);
                first = Path.GetFileName(older) switch
                {
                    "Untypo-Portable-0.7.0-preview.10-x64.zip" => new Payload("0.7.0-preview.10", zip, "c4b1e7bff126562cb136c895888d79c1c9527ed01d3ec9fe4631a15e32881db2"),
                    "Untypo-Portable-0.7.0-preview.9-x64.zip" => new Payload("0.7.0-preview.9", zip, "17e90b1c0009e0333667ee5941cf40712e342b0348b67d9656064d05c605a646"),
                    "Untypo-Portable-0.7.0-preview.8-x64.zip" => new Payload("0.7.0-preview.8", zip, "3cdac199fa3f51dc5e6cd1eff801d708b1acdb593095dfa4e602d3395e1a4a05"),
                    _ => throw new InvalidDataException("Unknown preview ZIP")
                };
            }
            PortableTests.Run(test,payload,first,Check);
            install.Apply(first);
            if(Feed.Newer(payload.Version,first.Version))
                foreach(bool ru in new[]{true,false}) SetupUiTests.Run(install,ru,"upgrade",shots,Check);
            Check(install.Active == first.Version && install.Previous == null && File.Exists(install.Executable), "clean install");
            string menu=Path.Combine(test,"Start menu");
            Untypo.Setup.Windows.Links(menu,install.Manager,true);
            Check(Directory.GetFiles(menu,"*.lnk").Length==2,"temporary Windows shortcuts");
            Untypo.Setup.Windows.Links(menu,install.Manager,false);
            Check(!Directory.Exists(menu),"remove Windows shortcuts");
            string oldExe = install.Executable;
            File.WriteAllText(install.Manager, "old setup");
            bool registered = false;
            Reject(() => install.Apply(payload, () => { registered = true; throw new InvalidDataException("registration"); }), "registration failure");
            Check(registered && install.Executable == oldExe && File.ReadAllText(install.Manager) == "old setup", "old manager and pointer survive failed upgrade");
            install.Apply(payload);
            var fresh = new Deployment(root);
            Check(Payload.Hash(File.ReadAllBytes(fresh.Manager)) == Payload.Hash(File.ReadAllBytes(Application.ExecutablePath)),
                "new manager replaces legacy setup");
            fresh.VerifyActive();
            foreach(bool ru in new[]{true,false}) SetupUiTests.Run(fresh,ru,"installed",shots,Check);
            string oldSetup=args.FirstOrDefault(f=>f.EndsWith(".exe",StringComparison.OrdinalIgnoreCase));
            if(oldSetup!=null)
            {
                File.Copy(oldSetup,fresh.Manager,true);
                SetupUiTests.UpdateCopy(fresh,null,Check);
            }
            string currentExe = fresh.Executable;
            Check(oldExe != currentExe && fresh.Active == payload.Version && fresh.Previous == first.Version
                && File.Exists(oldExe) && File.Exists(currentExe), "side-by-side update survives restart");
            var smoke = new ProcessStartInfo(currentExe, "--self-test") { UseShellExecute = false, WorkingDirectory = test };
            smoke.EnvironmentVariables["DOTNET_ROOT_X64"] = smoke.EnvironmentVariables["DOTNET_ROOT"] = test;
            smoke.EnvironmentVariables["DOTNET_MULTILEVEL_LOOKUP"] = "0";
            smoke.EnvironmentVariables["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = Path.Combine(test, "native");
            using (var process = Process.Start(smoke))
                Check(process.WaitForExit(30000) && process.ExitCode == 0, "standalone starts offline with Russian resources, WPF, WinForms and rules");
            Reject(() => fresh.Apply(new Payload(payload.Version, damaged, payload.Sha)), "bad update cannot replace active build");
            Check(fresh.Executable == currentExe, "failed update preserves pointer");
            string backup = oldExe + ".backup";
            File.Move(oldExe, backup);
            File.WriteAllText(oldExe, "damage");
            Reject(() => fresh.Rollback(), "refuse damaged rollback files");
            File.Delete(oldExe);
            File.Move(backup, oldExe);
            fresh.Rollback();
            fresh.VerifyActive();
            Check(fresh.Executable == oldExe && fresh.Active == first.Version && fresh.Previous == payload.Version, "rollback activates intact previous version");
            fresh.Rollback();
            fresh.VerifyActive();
            Check(fresh.Executable == currentExe, "restore standalone after rollback");
            fresh.Rollback();
            fresh.Apply(payload);
            Check(!File.Exists(currentExe), "oldest managed build retired");
            fresh.Remove();
            Check(!Directory.Exists(root), "clean uninstall");
            Check(File.ReadAllText(settings) == "synthetic data", "settings survive install, update, rollback and removal");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "user.txt"), "kept");
            Reject(() => fresh.Apply(payload), "unmanaged target is not claimed");
            Check(File.Exists(Path.Combine(root, "user.txt")), "unrelated data survives");

            if (args.Contains("--online"))
            {
                var item = Feed.FindAsync("0.7.0-preview.7").GetAwaiter().GetResult();
                Check(item != null, "GitHub release discovery");
                var archive = item.DownloadAsync().GetAwaiter().GetResult();
                Check(Payload.Hash(archive.Bytes) == item.Sha, "GitHub ZIP matches published digest");
            }
            Console.WriteLine("Setup: " + count + " passed");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (Directory.Exists(test)) Directory.Delete(test, true); }
    }
}
