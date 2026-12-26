using System.Text.RegularExpressions;
using Untypo.Writing;

namespace Untypo.Desktop;

internal sealed class Wheel
{
    private int axis, position, fraction;
    public (ActionKind Kind, int Level) Turn(int delta, bool shift, bool synonym)
    {
        int mode = synonym ? 2 : shift ? 1 : 0;
        if (axis != mode) { fraction = position = 0; axis = mode; }
        fraction += delta;
        position = Math.Clamp(position + fraction / 120, -3, 3);
        fraction %= 120;
        var action = mode switch
        {
            2 => ActionKind.Synonym,
            1 => position > 0 ? ActionKind.Formal : ActionKind.Casual,
            _ => position > 0 ? ActionKind.Expand : ActionKind.Shorten
        };
        return (action, Math.Abs(position));
    }

    public static ActionKind? Reply(int dx, int dy, int threshold)
    {
        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) < threshold) return null;
        if (Math.Abs(dx) > Math.Abs(dy)) return dx > 0 ? ActionKind.ReplyNo : ActionKind.ReplyClarify;
        return dy > 0 ? ActionKind.ReplyLater : ActionKind.ReplyYes;
    }
}

internal static class TextChecks
{
    public static string ToggleCase(string text) => new(text.Select(ch => char.IsUpper(ch)
        ? char.ToLowerInvariant(ch) : char.ToUpperInvariant(ch)).ToArray());

    public static string Inspect(string text, DateTime today)
    {
        var notes = new List<string>();
        var duplicate = Regex.Match(text, @"\b(\p{L}{2,})\s+\1\b", RegexOptions.IgnoreCase);
        if (duplicate.Success) notes.Add($"Повторяется слово «{duplicate.Groups[1].Value}».");
        string[] days = ["воскресенье", "понедельник", "вторник", "среду", "четверг", "пятницу", "субботу"];
        var match = Regex.Match(text, @"\b(завтра|сегодня|послезавтра)\b[\s,–—-]+(?:во?\s+)?(воскресенье|понедельник|вторник|сред[ау]|четверг|пятниц[ау]|суббот[ау])\b",
            RegexOptions.IgnoreCase);
        if (match.Success)
        {
            int offset = match.Groups[1].Value.ToLowerInvariant() switch { "завтра" => 1, "послезавтра" => 2, _ => 0 };
            var day = today.AddDays(offset);
            if (!match.Groups[2].Value.StartsWith(days[(int)day.DayOfWeek][..^1], StringComparison.OrdinalIgnoreCase))
                notes.Add($"Проверьте день недели. {day:dd.MM} — {day.ToString("dddd", new System.Globalization.CultureInfo("ru-RU"))}.");
        }
        if (Regex.IsMatch(text, @"\b(прикрепляю|вложени[ие]|прикрепил[аи]?)\b", RegexOptions.IgnoreCase))
            notes.Add("В сообщении упомянуто вложение. Проверьте, прикреплён ли файл.");
        var sums = Regex.Matches(text, @"\b\d+(?:[.,]\d+)?\s*(?:₽|руб\b|грн\b|₴|\$|€|USD\b|EUR\b)", RegexOptions.IgnoreCase)
            .Select(m => m.Value).Distinct().Take(3).ToArray();
        if (sums.Length > 1) notes.Add("В тексте разные суммы. Проверьте их перед отправкой.");
        return string.Join(Environment.NewLine, notes);
    }
}
