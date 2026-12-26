using System.Runtime.InteropServices;
using Untypo.Writing;

namespace Untypo.Desktop;

// Standard controls for the functional build. All operations also have a keyboard path.
internal static class Ui
{
    public static TableLayoutPanel Stack(params (Control Control, float Weight)[] rows)
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length,
            Padding = new Padding(10), AutoScroll = true
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < rows.Length; i++)
        {
            var (control, weight) = rows[i];
            grid.RowStyles.Add(weight > 0 ? new RowStyle(SizeType.Percent, weight) : new RowStyle(SizeType.AutoSize));
            control.Dock = DockStyle.Fill;
            control.TabIndex = i;
            grid.Controls.Add(control, 0, i);
        }
        return grid;
    }

    public static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        row.Controls.AddRange(controls);
        return row;
    }

    public static Label Note(string text) => new()
    {
        Text = text, AutoSize = true, UseMnemonic = false, Padding = new Padding(0, 6, 0, 6)
    };

    public static Button Btn(string title, Action click)
    {
        var b = new Button { Text = title, AutoSize = true, Padding = new Padding(5, 2, 5, 2), UseVisualStyleBackColor = true };
        b.Click += (_, _) => click();
        return b;
    }

    public static TextBox Area(string name, string label, string text = "") => new()
    {
        Name = name, AccessibleName = label, Multiline = true, MaxLength = 65536,
        HideSelection = false, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true,
        Text = text.ReplaceLineEndings(), MinimumSize = new Size(100, 56)
    };

    public static bool Copy(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        try { Clipboard.SetText(value); return true; }
        catch (ExternalException) { return false; }
    }

    public static string Title(ActionKind kind) => kind switch
    {
        ActionKind.Shorten => "Сократить", ActionKind.Expand => "Развернуть",
        ActionKind.Formal => "Сделать официальнее", ActionKind.Casual => "Сделать разговорнее",
        ActionKind.Synonym => "Подобрать синоним", ActionKind.Thought => "Оформить мысль",
        ActionKind.ReplyYes => "Согласиться", ActionKind.ReplyNo => "Отказаться",
        ActionKind.ReplyClarify => "Уточнить", ActionKind.ReplyLater => "Перенести",
        ActionKind.Proofread => "Исправить ошибки", ActionKind.Translate => "Перевести RU ↔ EN",
        ActionKind.Continue => "Продолжить", ActionKind.Summarize => "Выделить главное",
        ActionKind.Explain => "Объяснить проще", ActionKind.Soften => "Смягчить",
        ActionKind.Confident => "Написать увереннее", ActionKind.Check => "Проверить смысл",
        ActionKind.Combine => "Собрать из фрагментов", _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
