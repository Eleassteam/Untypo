using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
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
        string test = Path.Combine(Path.GetTempPath(), "Untypo setup тест " + Guid.NewGuid().ToString("N"));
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
            Check(!Runtime.FoundAt(test) && Runtime.Ready(), "missing and installed Desktop Runtime x64");
            Check(Feed.Newer("0.7.0-preview.10", "0.7.0-preview.9")
                && !Feed.Newer("0.7.0-preview.9", "0.7.0-preview.10")
                && Feed.Newer("0.7.0", "0.7.0-preview.9")
                && !Feed.Newer("0.7.0-preview.9", "0.7.0"), "numeric prerelease order and stable promotion");

            string release = @"[{""tag_name"":""v0.7.0-preview.9"",""draft"":false,""assets"":[{""name"":""Untypo-Portable-0.7.0-preview.9-x64.zip"",""digest"":""sha256:" + payload.Sha + @"""}]}]";
            Check(Feed.Select(release, "0.7.0-preview.8").Sha == payload.Sha
                && Feed.Select(release, "0.7.0-preview.9") == null, "only a newer Windows release is offered");
            Check(Feed.Select(release.Replace("false", "true"), "0.6.0") == null
                && Feed.Select(release.Replace("sha256:", "x:"), "0.6.0") == null
                && Feed.Select(release.Replace("x64", "arm64"), "0.6.0") == null, "no drafts, wrong architecture or missing checksums");

            Application.EnableVisualStyles();
            foreach (bool ru in new[] { false, true })
            {
                using (var form = new SetupForm(install, ru))
                {
                    form.CreateControl();
                    form.ShowInTaskbar=false;
                    form.Opacity=0;
                    form.Show();
                    Application.DoEvents();
                    form.PerformLayout();
                    using (var bmp = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new Rectangle(Point.Empty,form.Size));
                        if (args.Contains("--shots")) bmp.Save(Path.GetFullPath(ru ? "Setup-ru.png" : "Setup-en.png"));
                    }
                    Check(form.Controls.OfType<Button>().All(b => b.Right <= form.ClientSize.Width
                        && b.Bottom <= form.ClientSize.Height && b.Width >= TextRenderer.MeasureText(b.Text, b.Font).Width),
                        (ru ? "RU" : "EN") + " install actions fit the window");
                }
            }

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
                first = Path.GetFileName(older).Contains("0.7.0-preview.9-")
                    ? new Payload("0.7.0-preview.9", zip, "17e90b1c0009e0333667ee5941cf40712e342b0348b67d9656064d05c605a646")
                    : new Payload("0.7.0-preview.8", zip, "3cdac199fa3f51dc5e6cd1eff801d708b1acdb593095dfa4e602d3395e1a4a05");
            }
            install.Apply(first);
            Check(install.Active == first.Version && install.Previous == null && File.Exists(install.Executable), "clean install");
            string menu=Path.Combine(test,"Start menu");
            Untypo.Setup.Windows.Links(menu,install.Manager,true);
            Check(Directory.GetFiles(menu,"*.lnk").Length==2,"temporary Windows shortcuts");
            Untypo.Setup.Windows.Links(menu,install.Manager,false);
            Check(!Directory.Exists(menu),"remove Windows shortcuts");
            string oldExe = install.Executable;
            install.Apply(payload);
            var fresh = new Deployment(root);
            string currentExe = fresh.Executable;
            Check(oldExe != currentExe && fresh.Active == payload.Version && fresh.Previous == first.Version
                && File.Exists(oldExe) && File.Exists(currentExe), "side-by-side update survives restart");
            Reject(() => fresh.Apply(new Payload(payload.Version, damaged, payload.Sha)), "bad update cannot replace active build");
            Check(fresh.Executable == currentExe, "failed update preserves pointer");
            string backup = oldExe + ".backup";
            File.Move(oldExe, backup);
            File.WriteAllText(oldExe, "damage");
            Reject(() => fresh.Rollback(), "refuse damaged rollback files");
            File.Delete(oldExe);
            File.Move(backup, oldExe);
            fresh.Rollback();
            Check(fresh.Executable == oldExe && fresh.Active == first.Version && fresh.Previous == payload.Version, "rollback activates intact previous version");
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
