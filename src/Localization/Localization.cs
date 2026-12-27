using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[assembly: NeutralResourcesLanguage("en")]

namespace Untypo.Localization;

// Central UI localization. Add a language by dropping Strings.<code>.resx next to
// Strings.resx and adding <code> to SupportedLanguages. Neutral resources are
// English, so unsupported UI languages fall back to English automatically.
public static class Loc
{
    private static readonly ResourceManager Manager = new("Untypo.Localization.Strings", typeof(Loc).Assembly);
    private static readonly string[] supported = ["ru", "en"];

    public static IReadOnlyList<string> SupportedLanguages => supported;
    public static string Language { get; private set; } = "en";
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en");

    public static event Action? LanguageChanged;

    static Loc() => ApplyPreference("");

    public static string DetectWindowsLanguage() => ResolveCulture(CultureInfo.CurrentUICulture);

    public static string ResolveCulture(CultureInfo? culture)
    {
        string? two = culture?.TwoLetterISOLanguageName.ToLowerInvariant();
        return two != null && supported.Contains(two) ? two : "en";
    }

    // preference: "", "auto", or an explicit UI language code.
    public static string Resolve(string? preference)
    {
        if (string.IsNullOrWhiteSpace(preference) || preference.Trim().Equals("auto", StringComparison.OrdinalIgnoreCase))
            return DetectWindowsLanguage();
        try { return ResolveCulture(CultureInfo.GetCultureInfo(preference.Trim())); }
        catch (CultureNotFoundException) { return "en"; }
    }

    public static void Initialize(string? preference) => ApplyPreference(preference);

    public static void ApplyPreference(string? preference) => SetLanguage(Resolve(preference));

    public static void SetLanguage(string language)
    {
        Language = Resolve(language);
        Culture = CultureInfo.GetCultureInfo(Language);
        LanguageChanged?.Invoke();
    }

    public static string T(string key) => Manager.GetString(key, Culture) ?? key;

    public static string T(string key, params object?[] args) =>
        string.Format(Culture, Manager.GetString(key, Culture) ?? key, args);

    public static string NativeName(string code)
    {
        string name = CultureInfo.GetCultureInfo(code).NativeName;
        return name.Length == 0 ? code : char.ToUpper(name[0], CultureInfo.InvariantCulture) + name[1..];
    }

    // Public resource map used by tests to verify key parity and placeholders.
    public static IEnumerable<KeyValuePair<string, string>> Entries(CultureInfo culture)
    {
        var set = Manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        if (set == null) return [];
        return set.Cast<System.Collections.DictionaryEntry>()
            .Select(e => new KeyValuePair<string, string>((string)e.Key, (string)e.Value!)).ToArray();
    }

    // Exposed for XAML bindings through LocBridge and for source audits.
    public static string Format(string key, CultureInfo culture, params object?[] args) =>
        string.Format(culture, Manager.GetString(key, culture) ?? key, args);
}

public sealed class LocBridge : INotifyPropertyChanged
{
    private static readonly LocBridge shared = new();
    public static LocBridge Instance => shared;

    private LocBridge() => Loc.LanguageChanged += () =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    public string this[string key] => Loc.T(key);
    public event PropertyChangedEventHandler? PropertyChanged;
}
