using System;
using System.IO;
using System.Linq;
using Untypo.Setup;

internal static class PortableTests
{
    internal static void Run(string test, Payload payload, Payload first, Action<bool,string> check)
    {
        void Reject(Action action,string reason)
        {
            try { action(); }
            catch (InvalidDataException) { check(true,reason); return; }
            throw new Exception("Accepted " + reason);
        }

        string root = Path.Combine(test,"Portable набор");
        string exe = Path.Combine(root,"untypo.exe");
        string user = Path.Combine(root,"user.txt");
        string state = Path.Combine(test,"installed.txt");
        Deployment.Extract(first,root);
        File.WriteAllText(user,"keep");
        var selected = Portable.Select(exe);
        check(selected.Version == first.Version && selected.Root == root, "identify Portable by executable and package");
        Reject(() => selected.Update(first), "refuse to reinstall the same Portable");
        Reject(() => Portable.Select(user), "reject a different selection");
        File.WriteAllText(state,"managed");
        Reject(() => Portable.Select(exe), "reject a managed build directory");
        File.Delete(state);
        string license = Path.Combine(root,"LICENSE");
        File.Move(license,license+".saved");
        Reject(() => Portable.Select(exe), "reject incomplete Portable archives");
        File.Move(license+".saved",license);
        File.Move(exe,exe+".original");
        File.Copy(typeof(PortableTests).Assembly.Location,exe);
        Reject(() => Portable.Select(exe), "reject another application renamed untypo.exe");
        File.Delete(exe);
        File.Move(exe+".original",exe);
        if (Feed.Newer(payload.Version,first.Version))
        {
            var collision = Path.Combine(root,"DOTNET-LICENSE.txt");
            if (!Deployment.Bundled(first.Version))
            {
                File.WriteAllText(Path.Combine(root,"ru","extra.txt"),"keep");
                File.WriteAllText(collision,"user-owned");
                Reject(() => selected.Update(payload), "preserve unrelated files with incoming names");
                check(File.ReadAllText(collision)=="user-owned", "colliding document unchanged");
                File.Delete(collision);
            }
            string notice = Path.Combine(root,"NOTICE");
            var bytes = File.ReadAllBytes(notice);
            File.AppendAllText(notice,"changed");
            Reject(() => selected.Update(payload), "refuse Portable changed after selection");
            File.WriteAllBytes(notice,bytes);
            string before=Deployment.Fingerprint(root,first.Version);
            bool failed=false;
            using (File.Open(notice,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                try { selected.Update(payload); }
                catch (IOException) { failed=true; }
            }
            check(failed && selected.Backup==null && Deployment.Fingerprint(root,first.Version)==before &&
                Directory.GetDirectories(root,"Untypo-backup-*").Length==0, "restore all moved files after sharing violation");
            if(Untypo.Setup.Windows.Running()) selected.Update(payload);
            else SetupUiTests.UpdateCopy(new Deployment(Path.Combine(test,"not-installed")),selected,check);
            check(Portable.Select(Path.Combine(selected.Backup,"untypo.exe")).Version==first.Version &&
                Deployment.Fingerprint(selected.Backup,first.Version)==before,"intact Portable backup");
            check(Deployment.Files(first.Version).Except(Deployment.Files(payload.Version))
                .All(name=>!File.Exists(Path.Combine(root,name))), "retire legacy Portable binaries");
            if (!Deployment.Bundled(first.Version))
                check(File.ReadAllText(Path.Combine(root,"ru","extra.txt"))=="keep","keep user files in old language folders");
            Reject(() => Portable.Select(exe).Update(first), "refuse Portable downgrade");
        }
        check(Portable.Select(exe).Version==payload.Version && File.ReadAllText(user)=="keep"
            && !File.Exists(Path.Combine(root,"installed.txt")) && !File.Exists(Path.Combine(root,"UntypoSetup.exe"))
            && !Directory.EnumerateDirectories(root,".untypo-*").Any(),"standalone Portable keeps extra files and stays unregistered");
    }
}
