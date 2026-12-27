using System.Runtime.InteropServices;
using Untypo.Desktop;
using Untypo.Rules;

internal static class ChatTypingTests
{
    public static void Run(Action<string,bool> check)
    {
        check("Telegram composer metadata", ChatReader.IsComposer(Messenger.Telegram,"Qt","class Ui::InputField::Inner",
            ["class Ui::InputField","class Ui::RpWidget","class HistoryView::ChatWidget"]));
        check("Telegram search metadata rejected", !ChatReader.IsComposer(Messenger.Telegram,"Qt","class Ui::InputField::Inner",
            ["class Ui::InputField","class Ui::RpWidget","class Dialogs::Widget"]));
        check("Telegram nested search rejected", !ChatReader.IsComposer(Messenger.Telegram,"Qt","class Ui::InputField::Inner",
            ["class Ui::InputField","class Ui::RpWidget","class SearchBar","class HistoryView::ChatWidget"]));
        check("Discord composer metadata", ChatReader.IsComposer(Messenger.Discord,"Chrome",
            "markup_xyz editor_ab slateTextArea_xyz textArea_abc", []));
        foreach (var name in new[] { "input", "search editor slate textArea", "editor", "slateTextArea" })
            check("Discord unrelated field " + name, !ChatReader.IsComposer(Messenger.Discord, "Chrome", name, []));
        var engine = new CorrectionEngine();
        new Preferences().Apply(engine);
        var session = new ChatSession(engine);
        ChatDraft Field(string text, string id = "edit-1") => new(id, text);
        ChatChange? Type(string before, string now)
        {
            session.Reset();
            if (session.Observe(Field(before)) != null) throw new Exception("modified an unseen draft");
            return session.Observe(Field(now));
        }

        foreach (var (before, suffix, correct) in new[]
        {
            ("превет", " ", "привет "), ("ghbdtn", "!", "привет!"),
            ("я незнаю", " п", "я не знаю п"), ("@teh я севодня", ",", "@teh я сегодня,"),
            ("**превет**", " ", "**привет** "), ("👋 cgfcb,", "j ", "👋 спасибо "),
            ("hello\r\nteh", "\u00a0", "hello\r\nthe\u00a0"), ("прев", "ет ми", "привет ми")
        })
        {
            var change = Type(before, before + suffix);
            check("typed correction " + before, change?.Result == Field(correct));
            check("only replace intended characters " + before, Simulate(change!) == correct);
            session.Sent(change!);
            check("correction doesn't loop " + before, session.Observe(Field(correct)) == null);
            var reverse = session.Undo(Field(correct));
            check("undo restores original draft and caret " + before, reverse != null && Simulate(reverse) == before + suffix);
        }
        foreach (var (before, after) in new[]
        {
            ("", "превет "), ("превет", "превет"), ("превет ", "превет"), ("превет", "мир превет "),
            ("неверный чат", "превет "), ("#превет", "#превет "), ("/спс", "/спс "),
            ("не смогу в 15:40", "не смогу в 15:40 "), ("превет", "превет\n"),
            ("превет", "превет 👋"), ("превет", "превет abcdefghijklmnop"),
            ("مرحبا превет", "مرحبا превет "), ("превет", "превет \u200D"),
            ("превет", "превет \t"), ("превет", "превет /cmd"),
            ("превет", "превет \r\n"), ("превет", "превет @user")
        }) check("skip unsafe change [" + before + "]", Type(before, after) == null);

        session.Reset();
        session.Observe(Field("превет"));
        check("same text in a different editor", session.Observe(Field("превет ", "different")) == null);
        session.Reset();
        check("reset rejects an unseen completed word", session.Observe(Field("превет ")) == null);
        var pending = Type("превет", "превет ")!;
        check("one-letter typo replaces one letter", pending.Edit == new TextEdit(2, "е", "и")
            && ChatKeys.Build(pending).Count(p => p.Flags == 4) == 1);
        check("do not trim an unsafe replacement into a safe-looking subrange",
            !new ChatChange(Field("ab\tcd "), new(0, "ab\tcd", "ab\tgd")).Safe());
        check("continued typing recomputes pending correction", session.Observe(Field("превет м"))?.Result.Text == "привет м");
        session.Sent(pending);
        check("cannot undo after unrelated input", session.Undo(Field("привет а")) == null);
        check("cannot undo in another field", session.Undo(Field("привет ", "edit-2")) == null);
        engine.Personal["пример"] = "yes\r\nnext";
        check("never emit a return from a personal rule", Type("пример", "пример ") == null);
        engine.Personal["пример"] = "yes\tno";
        check("never emit a tab from a personal rule", Type("пример", "пример ") == null);
        engine.Personal["пример"] = "при";
        var shorter = Type("пример", "пример ")!;
        check("shorter word keeps a replacement anchor", Simulate(shorter) == "при ");
        engine.Personal["пример"] = "примеры";
        var longer = Type("пример", "пример ")!;
        check("longer word keeps a replacement anchor", Simulate(longer) == "примеры ");
        check("Windows INPUT size", Marshal.SizeOf<ChatKeys.Input>() == (IntPtr.Size == 8 ? 40 : 28));
        MonitorTests(check);
    }

    private sealed class FakeInput : IChatInput
    {
        public long Now { get; set; } = 1000;
        public uint? Stamp { get; set; } = 900;
        public ChatDraft? Draft = new("one", "превет");
        public bool Active = true, Held, Failure;
        public int Reads, Writes;
        public Action? OnVerify;
        public bool Focused(ChatTarget target) => Active;
        public bool Ready => !Held;
        public ChatDraft? Read(ChatTarget target)
        {
            if (++Reads == 3) OnVerify?.Invoke();
            return Draft;
        }
        public bool Commit(ChatTarget target, uint stamp, ChatChange edit)
        {
            Writes++;
            if (Failure) return false;
            if (!Active || Held || stamp != Stamp || Draft != edit.Source) throw new Exception("unsafe send");
            Draft = Draft with { Text = Simulate(edit) };
            return true;
        }
    }

    private static void MonitorTests(Action<string,bool> check)
    {
        ChatTarget field = new(1, 2, 3, Messenger.Telegram);
        static void Wait(Task task)
        {
            var time = System.Diagnostics.Stopwatch.StartNew();
            while (!task.IsCompleted && time.ElapsedMilliseconds < 3000) { Application.DoEvents(); Thread.Sleep(1); }
            if (!task.IsCompleted) throw new TimeoutException();
            task.GetAwaiter().GetResult();
        }
        {
            var input = new FakeInput();
            var monitor = new ChatMonitor(new CorrectionEngine(), input);
            Wait(monitor.Poll(field));
            input.Stamp = 998;
            Wait(monitor.Poll(field)); // app still reports the text before the space
            input.Draft = new("one", "превет ");
            input.Now += 95;
            Wait(monitor.Poll(field));
            check("delayed text after the last key release", input.Writes == 1 && input.Draft.Text == "привет ");
        }
        {
            var input = new FakeInput { Draft = null };
            var monitor = new ChatMonitor(new CorrectionEngine(), input);
            Wait(monitor.Poll(field));
            Wait(monitor.Poll(field));
            check("no repeated UIA reads in an idle search field", input.Reads == 1 && input.Writes == 0);
        }
        {
            var input = new FakeInput();
            var monitor = new ChatMonitor(new CorrectionEngine(), input);
            Wait(monitor.Poll(field));
            input.Stamp = 950;
            input.Draft = new("one", "превет ");
            input.OnVerify = () => input.Now += 300;
            Wait(monitor.Poll(field));
            Wait(monitor.Poll(field));
            check("expired verification cannot be replayed on a later tick", input.Writes == 0);
        }
        foreach (string state in new[] { "focus", "next chat", "pause", "typing", "selection", "timestamp", "late",
            "short send", "held", "normal", "stale", "no permission" })
        {
            var input = new FakeInput();
            var monitor = new ChatMonitor(new CorrectionEngine(), input);
            Wait(monitor.Poll(field));
            Wait(monitor.Poll(field));
            check("no scans while idle: " + state, input.Reads == 1 && input.Writes == 0);
            input.Draft = new("one", "превет ");
            input.Stamp = 930;
            input.Held = state == "held";
            input.Failure = state == "short send";
            if (state == "stale") input.Now += 3000;
            if (state == "no permission") monitor.Reset();
            input.OnVerify = () =>
            {
                if (state == "focus") input.Active = false;
                if (state == "next chat") input.Draft = new("two", "превет ");
                if (state == "typing") input.Draft = new("one", "превет м");
                if (state == "selection") input.Draft = null;
                if (state == "timestamp") input.Stamp++;
                if (state == "late") input.Now += 900;
            };
            if (state == "pause") { var scan = monitor.Poll(field); monitor.Reset(); Wait(scan); }
            else Wait(monitor.Poll(field));
            if (state == "normal")
            {
                check("verified chat change", input.Writes == 1 && input.Draft?.Text == "привет ");
                monitor.RequestUndo(field);
                Wait(monitor.Poll(field));
                check("verified chat undo", input.Writes == 2 && input.Draft?.Text == "превет ");
            }
            else if (state == "short send")
            {
                input.Stamp++;
                Wait(monitor.Poll(field));
                check("no replay after a partial send", input.Writes == 1);
            }
            else check("no send on " + state, input.Writes == 0);
        }
    }

    // Replay the exact packet list against an isolated text model. No OS input.
    internal static string Simulate(ChatChange edit)
    {
        var data = ChatKeys.Build(edit);
        string text = edit.Source.Text;
        int caret = text.Length, anchor = caret;
        bool shift = false;
        foreach (var packet in data)
        {
            if (packet.Type != 1) throw new Exception("not a keyboard packet");
            bool up = (packet.Flags & 2) != 0;
            if (packet.Key == 0x10) { shift = !up; continue; }
            if (up) continue;
            if (packet.Key is 0x25 or 0x27)
            {
                if (packet.Flags != 1) throw new Exception("not an extended arrow");
                caret += packet.Key == 0x25 ? -1 : 1;
                if (!shift) anchor = caret;
                continue;
            }
            if (packet.Flags != 4 || packet.Key != 0 || shift || char.IsControl((char)packet.Scan))
                throw new Exception("unexpected shortcut or control");
            text = text.Remove(caret, anchor - caret).Insert(caret, ((char)packet.Scan).ToString());
            anchor = ++caret;
        }
        if (shift || caret != text.Length || anchor != caret) throw new Exception("caret or modifiers not restored");
        return text;
    }
}
