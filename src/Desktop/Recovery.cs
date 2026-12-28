using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Untypo.Desktop;

internal sealed class Recovery(string directory)
{
    internal static Recovery Default() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "untypo", "workspace"));

    private static bool Recoverable(Exception ex) => ex is IOException or UnauthorizedAccessException
        or CryptographicException or InvalidDataException;

    internal bool Load(Preferences prefs, Scratchbook clips, out string draft)
    {
        bool ok = true;
        string Read(string key)
        {
            try
            {
                var file = new FileInfo(Path.Combine(directory,key+".bin"));
                if (!file.Exists) return "";
                if (file.Length > 400000) throw new InvalidDataException();
                var raw = ProtectedData.Unprotect(File.ReadAllBytes(file.FullName),
                    Encoding.UTF8.GetBytes(key),DataProtectionScope.CurrentUser);
                string text = Encoding.UTF8.GetString(raw);
                if (text.Length > 65536 || text.Contains('\0')) throw new InvalidDataException();
                return text;
            }
            catch (Exception ex) when (Recoverable(ex)) { ok=false; return ""; }
        }
        draft = prefs.SaveDraft ? Read("draft") : "";
        if (prefs.SavePockets)
            for (int i=29; i>=0; i--) clips.Remember(Read("clip"+i));
        return ok;
    }

    internal bool Save(Preferences prefs, string draft, Scratchbook clips) =>
        SaveDraft(prefs.SaveDraft ? draft : "") & SavePockets(prefs.SavePockets ? clips.Local : []);

    private bool retryDraft, retryPockets;

    internal (bool Draft, bool Pockets) ApplySettings(Preferences previous, Preferences next,
        string draft, Scratchbook clips)
    {
        // A saved preference can already be off when deletion previously failed.
        if (retryDraft || previous.SaveDraft != next.SaveDraft || next.ClearStored && !next.SaveDraft)
            retryDraft = !SaveDraft(next.SaveDraft ? draft : "");
        if (retryPockets || previous.SavePockets != next.SavePockets || next.ClearStored && !next.SavePockets)
            retryPockets = !SavePockets(next.SavePockets ? clips.Local : []);
        return (!retryDraft,!retryPockets);
    }

    internal bool SavePockets(IEnumerable<string> clips)
    {
        var list = clips.Take(30).ToArray();
        bool ok=true;
        for (int i=29;i>=0;i--) ok &= Write("clip"+i, i<list.Length ? list[i] : "");
        return ok;
    }

    internal bool SaveDraft(string draft) => Write("draft",draft);

    private static bool Delete(string path)
    {
        try { File.Delete(path); return true; }
        catch (DirectoryNotFoundException) { return true; }
        catch (Exception ex) when (Recoverable(ex)) { return false; }
    }

    private bool Write(string key, string value)
    {
        string file = Path.Combine(directory,key+".bin");
        string temp = file+".tmp";
        try
        {
            if (value.Length == 0) return Delete(temp) & Delete(file);
            var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(value),
                Encoding.UTF8.GetBytes(key), DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(directory);
            using (var output = new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None))
            {
                output.Write(bytes);
                output.Flush(true);
            }
            File.Move(temp,file,true);
            return true;
        }
        catch (Exception ex) when (Recoverable(ex)) { return false; }
    }
}
