using System.Drawing;
using Untypo.Desktop;
using Untypo.Rules;
using Untypo.Writing;

internal static class Program
{
    private static int passed;
    private static void Check(string name, bool result)
    {
        if (!result) throw new Exception($"FAIL {name}");
        Console.WriteLine($"PASS {name}");
        passed++;
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (args.Contains("--fields")) return HiddenFields.Host();
            Run();
            HiddenFields.CrossProcess(Check);
            Console.WriteLine($"Desktop: {passed} passed");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static void Run()
    {
        Application.EnableVisualStyles();
        using var input = new TextBox { Multiline = true, Text = "тест превет мир" };
        input.Select(5, 6);
        var selected = NativeField.Read(input.Handle)!;
        Check("native edit gets selection", selected?.Selection == "превет");
        input.Select(0, 0);
        Check("reject stale selection", !NativeField.Replace(selected!, 5, 6, "привет", 11) && input.Text == "тест превет мир");
        input.Select(5, 6);
        Check("replace only selection", NativeField.Replace(selected!, 5, 6, "привет", 11) && input.Text == "тест привет мир" && input.SelectionStart == 11);
        input.Undo();
        Check("editor undo", input.Text == "тест превет мир");
        input.Select(5, 6);
        input.Text = "тест другой мир";
        input.Select(5, 6);
        Check("reject stale content", !NativeField.Replace(selected!, 5, 6, "привет", 11) && input.Text == "тест другой мир");
        input.ReadOnly = true;
        Check("read only", NativeField.Read(input.Handle) is null);
        using var secret = new TextBox { UseSystemPasswordChar = true, Text = "unread" };
        Check("password style", NativeField.Read(secret.Handle) is null);
        using var masked = new TextBox { PasswordChar = '*', Text = "unread" };
        Check("password char", NativeField.Read(masked.Handle) is null);
        using var other = new Button();
        Check("unsupported control", NativeField.Read(other.Handle) is null);
        using var rich = new RichTextBox { Text = "Первый\n🙃 превет мир" };
        rich.Select(10, 6);
        var r = NativeField.Read(rich.Handle);
        Check("rich selection after emoji and newline", r?.Selection == "превет");
        Check("rich replacement", NativeField.Replace(r!, 10, 6, "привет", 16) && rich.Text == "Первый\n🙃 привет мир");
        using var live = new TextBox();
        var session = new LiveSession(new CorrectionEngine());
        void Tick() => session.Observe(NativeField.Read(live.Handle)!);
        live.Text = "превет ";
        live.Select(live.TextLength, 0);
        Tick();
        Check("existing text untouched on focus", live.Text == "превет ");
        live.AppendText("севодня");
        Tick();
        Check("no unfinished word", live.Text == "превет севодня");
        live.AppendText(" ");
        Tick();
        Check("correct word after space", live.Text == "превет сегодня " && live.SelectionStart == 15);
        Check("undo latest once", session.Undo(NativeField.Read(live.Handle)!) && live.Text == "превет севодня ");
        Tick();
        Check("undo stays undone", live.Text == "превет севодня " && !session.Undo(NativeField.Read(live.Handle)!));
        live.AppendText("превет м");
        Tick();
        Check("fast typing preserves prefix of next word", live.Text == "превет севодня привет м" && live.SelectionStart == live.TextLength);
        session.Reset();
        Check("no undo after switch", !session.Undo(NativeField.Read(live.Handle)!));
        using var burst = new TextBox { Text = "начало конец", Multiline = true };
        burst.Select(7, 0);
        var quick = new LiveSession(new CorrectionEngine { Snippets = new() { ["/qq"] = "Киев" } });
        Field Burst() => NativeField.Read(burst.Handle)!;
        quick.Observe(Burst());
        burst.SelectedText = "превет севодня незнаю /qq ";
        var raw = burst.Text;
        Check("several words in one polling interval", quick.Observe(Burst()) && burst.Text == "начало привет сегодня не знаю Киев конец");
        Check("caret before original suffix", burst.SelectionStart == burst.Text.IndexOf("конец"));
        Check("entire fast edit cancelled together", quick.Undo(Burst()) && burst.Text == raw);
        Check("unchanged snapshot after undo", !quick.Observe(Burst()));
        burst.Text = "превет те";
        burst.Select(9, 0);
        quick.IgnoreNext(Burst());
        burst.AppendText("ст севодня ");
        Check("do not correct older words across boundary", quick.Observe(Burst()) && burst.Text == "превет тест сегодня ");
        burst.Text = "тест";
        burst.Select(4, 0);
        quick.IgnoreNext(Burst());
        burst.AppendText(" превет, незнаю!\r\nсеводня я");
        Check("multiline punctuation and pending word", quick.Observe(Burst()) && burst.Text == "тест привет, не знаю!\r\nсегодня я");
        var memory = new Scratchbook(2);
        memory.Remember("a"); memory.Remember("a"); memory.Remember("b");
        Check("no consecutive duplicate snapshots", memory.Items.SequenceEqual(["b", "a"]));
        memory.Remember("c");
        Check("bounded history", memory.Items.SequenceEqual(["c", "b"]));
        memory.Clear();
        Check("clear all", memory.Items.Count == 0);
        var options = new Preferences();
        Check("external fields and global shortcuts off at first launch", !options.External && !options.Hotkeys && !options.Allows("notepad"));
        options.External = true;
        Check("exact allow list", options.Allows("Notepad") && !options.Allows("notepad2") && !options.Allows("pwsh"));
        Check("parse snippet with equals sign", Preferences.TrySnippets("/url=https://example.com/a?q=1", out var map)
            && map["/url"] == "https://example.com/a?q=1");
        Check("reject duplicate snippets", !Preferences.TrySnippets("/hi=x\n/Hi=y", out _));
        Check("reject broken snippet", !Preferences.TrySnippets("/x", out _));
        var names = new CorrectionEngine();
        var personal = new Preferences { Snippets = "гитхаб=GitHub\nпревет=здарова\n/спс=Спасибо!" };
        personal.Apply(names);
        Check("personal rules override default and preserve brand names",
            names.Correct("Гитхаб превет /спс") == "GitHub здарова Спасибо!");
        Check("personal replacements respect word boundaries and URLs",
            names.Correct("мойгитхаб @гитхаб https://example.org/гитхаб /гитхаб") == "мойгитхаб @гитхаб https://example.org/гитхаб /гитхаб");
        names.Ignored.Add("гитхаб");
        Check("ignored words win over personal replacements", names.Correct("гитхаб") == "гитхаб");
        Check("reject duplicate personal rules", !Preferences.TrySnippets("гитхаб=GitHub\nГИТХАБ=Git", out _));
        var wheel = new Wheel();
        Check("wheel down shortens", wheel.Turn(-120, false, false) == (ActionKind.Shorten, 1));
        Check("return to original", wheel.Turn(120, false, false).Level == 0);
        Check("tone direction", wheel.Turn(120, true, false) == (ActionKind.Formal, 1));
        Check("switch axis resets", wheel.Turn(-120, false, true) == (ActionKind.Synonym, 1));
        Check("precise trackpad steps", wheel.Turn(60, false, true).Level == 1 && wheel.Turn(60, false, true).Level == 0);
        Check("reply drag ignores jitter", Wheel.Reply(1, 5, 20) == null);
        Check("reply gesture", Wheel.Reply(33, 7, 20) == ActionKind.ReplyNo && Wheel.Reply(0, -40, 20) == ActionKind.ReplyYes);
        Check("tomorrow mismatch", TextChecks.Inspect("Завтра, в пятницу", new DateTime(2026, 12, 26)).Contains("воскресенье"));
        Check("date match", TextChecks.Inspect("Завтра в воскресенье", new DateTime(2026, 12, 26)) == "");
        Check("duplicate word", TextChecks.Inspect("Это это тест", DateTime.Today).Contains("это", StringComparison.OrdinalIgnoreCase));
        Check("caps", TextChecks.ToggleCase("пРИВЕТ мИР!") == "Привет Мир!");
        var settings = new Preferences { Style = "коротко", Styles = "notepad=ответь вежливо\r\nother=длинно" };
        Check("app style", settings.StyleFor("Notepad") == "ответь вежливо");
        Check("fallback style", settings.StyleFor("unknown") == "коротко");
        using var work = new Workbench(new Preferences());
        var editor = (TextBox)work.Controls.Find("Draft", true).Single();
        Check("main hidden native layout", HiddenFields.Layout(work, editor));
        editor.Text = "Лишнее крутой слово";
        editor.Select(7, 6);
        work.StartWheel(-120, false, true);
        Check("preview only chosen word", editor.Text == "Лишнее классный слово");
        work.FinishWheel(false);
        Check("escape restores all", editor.Text == "Лишнее крутой слово" && editor.SelectedText == "крутой");
        work.StartWheel(-120, false, true);
        work.StartWheel(-120, false, true);
        work.FinishWheel(true);
        Check("wheel uses original text", editor.Text == "Лишнее отличный слово");
        editor.Undo();
        Check("one native undo for wheel", editor.Text == "Лишнее крутой слово");
        using var capsule = new Capsule(new Preferences(), new CorrectionEngine(), "Слушай, я не приду.", _ => true);
        Check("capsule hidden native layout", HiddenFields.Layout(capsule, capsule.Controls.Find("Result", true).Single()));
        capsule.Preview(ActionKind.Shorten, 1);
        Check("local result in capsule", ((TextBox)capsule.Controls.Find("Result", true).Single()).Text == "Я не приду.");
        using var prefs = new SettingsWindow(new Preferences());
        Check("settings are separate from editing", prefs.Controls.Find("Snippets", true).Length == 1);
        using var mem = new MemoryWindow(memory, false);
        Check("empty pockets render", HiddenFields.Layout(mem, mem.Controls.Find("Preview", true).Single()));
        using var input2 = new TextBox();
        var engine = new CorrectionEngine();
        var editing = new LiveSession(engine);
        Field Read() => NativeField.Read(input2.Handle)!;
        editing.Observe(Read());
        input2.AppendText("превет ");
        Check("first learned correction", editing.Observe(Read()) && editing.Undo(Read()));
        input2.AppendText("превет ");
        Check("second correction undone", editing.Observe(Read()) && editing.Undo(Read()));
        input2.AppendText("превет ");
        Check("respects twice rejected edits", !editing.Observe(Read()) && engine.Ignored.Contains("превет"));
        input2.AppendText("незнаю ");
        Check("caret moves on expansion", editing.Observe(Read()) && input2.SelectionStart == input2.TextLength && input2.Text.EndsWith("не знаю "));
        Check("reject missing focus", !NativeField.Replace(Read(), 0, 2, "AB", 2, true));
        Check("reject null injection", !NativeField.Replace(Read(), 0, 2, "AB\0D", 2));
        Check("respect maximum length", !NativeField.Replace(Read(), 0, 2, new string('a', 33333), 2));
        input2.Text = "abc";
        input2.Select(3, 0);
        var target = Read();
        Check("reject multiline insertion in single line", !NativeField.Replace(target, 3, 0, "\r\n", 5));
        input2.Text = "другой текст";
        Check("reject replacement into changed field", !NativeField.Replace(target, 0, 1, "X", 1));
        using var midRich = new RichTextBox { Multiline = true, Text = "первый третий" };
        _ = midRich.Handle;
        midRich.Select(7, 0);
        var midSession = new LiveSession(new CorrectionEngine());
        midSession.Observe(NativeField.Read(midRich.Handle)!);
        midRich.SelectedText = "превет ";
        Check("mid-line RichEdit typing corrects and keeps suffix and caret",
            midSession.Observe(NativeField.Read(midRich.Handle)!) && midRich.Text == "первый привет третий" &&
            NativeField.Read(midRich.Handle) is { Start: 14, End: 14 });
        Check("mid-line RichEdit undo restores exact original", midSession.Undo(NativeField.Read(midRich.Handle)!) &&
            midRich.Text == "первый превет третий" && NativeField.Read(midRich.Handle) is { Start: 14, End: 14 });

        using var richA = new RichTextBox { Multiline = true, Width = 400 };
        using var richB = new RichTextBox { Multiline = true, Width = 400 };
        var richSessionA = new LiveSession(new CorrectionEngine());
        var richSessionB = new LiveSession(new CorrectionEngine());
        foreach (var (box, liveBox) in new[] { (richA, richSessionA), (richB, richSessionB) })
        {
            _ = box.Handle;
            box.Text = "начало ";
            box.Select(7, 0);
            liveBox.Observe(NativeField.Read(box.Handle)!);
            box.SelectedText = "незнаю обычный превет ";
            box.Select(7, 6); box.SelectionColor = Color.Red; box.SelectionFont = new Font("Segoe UI", 10, FontStyle.Bold);
            box.Select(14, 7); box.SelectionColor = Color.Green; box.SelectionFont = new Font("Segoe UI", 10, FontStyle.Regular);
            box.Select(22, 6); box.SelectionColor = Color.Blue; box.SelectionFont = new Font("Segoe UI", 12, FontStyle.Italic);
            box.Select(29, 0);
        }
        bool obsA = richSessionA.Observe(NativeField.Read(richA.Handle)!);
        bool obsB = richSessionB.Observe(NativeField.Read(richB.Handle)!);
        Check("RichEdit batch edits both applied", obsA && obsB && richA.Text == richB.Text &&
            richA.Text == "начало не знаю обычный привет " && NativeField.Read(richA.Handle) is { Start: 30, End: 30 });
        richA.Select(7, 7); var w1Fmt = (richA.SelectionColor, richA.SelectionFont!);
        richA.Select(15, 7); var midFmt = (richA.SelectionColor, richA.SelectionFont!);
        richA.Select(23, 6); var w2Fmt = (richA.SelectionColor, richA.SelectionFont!);
        Check("RichEdit batch replacement preserves per-word colors and fonts",
            w1Fmt.Item1 == Color.Red && w1Fmt.Item2.Style == FontStyle.Bold &&
            w2Fmt.Item1 == Color.Blue && w2Fmt.Item2.Style == FontStyle.Italic && Math.Abs(w2Fmt.Item2.Size - 12f) < 0.01f &&
            midFmt.Item1 == Color.Green);
        Check("RichEdit formatted Undo restores text and caret", richSessionB.Undo(NativeField.Read(richB.Handle)!) &&
            richB.Text == "начало незнаю обычный превет " && NativeField.Read(richB.Handle) is { Start: 29, End: 29 });
        richB.Select(7, 6); var u1Fmt = (richB.SelectionColor, richB.SelectionFont!);
        richB.Select(22, 6); var u2Fmt = (richB.SelectionColor, richB.SelectionFont!);
        Check("RichEdit Undo preserves original per-word colors and fonts",
            u1Fmt.Item1 == Color.Red && u1Fmt.Item2.Style == FontStyle.Bold &&
            u2Fmt.Item1 == Color.Blue && u2Fmt.Item2.Style == FontStyle.Italic);

        using var badOrder = new RichTextBox { Multiline = true, Text = "текст превет teh мир" };
        _ = badOrder.Handle;
        var badField = NativeField.Read(badOrder.Handle)!;
        Check("ReplaceEdits rejects overlapping or ascending order",
            !NativeField.ReplaceEdits(badField, [(6, 6, "привет"), (13, 3, "the")], 5, false, out _) &&
            !NativeField.ReplaceEdits(badField, [(10, 6, "abc"), (6, 6, "def")], 5, false, out _) &&
            !NativeField.ReplaceEdits(badField, [(0, 999, "abc")], 5, false, out _) &&
            badOrder.Text == "текст превет teh мир");

        using var limitBox = new RichTextBox { Multiline = true, Text = new string('а', 65527) + " незнаю" };
        _ = limitBox.Handle;
        limitBox.Select(limitBox.TextLength, 0);
        var limitSession = new LiveSession(new CorrectionEngine());
        limitSession.Observe(NativeField.Read(limitBox.Handle)!);
        limitBox.AppendText(" ");
        Check("expansion landing exactly on 65,536 characters succeeds",
            limitSession.Observe(NativeField.Read(limitBox.Handle)!) && limitBox.TextLength == 65536 &&
            limitBox.Text.EndsWith("не знаю ", StringComparison.Ordinal));

        using var overBox = new RichTextBox { Multiline = true, Text = new string('а', 65528) + " незнаю" };
        _ = overBox.Handle;
        overBox.Select(overBox.TextLength, 0);
        var overSession = new LiveSession(new CorrectionEngine());
        overSession.Observe(NativeField.Read(overBox.Handle)!);
        overBox.AppendText(" ");
        Check("expansion that would exceed 65,536 characters is refused and text untouched",
            !overSession.Observe(NativeField.Read(overBox.Handle)!) && overBox.TextLength == 65536 &&
            overBox.Text.EndsWith("незнаю ", StringComparison.Ordinal));
    }
}
