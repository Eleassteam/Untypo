using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Untypo.Setup;

internal sealed class Payload
{
    internal readonly string Version, Sha;
    internal readonly byte[] Bytes;
    internal Payload(string version, byte[] bytes, string sha)
    {
        Version = version;
        Bytes = bytes;
        Sha = sha.ToLowerInvariant();
        if (Hash(bytes) != Sha || !Feed.Valid(version)) throw new InvalidDataException("SHA-256 / version");
    }

    internal static string Hash(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    internal static string EmbeddedVersion()
    {
        using var info = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("build"));
        string version=info.ReadLine();
        return Feed.Valid(version) ? version : throw new InvalidDataException("build");
    }

    internal static Payload Read()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var info = new StreamReader(assembly.GetManifestResourceStream("build"));
        using var data = assembly.GetManifestResourceStream("portable");
        using var reader = new BinaryReader(data);
        return new Payload(info.ReadLine(), reader.ReadBytes(checked((int)data.Length)), info.ReadLine());
    }
}

// Each build lives in a new folder. The only commit is an atomic pointer replacement.
// Settings and personal files are outside this root, including for the portable edition.
internal sealed class Deployment
{
    // Keep the exact order used for fingerprints in Preview.8 through Preview.10.
    static readonly string[] Legacy = {
        "untypo.exe", "untypo.dll", "untypo.deps.json", "untypo.runtimeconfig.json",
        "Untypo.Localization.dll", "Untypo.Writing.dll", "Untypo.Rules.dll",
        "ru/Untypo.Localization.resources.dll", "LICENSE", "NOTICE",
        "RELEASE_NOTES.md", "RELEASE_NOTES.ru.md", "THIRD_PARTY_NOTICES.md"
    };
    static readonly string[] Standalone = {
        "untypo.exe", "LICENSE", "NOTICE", "RELEASE_NOTES.md", "RELEASE_NOTES.ru.md",
        "THIRD_PARTY_NOTICES.md", "DOTNET-LICENSE.txt", "DOTNET-THIRD-PARTY-NOTICES.txt", "WINDOWSDESKTOP-LICENSE.txt"
    };
    internal static bool Bundled(string version) => !Feed.Newer("0.9.0-preview.0", version);
    internal static string[] Files(string version) => Bundled(version) ? Standalone : Legacy;

    internal readonly string Root;
    string State => Path.Combine(Root, "installed.txt");
    internal string Manager => Path.Combine(Root, "UntypoSetup.exe");
    internal Deployment(string root) => Root = Path.GetFullPath(root);
    internal bool Installed => File.Exists(State);
    internal string Active => Current().FirstOrDefault()?.Split(' ')[0];
    internal string Previous => Current().Skip(1).FirstOrDefault()?.Split(' ')[0];
    internal string Executable => Path.Combine(DirectoryOf(Current().First()), "untypo.exe");
    string DirectoryOf(string row) => Path.Combine(Root, row.Split(' ')[1]);

    internal static void RejectLink(string name)
    {
        if ((File.GetAttributes(name) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Reparse point");
    }

    string[] Current()
    {
        if (!Installed) return Array.Empty<string>();
        RejectLink(Root);
        RejectLink(State);
        var rows = File.ReadAllLines(State);
        if (rows.Length is < 1 or > 2) throw new InvalidDataException("installed.txt");
        foreach (string row in rows)
        {
            string[] fields = row.Split(' ');
            if (fields.Length != 3 || !Feed.Valid(fields[0]) ||
                !Regex.IsMatch(fields[1], @"\A[a-f0-9]{32}\z") || !Regex.IsMatch(fields[2], @"\A[a-f0-9]{64}\z"))
                throw new InvalidDataException("installed.txt");
        }
        if (rows.Length == 2 && DirectoryOf(rows[0]) == DirectoryOf(rows[1]))
            throw new InvalidDataException("Duplicate build");
        return rows;
    }

    internal static string Fingerprint(string dir, string version)
    {
        RejectLink(dir);
        if (!Bundled(version)) RejectLink(Path.Combine(dir, "ru"));
        using var sha = SHA256.Create();
        string hashes = string.Concat(Files(version).Select(name =>
        {
            string path = Path.Combine(dir, name);
            RejectLink(path);
            using var stream = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }));
        return Payload.Hash(Encoding.ASCII.GetBytes(hashes));
    }

    internal void Verify(string row)
    {
        var fields = row.Split(' ');
        if (Fingerprint(DirectoryOf(row), fields[0]) != fields[2]) throw new InvalidDataException("SHA-256");
    }

    internal void VerifyActive() => Verify(Current().First());

    internal static void Extract(Payload package, string dir)
    {
        if (Payload.Hash(package.Bytes) != package.Sha) throw new InvalidDataException("SHA-256");
        using var zip = new ZipArchive(new MemoryStream(package.Bytes), ZipArchiveMode.Read);
        var files = Files(package.Version);
        bool bundled = Bundled(package.Version);
        // Reject extra files, aliases, missing dependencies and traversal before writing anything.
        if (zip.Entries.Count != files.Length || files.Any(name => zip.GetEntry(name) == null)
            || zip.Entries.Any(e => e.Length < 1 || e.Length > (bundled && e.FullName == "untypo.exe" ? 256 : 16) * 1024 * 1024))
            throw new InvalidDataException("ZIP");
        Directory.CreateDirectory(bundled ? dir : Path.Combine(dir, "ru"));
        foreach (string name in files)
        {
            var entry = zip.GetEntry(name);
            using var input = entry.Open();
            using var file = new FileStream(Path.Combine(dir, name), FileMode.CreateNew, FileAccess.Write);
            input.CopyTo(file);
            file.Flush(true);
            if (file.Length != entry.Length) throw new InvalidDataException("ZIP");
        }
        string binary = bundled ? "untypo.exe" : "untypo.dll";
        string version = FileVersionInfo.GetVersionInfo(Path.Combine(dir, binary)).ProductVersion;
        if (version?.Split('+')[0] != package.Version) throw new InvalidDataException(binary);
    }

    void Commit(params string[] rows)
    {
        string temp = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                var bytes = Encoding.UTF8.GetBytes(string.Join("\n", rows));
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (Installed) File.Replace(temp, State, null);
            else File.Move(temp, State);
        }
        finally { File.Delete(temp); }
    }

    internal void Apply(Payload package, Action register = null)
    {
        Directory.CreateDirectory(Root);
        RejectLink(Root);
        string[] prior = Current();
        if (prior.Length == 0 && Directory.EnumerateFileSystemEntries(Root).Any())
            throw new InvalidDataException("Installation directory not empty");
        string id = Guid.NewGuid().ToString("N");
        string dir = Path.Combine(Root, id);
        string source = Assembly.GetExecutingAssembly().Location;
        string staged = dir + ".tmp", backup = dir + ".bak";
        bool copied = false;
        bool replaced = false;
        try
        {
            Extract(package, dir);
            string row = package.Version + " " + id + " " + Fingerprint(dir, package.Version);
            if (!File.Exists(Manager))
            {
                File.Copy(source, Manager);
                copied = true;
            }
            RejectLink(Manager);
            // An external Setup must upgrade the launcher too. The Preview.10
            // launcher cannot validate or start a standalone installation.
            if (!copied && !string.Equals(source, Manager, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(source, staged);
                File.Replace(staged, Manager, backup);
                replaced = true;
            }
            register?.Invoke();
            Commit(new[] { row }.Concat(prior.Take(1)).ToArray());
        }
        catch
        {
            if (replaced) File.Replace(backup, Manager, null);
            if (copied) File.Delete(Manager);
            File.Delete(staged);
            RemoveBuild(dir, package.Version);
            throw;
        }
        if (replaced) File.Delete(backup);
        if (prior.Length == 2) RemoveBuild(DirectoryOf(prior[1]), prior[1].Split(' ')[0]);
    }

    internal void Rollback()
    {
        var rows = Current();
        if (rows.Length != 2) throw new InvalidDataException("No backup");
        Verify(rows[1]);
        Commit(rows[1], rows[0]);
    }

    static void EmptyOnly(string dir)
    {
        if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
            Directory.Delete(dir);
    }

    internal static void RemoveBuild(string dir, string version)
    {
        if (!Directory.Exists(dir)) return;
        RejectLink(dir);
        string ru = Path.Combine(dir, "ru");
        if (!Bundled(version) && Directory.Exists(ru)) RejectLink(ru);
        foreach (string name in Files(version)) File.Delete(Path.Combine(dir, name));
        if (!Bundled(version)) EmptyOnly(ru);
        EmptyOnly(dir);
    }

    internal void Remove()
    {
        var rows = Current();
        if (rows.Length == 0) return;
        foreach (string row in rows) RemoveBuild(DirectoryOf(row), row.Split(' ')[0]);
        File.Delete(Manager);
        File.Delete(State);
        EmptyOnly(Root);
    }
}
