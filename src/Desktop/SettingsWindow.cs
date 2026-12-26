using Untypo.Writing;
using static Untypo.Desktop.Ui;

namespace Untypo.Desktop;

internal sealed class SettingsWindow : Form
{
    public Preferences? Result { get; private set; }

    public SettingsWindow(Preferences current)
    {
        Text = "untypo  /  Настройки";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(560, 460);
        ClientSize = new Size(680, 570);
        static CheckBox Option(string title, bool on) => new() { AutoSize = true, Text = title, Checked = on };
        var auto = Option("Исправлять после пробела или знака препинания", current.Automatic);
        var layout = Option("Исправлять знакомые слова в неверной раскладке", current.AutoLayout);
        var drafts = Option("Хранить до 40 версий своего черновика до выхода", current.KeepDrafts);
        var external = Option("Разрешить доступ к полям других приложений", current.External);
        var keys = Option("Включить системные сочетания Ctrl + Alt", current.Hotkeys);
        var apps = new TextBox { Text = current.Applications, AccessibleName = "Разрешённые программы" };
        var ignore = Area("Ignored", "Исключения", current.Ignored);
        var snippets = Area("Snippets", "Сокращения", current.Snippets);
        var style = Area("Style", "Как писать", current.Style);
        style.MaxLength = 500;
        var styles = Area("Styles", "Стиль по программе", current.Styles);
        var model = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Модель", Width = 280 };
        model.Items.Add("Только правила");
        if (current.Model != "") model.Items.Add(current.Model);
        model.SelectedIndex = model.Items.Count - 1;
        var notice = Note("Настройки и словарь хранятся на этом компьютере.");
        var refresh = Btn("Найти модели", async () =>
        {
            notice.Text = "Проверяю локальную Ollama…";
            var found = await new Writer().ModelsAsync();
            if (IsDisposed) return;
            foreach (string name in found)
                if (!model.Items.Contains(name)) model.Items.Add(name);
            notice.Text = found.Length == 0 ? "Запустите Ollama с локальной текстовой моделью." : "Выберите модель и сохраните настройки.";
        });

        var tabs = new TabControl();
        void Page(string name, Control contents)
        {
            var page = new TabPage(name) { UseVisualStyleBackColor = true };
            page.Controls.Add(contents);
            tabs.TabPages.Add(page);
        }
        Page("Ввод", Stack((auto, 0), (layout, 0), (drafts, 0), (external, 0),
            (Note("Имена разрешённых программ через запятую, например notepad"), 0), (apps, 0),
            (Note("Автозамена в Edit и RichEdit. В остальных полях по команде читается только выделение. Не добавляйте программы с секретами."), 0),
            (keys, 0), (Note("Пробел открывает капсулу. B берёт текст из буфера. Z отменяет правку. J добавляет выделение в карман. P включает паузу и снимает её."), 0)));
        Page("Словарь", Stack((Note("Не менять эти слова. Разделяйте их пробелами."), 0), (ignore, 40),
            (Note("Свои замены и команды. По одной на строку. Например, гитхаб=GitHub или /спс=Спасибо большое!"), 0), (snippets, 60)));
        Page("Редактура", Stack((Note("Модель Ollama получает текст только по кнопке «Обработать». Для автозамены она не нужна."), 0),
            (Row(model, refresh), 0), (Note("Пожелания к стилю и примеры своих фраз, до 500 символов"), 0),
            (style, 50), (Note("Отдельный стиль по имени программы, по одному на строку. Например, notepad=Кратко и без жаргона"), 0),
            (styles, 50), (Note("Адрес локального сервера 127.0.0.1:11434. Проверьте ответ перед вставкой."), 0)));
        var cancel = Btn("Отмена", Close);
        CancelButton = cancel;
        var save = Btn("Сохранить", () =>
        {
            if (!Preferences.TrySnippets(snippets.Text, out _))
            {
                tabs.SelectedIndex = 1;
                notice.Text = "Проверьте формат слово=текст или /команда=текст и уберите повторы.";
                snippets.Focus();
                return;
            }
            var next = new Preferences
            {
                Automatic = auto.Checked, AutoLayout = layout.Checked, External = external.Checked,
                Hotkeys = keys.Checked, KeepDrafts = drafts.Checked, Applications = apps.Text,
                Snippets = snippets.Text, Ignored = ignore.Text, Style = style.Text, Styles = styles.Text,
                Model = model.SelectedIndex <= 0 ? "" : model.Text
            };
            if (!next.Save()) { notice.Text = "Нет доступа к папке настроек в LocalAppData."; return; }
            Result = next;
            DialogResult = DialogResult.OK;
        });
        Controls.Add(Stack((tabs, 100), (notice, 0), (Row(save, cancel), 0)));
    }
}
