using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;

namespace Untypo.Rules;

public sealed record TopicPack(string Name, string[] Words);

public static class TopicPacks
{
    public const int MaxBytes = 128 * 1024, MaxWords = 1024, MaxName = 48, MaxWord = 40;
    private static readonly char[] Separators = [' ', ',', '\r', '\n', '\t'];
    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin,UnicodeRanges.Cyrillic)
    };
    private static readonly Lazy<Dictionary<string,string[]>> Catalog = new(() =>
    {
        using var file = typeof(TopicPacks).Assembly.GetManifestResourceStream("topics.json")!;
        return JsonSerializer.Deserialize<Dictionary<string,string[]>>(file)!;
    });

    private static void CheckSize(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxBytes || Encoding.UTF8.GetByteCount(text) > MaxBytes)
            throw new FormatException();
    }

    private static TopicPack Validate(string name, string[] words)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > MaxName ||
            !Regex.IsMatch(name, @"\A[A-Za-zА-Яа-яЁё0-9 ._()-]+\z") ||
            words == null || words.Length is < 1 or > MaxWords) throw new FormatException();
        foreach (var word in words)
            if (word == null || word.Length is < 2 or > MaxWord || !word.Any(char.IsLetter) ||
                !Regex.IsMatch(word, @"\A[A-Za-zА-Яа-яЁё0-9]+(?:[-_][A-Za-zА-Яа-яЁё0-9]+)*\z"))
                throw new FormatException();
        return new(name.Trim(' '), words.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
    }

    public static TopicPack Create(string name, string words)
    {
        CheckSize(words);
        return Validate(name, words.Split(Separators,MaxWords+1,StringSplitOptions.RemoveEmptyEntries));
    }

    public static TopicPack Parse(string json)
    {
        CheckSize(json);
        try
        {
            using var doc = JsonDocument.Parse(json[0]=='\ufeff' ? json[1..] : json, new() { MaxDepth=2 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 3 ||
                !root.TryGetProperty("version",out var version) || version.GetDouble() != 1 ||
                !root.TryGetProperty("name",out var name) ||
                !root.TryGetProperty("words",out var words) || words.GetArrayLength() is < 1 or > MaxWords)
                throw new FormatException();
            return Validate(name.GetString()!, words.EnumerateArray().Select(w => w.GetString()!).ToArray());
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            throw new FormatException(null,ex);
        }
    }

    public static string Export(TopicPack pack)
    {
        var valid = Validate(pack.Name,pack.Words);
        return JsonSerializer.Serialize(new { version=1, name=valid.Name, words=valid.Words },Format);
    }

    public static string[] Words(string enabled, string customJson = "")
    {
        if (string.IsNullOrWhiteSpace(enabled)) return [];
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in enabled.Split(Separators,StringSplitOptions.RemoveEmptyEntries).Distinct())
        {
            if (key == "custom" && !string.IsNullOrEmpty(customJson)) result.UnionWith(Parse(customJson).Words);
            else if (Catalog.Value.TryGetValue(key,out var words)) result.UnionWith(words);
        }
        return result.ToArray();
    }
}
