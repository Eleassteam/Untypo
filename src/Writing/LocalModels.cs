using System.Text.Json;
using System.Text.RegularExpressions;

namespace Untypo.Writing;

internal static class LocalModels
{
    // Even a loopback Ollama server can proxy a cloud model or a local alias of one.
    internal static bool IsCandidate(string name) =>
        name.Length is > 0 and <= 160
        && !name.Contains("cloud", StringComparison.OrdinalIgnoreCase)
        && !name.Contains("embed", StringComparison.OrdinalIgnoreCase)
        && Regex.IsMatch(name, @"\A[a-zA-Z0-9][a-zA-Z0-9_.-]*(?:/[a-zA-Z0-9][a-zA-Z0-9_.-]*)*(?::[a-zA-Z0-9][a-zA-Z0-9_.-]*)?\z");

    internal static string[] Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array)
            return [];

        var available = new List<string>();
        foreach (var item in models.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                item.TryGetProperty("remote_host", out _) || item.TryGetProperty("remote_model", out _) ||
                !item.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String ||
                !item.TryGetProperty("size", out var size) || size.ValueKind != JsonValueKind.Number ||
                !size.TryGetInt64(out var bytes) || bytes <= 0) continue;

            var id = name.GetString()!;
            if (IsCandidate(id)) available.Add(id);
        }
        return available.ToArray();
    }
}
