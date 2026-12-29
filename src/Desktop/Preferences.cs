using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Untypo.Rules;

namespace Untypo.Desktop;

internal sealed class Preferences
{
    public bool PersonalAuto { get; set; }
    public bool LearnPatterns { get; set; }
    public Dictionary<string,int> PatternCounts { get; set; } = new();
    public string Topics { get; set; } = "";
    public string CustomTopic { get; set; } = "";
    public bool Automatic { get; set; } = true;
    public bool AutoLayout { get; set; } = true;
    public bool FollowLayout { get; set; }
    public bool External { get; set; }
    public bool AllApps { get; set; }
    public bool Browsers { get; set; }
    // Only legacy profiles without a Codex switch inherit the previous all-editors grant.
    private bool? codex;
    public bool CodexTyping { get => codex ?? AllApps; set => codex = value; }
    public CorrectionMode Mode { get; set; }
    public CorrectionMode? TelegramMode { get; set; }
    public CorrectionMode? DiscordMode { get; set; }
    public CorrectionMode? CodexMode { get; set; }
    public CorrectionMode? BrowserMode { get; set; }
    public CorrectionMode? EditorMode { get; set; }

    internal CorrectionMode For(ChatTarget target) => (target.App switch
    {
        Messenger.Telegram => TelegramMode, Messenger.Discord => DiscordMode,
        Messenger.Browser => BrowserMode, _ => target.Codex ? CodexMode : EditorMode
    }) ?? Mode;
    internal static bool IsCodex(string process) => process.ToLowerInvariant() is "codex" or "chatgpt";
    internal static bool FirstRun => !File.Exists(PathName);
    public bool DictionaryOnly { get; set; }
    public bool ShowHints { get; set; } = true;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool GeneralTyping => AllApps || Browsers || CodexTyping;
    public bool TelegramTyping { get; set; }
    public bool DiscordTyping { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ChatTyping => TelegramTyping || DiscordTyping;
    public void EnableChats() => TelegramTyping = DiscordTyping = true;
    public Messenger? ChatFor(string process)
    {
        if (TelegramTyping && process.Equals("Telegram", StringComparison.OrdinalIgnoreCase)) return Messenger.Telegram;
        if (DiscordTyping && process.Equals("Discord", StringComparison.OrdinalIgnoreCase)) return Messenger.Discord;
        return null;
    }
    public bool Hotkeys { get; set; }
    internal bool ClearStored { get; set; }
    public bool SaveDraft { get; set; }
    public bool SavePockets { get; set; }
    public bool Recent { get; set; } = true;
    public string GrammarFolder { get; set; } = "";
    public bool KeepDrafts { get; set; }
    public string Applications { get; set; } = "notepad";
    public string Model { get; set; } = "";
    public string Style { get; set; } = "";
    public string Styles { get; set; } = "";
    public string StyleFor(string process)
    {
        foreach (var line in Styles.Split('\n'))
        {
            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && string.Equals(parts[0], process, StringComparison.OrdinalIgnoreCase))
                return parts[1];
        }
        return Style;
    }

    // Empty means follow Windows UI language; otherwise "ru" or "en".
    public string Language { get; set; } = "";
    public string Ignored { get; set; } = "";
    public string Snippets { get; set; } = "/спс=Спасибо большое!\r\n/brb=be right back";

    private static string PathName => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "untypo", "settings.json");

    private static bool Browser(string name) => name is "chrome" or "msedge" or "firefox" or "brave"
        or "opera" or "vivaldi" or "browser" or "chromium" or "waterfox" or "librewolf" or "zen" or "arc";

    private static bool Excluded(string name) => name is "" or "conhost" or "windowsterminal" or "cmd"
        or "powershell" or "pwsh" or "mintty" or "bitwarden" or "1password" or "dashlane" or "lastpass"
        or "protonpass" or "credentialuibroker" or "logonui" or "consent" or "mstsc" or "keepass"
        or "keepassxc" or "explorer" or "searchhost" or "untypo";

    // Existing per-app grants never silently expand to background UI Automation.
    public Messenger? EditorFor(string process)
    {
        string name = process.ToLowerInvariant();
        if (name is "telegram" or "discord") return ChatFor(name);
        if (Excluded(name)) return null;
        if (IsCodex(name)) return CodexTyping ? Messenger.Editor : null;
        if (Browser(name)) return Browsers ? Messenger.Browser : null;
        return AllApps ? Messenger.Editor : null;
    }

    public bool Allows(string process)
    {
        string name = process.ToLowerInvariant();
        if (Excluded(name)) return false;
        if (IsCodex(name)) return CodexTyping;
        if (Browser(name) || name is "telegram" or "discord") return false;
        if (External && Words(Applications).Any(app => app.Equals(process, StringComparison.OrdinalIgnoreCase)
            || app.Equals(process + ".exe", StringComparison.OrdinalIgnoreCase))) return true;
        return AllApps;
    }

    private static string[] Words(string list) => list.Split([' ', ',', ';', '\t', '\n', '\r'],
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool TrySnippets(string lines, out Dictionary<string,string> snippets)
    {
        snippets = new(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !Regex.IsMatch(parts[0], @"^(?:/[\p{L}0-9_-]{1,50}|[\p{L}]{1,40})$") ||
                parts[1].Length is 0 or > 2000 || !snippets.TryAdd(parts[0], parts[1])) return false;
        }
        return true;
    }

    public void Apply(CorrectionEngine engine)
    {
        engine.PersonalAuto = LearnPatterns && PersonalAuto;
        engine.Profile = LearnPatterns ? new TypoProfile(PatternCounts) : null;
        engine.Mode = Mode;
        engine.AutoLayout = AutoLayout;
        engine.DictionaryOnly = DictionaryOnly;
        engine.Ignored = CorrectionEngine.ParseIgnored(Ignored);
        TrySnippets(Snippets, out var parsed);
        engine.Snippets = new(StringComparer.OrdinalIgnoreCase);
        engine.Personal = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (word, replacement) in parsed)
        {
            var destination = word.StartsWith('/') ? engine.Snippets : engine.Personal;
            destination.Add(word, replacement);
        }
        engine.ProtectedTerms.Clear();
        engine.ProtectedTerms.UnionWith(TopicPacks.Words(Topics,CustomTopic));
    }

    public static Preferences Load(out bool error)
    {
        error = false;
        try
        {
            if (!File.Exists(PathName)) return new();
            var data = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(PathName));
            if (data is not { GrammarFolder: not null, Model: not null, Applications: not null, Style: not null, Styles: not null, Ignored: not null,
                Snippets: not null } || !TrySnippets(data.Snippets, out _)) throw new JsonException();
            if (data.Topics==null || data.CustomTopic==null || data.Topics.Length>128) throw new JsonException();
            if (data.CustomTopic.Length>0) TopicPacks.Parse(data.CustomTopic);
            data.PatternCounts=new TypoProfile(data.PatternCounts).Snapshot();
            return data;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException)
        {
            error = true;
            return new();
        }
    }

    internal bool Remember(string word, string? replacement, Func<bool> save)
    {
        if (word.Length is 0 or > 40 || !word.All(char.IsLetter)) return false;
        var old = (Ignored, Snippets);
        if (replacement == null)
        {
            if (CorrectionEngine.ParseIgnored(Ignored).Contains(word)) return true;
            Ignored = (Ignored + " " + word).Trim();
        }
        else
        {
            if (replacement.Length is 0 or > 40 || !replacement.All(char.IsLetter) ||
                CorrectionEngine.ParseIgnored(Ignored).Contains(word)) return false;
            Snippets = (Snippets.TrimEnd() + "\r\n" + word + "=" + replacement).TrimStart();
        }
        if (Ignored.Length <= 65536 && Snippets.Length <= 65536 && TrySnippets(Snippets, out _) && save()) return true;
        (Ignored, Snippets) = old;
        return false;
    }

    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
            File.WriteAllText(PathName + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(PathName + ".tmp", PathName, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
