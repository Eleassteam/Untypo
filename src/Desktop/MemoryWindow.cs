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
        Text = history ? Loc.T("HistoryTitle") : Loc.T("PocketsTitle");
        MinimumSize = new Size(500, 410);
        ClientSize = new Size(650, 450);
        StartPosition = FormStartPosition.CenterParent;
        var items = new ListBox
        {
            IntegralHeight = false,
            SelectionMode = history ? SelectionMode.One : SelectionMode.MultiExtended
        };
        var preview = Area("Preview", Loc.T("SelectedTextLabel"));
        items.BackColor = preview.BackColor;
        items.ForeColor = preview.ForeColor;
        items.BorderStyle = BorderStyle.FixedSingle;
        preview.ReadOnly = true;
        var hint = Note("");
        string EmptyHint() => history ? Loc.T("NoVersions") : Loc.T("EmptyPockets");
        void RefreshList()
        {
            items.Items.Clear();
            foreach (string text in book.Items)
            {
                var title = text.ReplaceLineEndings(" ").Trim();
                items.Items.Add(title.Length > 80 ? title[..80] + "…" : title);
            }
            if (items.Items.Count > 0) items.SelectedIndex = 0;
            else { preview.Clear(); hint.Text = EmptyHint(); }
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
        var primary = Btn(history ? Loc.T("RestoreButton") : Loc.T("InsertButton"), () => SelectText(false));
        var join = Btn(Loc.T("CombineButton"), () => SelectText(true));
        join.Visible = !history;
        var remove = Btn(Loc.T("DeleteButton"), () =>
        {
            foreach (int i in items.SelectedIndices.Cast<int>().OrderDescending().ToArray()) book.Remove(i);
            RefreshList();
        });
        var clear = Btn(Loc.T("ClearButton"), () => { book.Clear(); RefreshList(); });
        var copy = Btn(Loc.T("CopyButton"), () => hint.Text = Copy(preview.Text) ? Loc.T("CopiedShort") : Loc.T("CopyFailed"));
        var close = Btn(Loc.T("CloseButton"), Close);
        CancelButton = close;
        AcceptButton = primary;
        items.DoubleClick += (_, _) => SelectText(false);
        Controls.Add(Stack((hint, 0), (items, 45), (preview, 55), (Row(primary, join, copy, remove, clear, close), 0)));
        void Localize()
        {
            Text = history ? Loc.T("HistoryTitle") : Loc.T("PocketsTitle");
            items.AccessibleName = history ? Loc.T("VersionsButton") : Loc.T("FragmentsLabel");
            preview.AccessibleName = Loc.T("SelectedTextLabel");
            hint.Text = items.Items.Count == 0 ? EmptyHint() : history ? Loc.T("HistoryHint") : Loc.T("PocketsHint");
            primary.Text = history ? Loc.T("RestoreButton") : Loc.T("InsertButton");
            join.Text = Loc.T("CombineButton");
            remove.Text = Loc.T("DeleteButton");
            clear.Text = Loc.T("ClearButton");
            copy.Text = Loc.T("CopyButton");
            close.Text = Loc.T("CloseButton");
            PerformLayout();
        }
        Loc.LanguageChanged += Localize;
        Disposed += (_, _) => Loc.LanguageChanged -= Localize;
        RefreshList();
        Localize();
    }

    public static void DragText(object? sender, DragEventArgs e)
        => e.Effect = e.Data?.GetDataPresent(DataFormats.UnicodeText) == true ? DragDropEffects.Copy : DragDropEffects.None;
}
