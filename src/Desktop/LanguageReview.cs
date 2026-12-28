using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using Untypo.Rules;

namespace Untypo.Desktop;

internal sealed record ReviewItem(TextEdit Edit, string Reason);

internal static class LanguageReview
{
    internal static bool Unavailable(Exception ex) => ex is IOException or InvalidOperationException or InvalidDataException
        or System.ComponentModel.Win32Exception or UnauthorizedAccessException or OperationCanceledException
        or JsonException or KeyNotFoundException or FormatException or OverflowException;
    internal const int Limit = 12000;
    private const string JarName = "languagetool-commandline.jar";
    private static string? Module(string? folder)
    {
        string root = string.IsNullOrWhiteSpace(folder) ? AppContext.BaseDirectory : folder;
        if (!Path.IsPathFullyQualified(root) || root.StartsWith(@"\\") || root.Contains('\0')) return null;
        var manual = Path.Combine(root, JarName);
        var standard = Path.Combine(root,"LanguageTool-6.5",JarName);
        return File.Exists(manual) ? manual : File.Exists(standard) ? standard : null;
    }
    internal static (bool Java, bool Module) Detect(string? root = null) => (Java() != null,Module(root) != null);

    // Keep offsets in UTF-16. Mask other-language sentences rather than launching
    // one JVM per fragment. A code-switch inside a sentence is handled by local rules.
    internal static IEnumerable<(string Language,string Text)> Fragments(string input)
    {
        var ru = input.ToCharArray();
        var en = input.ToCharArray();
        int start=0, latin=0, cyrillic=0;
        bool hasRu=false, hasEn=false;
        for (int i=0; i<input.Length; i++)
        {
            char c=input[i];
            if (c is >= 'А' and <= 'я' or 'ё' or 'Ё') cyrillic++;
            if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z') latin++;
            if (i+1<input.Length && c is not ('.' or '?' or '!' or '\r' or '\n' or ';')) continue;
            bool russian = cyrillic>=latin;
            if (russian && cyrillic>0) hasRu=true;
            if (!russian) hasEn=true;
            var other = russian ? en : ru;
            for (int j=start; j<=i; j++) if (!char.IsWhiteSpace(other[j])) other[j]=' ';
            start=i+1;
            latin=cyrillic=0;
        }
        if (hasRu) yield return ("ru",new string(ru));
        if (hasEn) yield return ("en-US",new string(en));
    }

    private static string? Java()
    {
        var home = Environment.GetEnvironmentVariable("JAVA_HOME");
        string[] paths = [
            Path.Combine(AppContext.BaseDirectory, "runtime", "bin", "java.exe"),
            home != null && Path.IsPathFullyQualified(home) ? Path.Combine(home, "bin", "java.exe") : "",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
                "Oracle", "Java", "java8path", "java.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                "Oracle", "Java", "javapath", "java.exe")];
        return paths.FirstOrDefault(File.Exists);
    }

    // CLI check is manual. The input is a pipe, never an argument, server request or temp file.
    internal static async Task<List<ReviewItem>> Check(string masked, CancellationToken token, string? basePath = null)
    {
        if (Module(basePath) is not { } jar || Java() is not { } java) throw new FileNotFoundException();
        if (masked.Length > Limit) throw new ArgumentOutOfRangeException(nameof(masked));
        var results = new List<ReviewItem>();
        foreach (var (language,text) in Fragments(masked))
        {
            var part = await Run(text,language,java,jar,token).ConfigureAwait(false);
            results.AddRange(part.Where(x => masked.AsSpan(x.Edit.Start,x.Edit.Before.Length).SequenceEqual(x.Edit.Before)));
        }
        return results;
    }

    private static async Task<List<ReviewItem>> Run(string masked,string language,string java,string jar,CancellationToken token)
    {
        var utf8 = new UTF8Encoding(false);
        var psi = new ProcessStartInfo(java)
        {
            WorkingDirectory = Path.GetDirectoryName(jar)!, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = utf8, StandardOutputEncoding = utf8, StandardErrorEncoding = utf8
        };
        foreach (string arg in new[] { "-Xmx512m", "-Dfile.encoding=UTF-8", "-jar", jar,
            "-l", language, "-c", "UTF-8", "--json", "-" }) psi.ArgumentList.Add(arg);
        token.ThrowIfCancellationRequested();
        using var process = Process.Start(psi) ?? throw new InvalidOperationException();
        using var stop = token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        });
        var output = process.StandardOutput.ReadToEndAsync(token);
        var errors = process.StandardError.ReadToEndAsync(token);
        await process.StandardInput.WriteAsync(masked.AsMemory(), token).ConfigureAwait(false);
        process.StandardInput.Close();
        await process.WaitForExitAsync(token).ConfigureAwait(false);
        await errors.ConfigureAwait(false);
        var json = await output.ConfigureAwait(false);
        if (process.ExitCode != 0) throw new InvalidDataException();
        return Parse(masked, json);
    }

    internal static List<ReviewItem> Parse(string text, string json)
    {
        using var data = JsonDocument.Parse(json);
        var results = new List<ReviewItem>();
        foreach (var m in data.RootElement.GetProperty("matches").EnumerateArray())
        {
            int start = m.GetProperty("offset").GetInt32(), len = m.GetProperty("length").GetInt32();
            if (len is <= 0 or > 60 || start < 0 || start > text.Length - len) continue;
            string original = text.Substring(start, len);
            if (original.Any(c => char.IsControl(c) || char.IsSurrogate(c) || char.IsDigit(c) ||
                "\ufffc/@#\\_<>`".Contains(c))) continue;
            // Validate UTF-16 offsets against the tool's own quoted context before proposing a write.
            var ctx = m.GetProperty("context");
            var at = ctx.GetProperty("offset").GetInt32();
            string around = ctx.GetProperty("text").GetString() ?? "";
            if (at < 0 || at > around.Length - len || around.Substring(at, len) != original) continue;
            var next = m.GetProperty("replacements").EnumerateArray()
                .Select(x => x.GetProperty("value").GetString())
                .FirstOrDefault(x => x is { Length: > 0 and <= 64 } && x != original &&
                    !x.Any(c => char.IsControl(c) || char.IsSurrogate(c) || c == '\ufffc'));
            if (next == null) continue;
            var reason = m.GetProperty("message").GetString() ?? "LanguageTool";
            results.Add(new(new(start, original, next), reason));
        }
        return results;
    }
}
