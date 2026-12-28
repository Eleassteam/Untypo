using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using Untypo.Rules;

namespace Untypo.Desktop;

internal sealed record ReviewItem(TextEdit Edit, string Reason);

internal static class LanguageReview
{
    internal const int Limit = 12000;
    internal static (bool Java, bool Module) Detect(string? root = null) =>
        (Java() != null, File.Exists(Path.Combine(root ?? AppContext.BaseDirectory, "LanguageTool-6.5", "languagetool-commandline.jar")));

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
        var jar = Path.Combine(basePath ?? AppContext.BaseDirectory, "LanguageTool-6.5", "languagetool-commandline.jar");
        if (Java() is not { } java || !File.Exists(jar)) throw new FileNotFoundException();
        if (masked.Length > Limit) throw new ArgumentOutOfRangeException(nameof(masked));
        int balance = 0;
        foreach (var c in masked) balance += c is >= 'А' and <= 'я' or 'ё' or 'Ё' ? 1 :
            c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' ? -1 : 0;
        string language = balance >= 0 ? "ru" : "en-US";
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
