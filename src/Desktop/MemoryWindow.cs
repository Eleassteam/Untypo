using Untypo.Writing;
using static Untypo.Desktop.Ui;

namespace Untypo.Desktop;

internal sealed class MemoryWindow : Form
{
    public string? Pick { get; private set; }
    public bool Combine { get; private set; }

    public MemoryWindow(Scratchbook book, bool history)
    {
        Graphite(this);
        Text = history ? "untypo  /  Версии черновика" : "untypo  /  Карманы";
        MinimumSize = new Size(500, 410);
        ClientSize = new Size(650, 450);
        StartPosition = FormStartPosition.CenterParent;
        var items = new ListBox
        {
            AccessibleName = history ? "Версии" : "Фрагменты", IntegralHeight = false,
            SelectionMode = history ? SelectionMode.One : SelectionMode.MultiExtended
        };
        var preview = Area("Preview", "Выбранный текст");
        items.BackColor = preview.BackColor;
        items.ForeColor = preview.ForeColor;
        items.BorderStyle = BorderStyle.FixedSingle;
        preview.ReadOnly = true;
        var hint = Note(history ? "Сверху последняя версия. Восстановление можно отменить." :
            "Выберите несколько фрагментов с Ctrl. Они соединятся в порядке добавления.");
        void RefreshList()
        {
            items.Items.Clear();
            foreach (string text in book.Items)
            {
                var title = text.ReplaceLineEndings(" ").Trim();
                items.Items.Add(title.Length > 80 ? title[..80] + "…" : title);
            }
            if (items.Items.Count > 0) items.SelectedIndex = 0;
            else { preview.Clear(); hint.Text = history ? "Версий пока нет." : "Перетащите текст в список или добавьте выделение из редактора."; }
        }
        items.SelectedIndexChanged += (_, _) => preview.Text = string.Join("\r\n\r\n",
            items.SelectedIndices.Cast<int>().OrderDescending().Select(i => book.Items[i].ReplaceLineEndings()));
        if (!history)
        {
            items.AllowDrop = true;
            items.DragEnter += DragText;
            items.DragDrop += (_, e) =>
            {
                if (e.Data?.GetData(DataFormats.UnicodeText) is string text) { book.Remember(text); RefreshList(); }
            };
        }
        void SelectText(bool combine)
        {
            if (preview.TextLength == 0) return;
            Pick = preview.Text; Combine = combine;
            DialogResult = DialogResult.OK;
        }
        var primary = Btn(history ? "Восстановить" : "Вставить", () => SelectText(false));
        var join = Btn("Собрать в капсуле", () => SelectText(true));
        join.Visible = !history;
        var remove = Btn("Удалить", () =>
        {
            foreach (int i in items.SelectedIndices.Cast<int>().OrderDescending().ToArray()) book.Remove(i);
            RefreshList();
        });
        var clear = Btn("Очистить", () => { book.Clear(); RefreshList(); });
        var copy = Btn("Копировать", () => hint.Text = Copy(preview.Text) ? "Скопировано." : "Не удалось скопировать.");
        var close = Btn("Закрыть", Close);
        CancelButton = close;
        AcceptButton = primary;
        items.DoubleClick += (_, _) => SelectText(false);
        Controls.Add(Stack((hint, 0), (items, 45), (preview, 55), (Row(primary, join, copy, remove, clear, close), 0)));
        RefreshList();
    }

    public static void DragText(object? sender, DragEventArgs e)
        => e.Effect = e.Data?.GetDataPresent(DataFormats.UnicodeText) == true ? DragDropEffects.Copy : DragDropEffects.None;
}
