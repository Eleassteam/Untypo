using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Untypo.Rules;

namespace Untypo.Desktop;

// Whitelist only. Import stages changes for review and never grants application access.
internal static class LocalTools
{
    internal const int MaxBytes = 1024 * 1024;
    private sealed record Profile(int Version, string Language, bool Automatic, bool Layout, bool Follow,
        bool DictionaryOnly, bool Hints, CorrectionMode Mode, CorrectionMode? Telegram, CorrectionMode? Discord,
        CorrectionMode? Codex, CorrectionMode? Browser, CorrectionMode? Editor, string? Ignored, string? Snippets);
    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter<CorrectionMode>(allowIntegerValues:false) }
    };

    internal static string Export(Preferences p, bool personal = false) => JsonSerializer.Serialize(
        new Profile(1,p.Language,p.Automatic,p.AutoLayout,p.FollowLayout,p.DictionaryOnly,p.ShowHints,
            p.Mode,p.TelegramMode,p.DiscordMode,p.CodexMode,p.BrowserMode,p.EditorMode,
            personal ? p.Ignored : null, personal ? p.Snippets : null),Format);

    internal static Preferences Import(string text, Preferences current)
    {
        if (text.Length > MaxBytes) throw new InvalidDataException();
        var p = JsonSerializer.Deserialize<Profile>(text,Format);
        if (p == null || p.Version != 1 || p.Language is not ("" or "ru" or "en" or "auto") ||
            p.Ignored?.Length > 65536 || p.Snippets?.Length > 65536 ||
            (p.Ignored == null) != (p.Snippets == null) ||
            p.Ignored?.Contains('\0') == true || p.Snippets?.Contains('\0') == true ||
            p.Snippets != null && !Preferences.TrySnippets(p.Snippets,out _)) throw new InvalidDataException();
        using var doc = JsonDocument.Parse(text);
        foreach (string key in new[]{"Automatic","Layout","Follow","DictionaryOnly","Hints","Mode"})
            if (!doc.RootElement.TryGetProperty(key,out _)) throw new InvalidDataException();
        var next = JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(current))!;
        next.Language = p.Language;
        next.Automatic = p.Automatic;
        next.AutoLayout = p.Layout;
        next.FollowLayout = p.Follow;
        next.DictionaryOnly = p.DictionaryOnly;
        next.ShowHints = p.Hints;
        next.Mode = p.Mode;
        next.TelegramMode = p.Telegram;
        next.DiscordMode = p.Discord;
        next.CodexMode = p.Codex;
        next.BrowserMode = p.Browser;
        next.EditorMode = p.Editor;
        next.Ignored = p.Ignored ?? current.Ignored;
        next.Snippets = p.Snippets ?? current.Snippets;
        return next;
    }

    internal static readonly string[] Apps = ["Untypo", "Telegram", "Discord", "Codex / ChatGPT", "Firefox", "Chrome", "Edge", "Notepad"];
    internal static readonly string[] Categories = ["BadEdit", "MissedEdit", "BadLayout", "BadHint", "BadUndo", "Slow"];
    // Only explicitly entered example text. Never inspect running windows or include paths.
    internal static string BuildVersion => typeof(Workbench).Assembly.GetCustomAttributes(false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().First().InformationalVersion.Split('+')[0];
    internal static string Report(int app, int category, Preferences? prefs=null,
        string? example=null, string? expected=null, string? actual=null)
    {
        prefs ??= new();
        var status = LanguageReview.Detect(prefs.GrammarFolder);
        var mode = (app switch { 1=>prefs.TelegramMode, 2=>prefs.DiscordMode, 3=>prefs.CodexMode,
            4 or 5 or 6=>prefs.BrowserMode, 7=>prefs.EditorMode, _=>null }) ?? prefs.Mode;
        string[] examples = ["новая таска", "севодня → сегодня", "ghbdtn → привет",
            "she have → she has", "teh cat → the cat → teh cat", "превет мир"];
        string version=BuildVersion;
        return JsonSerializer.Serialize(new { Product = "Untypo", Version = version, App = Apps[app],
            Windows = Environment.OSVersion.Version.ToString(), Mode = mode, prefs.DictionaryOnly,
            Category = Categories[category], Synthetic = example ?? examples[category],
            Expected = expected ?? "", Actual = actual ?? "", JavaFound = status.Java,
            LanguageToolFound = status.Module, Language = Loc.Language },
            new JsonSerializerOptions(Format) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}
