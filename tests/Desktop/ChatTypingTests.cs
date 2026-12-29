using System.Runtime.InteropServices;
using Untypo.Desktop;
using Untypo.Rules;

internal static class ChatTypingTests
{
    public static void Run(Action<string,bool> check)
    {
        // CLR supplies the three IUnknown entries. Count the actual slots, including them.
        static int Slot(string type,string method)
        {
            var api = typeof(BrowserText).GetNestedType(type,System.Reflection.BindingFlags.NonPublic)!;
            return 3 + Array.FindIndex(api.GetMethods().OrderBy(m=>m.MetadataToken).ToArray(),m=>m.Name==method);
        }
        check("IAccessible2 states slot",Slot("Accessible2","States")==35);
        check("show extension ownership only in the browser",ChatReader.BlockingReason(
            "ProseMirror untypo-extension-active","",true,false)==ChatOutcome.Extension &&
            ChatReader.BlockingReason("ProseMirror untypo-extension-active","",false,false)==ChatOutcome.None);
        check("protected fields report only a category",
            ChatReader.BlockingReason("textarea","otp",true,false)==ChatOutcome.Protected &&
            ChatReader.BlockingReason("textarea","",false,true)==ChatOutcome.Protected);
        check("IAccessibleText offsets and ranges",Slot("AccText","CaretOffset")==5 &&
            Slot("AccText","Extents")==6 && Slot("AccText","SelectionCount")==7 &&
            Slot("AccText","GetText")==10 && Slot("AccText","Length")==17);
        var endBox = new System.Windows.Rect(782,932,1,19);
        check("Firefox grants only editable multiline fields", BrowserText.Writable(0x1608,0x100004) &&
            !BrowserText.Writable(0x2008,0x110004) && !BrowserText.Writable(0x1608,0x20110004) &&
            !BrowserText.Writable(0x1608,0x110044) && !BrowserText.Writable(0x1608,0x110000) &&
            !BrowserText.Writable(0x1600,0x110004));
        check("Chromium aliases at the same visible caret in Codex and Discord",
            ChatReader.SameVisualEnd([endBox],[endBox]) &&
            !ChatReader.SameVisualEnd([endBox],[new System.Windows.Rect(775,932,1,19)]) &&
            !ChatReader.SameVisualEnd([endBox],[new System.Windows.Rect(782,951,1,19)]) &&
            !ChatReader.SameVisualEnd([],[]) && !ChatReader.SameVisualEnd([endBox,endBox],[endBox]) &&
            !ChatReader.SameVisualEnd([System.Windows.Rect.Empty],[System.Windows.Rect.Empty]));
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
        // Feed individual characters and editor updates that include the next word's first letter.
        foreach (int batch in new[]{1,2,3})
        {
            string sample = "я провкрю, вмдитшь, не вск далекр сообщения ";
            var state = new ChatDraft("editor","");
            session.Observe(state);
            foreach (var keys in sample.Chunk(batch))
            {
                state = state with { Text=state.Text+new string(keys) };
                if (session.Observe(state) is not { } fix) continue;
                state = state with { Text=Simulate(fix) };
                session.Sent(fix);
            }
            check("several corrections per message at batch size "+batch,
                state.Text=="я проверю, видишь, не все далеко сообщения ");
            check("word order waits for confirmation "+batch,
                session.Suggestion?.Result.Text=="я проверю, видишь, далеко не все сообщения ");
            session.Reset();
        }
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
            ("Как дил", "а м", "Как дела м"), ("пирвет", "т ", "привет "),
            ("как\u00a0дила", "\u00a0", "как\u00a0дела\u00a0"),
            ("авотзамна", " ", "автозамена "), ("ghbdnt", " ", "привет "),
            ("Доброеутро", "!", "Доброе утро!"),
            ("превет", " teh ", "привет teh "), ("отвечаеш", "?", "отвечаешь?"),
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
        session.Observe(Field("привет мир"));
        check("verified undo keeps newly observed letters", session.Undo(Field("привет мир")) is { } keep &&
            Simulate(keep) == "превет мир");
        check("changing the suffix invalidates undo", session.Undo(new("other","привет мир","!")) == null);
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
        PunctuationTests(check);
        LayoutTests(check);
        MonitorTests(check);
        StorageChangeTests.Run(check);
        ChatBurstTests.Run(check);
    }

    private static void PunctuationTests(Action<string,bool> check)
    {
        foreach (string mark in new[]{".","...",":"})
        {
            var session = new ChatSession(new CorrectionEngine());
            var input = new ChatDraft("editor","ghbdtn");
            session.Observe(input);
            foreach(char c in mark)
            {
                input=input with {Text=input.Text+c};
                check("wait for possible domain or port "+input.Text,session.Observe(input)==null);
            }
            input=input with {Text=input.Text+" "};
            var edit=session.Observe(input,true);
            check("chat preserves punctuation and recognizes the layout "+mark,
                edit is { Feedback.Before:"ghbdtn", Feedback.After:"привет", Language:TypingLanguage.Russian }
                && Simulate(edit)=="привет"+mark+" ");
            session.Sent(edit!);
            check("chat restores only the original word "+mark,
                session.Undo(edit!.Result) is { } undo && Simulate(undo)==input.Text);

            using var box=new TextBox { Text="ghbdtn"+mark };
            box.Select(box.TextLength,0);
            var live=new LiveSession(new CorrectionEngine());
            live.ApplyPreferences(new Preferences { FollowLayout=true });
            live.Observe(NativeField.Read(box.Handle)!);
            box.SelectedText=" ";
            check("native history and layout exclude unchanged punctuation "+mark,
                live.Observe(NativeField.Read(box.Handle)!) && box.Text=="привет"+mark+" " &&
                live.Feedback is { Before:"ghbdtn", After:"привет" } && live.Language==TypingLanguage.Russian);
            check("native undo keeps punctuation exactly "+mark,
                live.Undo(NativeField.Read(box.Handle)!) && box.Text==input.Text);
        }
        foreach (string text in new[]{"teh.org ","teh.json ","ghbdtn.ru ","teh:8080 "})
        {
            var session=new ChatSession(new CorrectionEngine());
            var input=new ChatDraft("editor","");
            session.Observe(input);
            foreach (char c in text)
            {
                input=input with {Text=input.Text+c};
                if (session.Observe(input) is { } edit) { input=edit.Result; session.Sent(edit); }
            }
            check("chat keeps technical tokens while typing "+text,input.Text==text);
        }
    }

    // Consume the request in an invisible test control. It must never reach
    // DefWindowProc or alter the desktop input language during a test.
    private sealed class LanguageSink : TextBox
    {
        public nint Received;
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0050) { Received = message.LParam; return; }
            base.WndProc(ref message);
        }
    }

    private static void LayoutTests(Action<string,bool> check)
    {
        var engine = new CorrectionEngine();
        TypingLanguage Detect(string word) => engine.AtCaret(word + " ", word.Length + 1) is { } edit
            ? KeyboardLayout.Target(engine, edit) : TypingLanguage.None;
        check("wrong English layout goes to Russian", Detect("ghbdtn") == TypingLanguage.Russian);
        check("wrong Russian layout goes to English", Detect("руддщ") == TypingLanguage.English);
        check("punctuation and caps in layout", Detect("cgfcb,j") == TypingLanguage.Russian &&
            Detect("GHBDTN") == TypingLanguage.Russian);
        check("ordinary corrections do not change language", Detect("превет") == TypingLanguage.None &&
            Detect("teh") == TypingLanguage.None && Detect("незнаю") == TypingLanguage.None);
        engine.Personal["ghbdtn"] = "привет";
        check("explicit personal mapping does not change language", Detect("ghbdtn") == TypingLanguage.None);
        engine.Personal.Clear();
        engine.AutoLayout = false;
        check("disabled recognition disables switching", Detect("ghbdtn") == TypingLanguage.None);
        const nint ru = 0x04190419, us = 0x04090409, uk = 0x08090809, de = 0x04070407;
        check("select installed Russian directly", KeyboardLayout.Pick(us, [de, us, ru], TypingLanguage.Russian) == ru);
        check("select installed English variant", KeyboardLayout.Pick(ru, [de, uk, ru], TypingLanguage.English) == uk);
        check("do not replace a third layout", KeyboardLayout.Pick(de, [de, us, ru], TypingLanguage.Russian) == 0);
        check("missing or already chosen layout", KeyboardLayout.Pick(us, [us], TypingLanguage.Russian) == 0 &&
            KeyboardLayout.Pick(ru, [ru, us], TypingLanguage.Russian) == 0);
        var installed = KeyboardLayout.Installed();
        Console.WriteLine($"Installed layout candidates: RU={KeyboardLayout.Pick(us, installed, TypingLanguage.Russian) != 0} " +
            $"EN={KeyboardLayout.Pick(ru, installed, TypingLanguage.English) != 0}");
        using (var sink = new LanguageSink { Visible = false })
        {
            check("post language request to hidden test sink", KeyboardLayout.Post(sink.Handle, ru));
            Application.DoEvents();
            check("hidden control consumes language request", sink.Received == ru && !sink.Visible);
            sink.Received = 0;
            KeyboardLayout.Request((sink.Handle, sink.Handle, (uint)Environment.ProcessId), TypingLanguage.Russian);
            Application.DoEvents();
            check("production focus guard rejects hidden field", sink.Received == 0);
        }
        foreach (bool rich in new[] { false, true })
        {
            using TextBoxBase box = rich ? new RichTextBox() : new TextBox();
            var live = new LiveSession(engine);
            live.ApplyPreferences(new Preferences { FollowLayout = true });
            box.Text = "ghbdtn";
            box.Select(box.TextLength, 0);
            live.Observe(NativeField.Read(box.Handle)!);
            box.SelectedText = " ";
            check("confirmed layout change in hidden field " + rich, live.Observe(NativeField.Read(box.Handle)!) &&
                box.Text == "привет " && live.Language == TypingLanguage.Russian);
            check("no stale request on the next tick " + rich, !live.Observe(NativeField.Read(box.Handle)!) &&
                live.Language == TypingLanguage.None);
        }
    }

    private sealed class FakeInput : IChatInput
    {
        public long Now { get; set; } = 1000;
        public uint? Stamp { get; set; } = 900;
        public ChatDraft? Draft = new("one", "превет");
        public bool Active = true, Held, Failure;
        public int Reads, Writes;
        public ChatOutcome ReadFailure { get; init; } = ChatOutcome.Unsupported;
        public Action? OnVerify;
        public Action? OnRead;
        public Action? OnConfirm;
        public Action? AfterFirstWrite;
        public List<TypingLanguage> Languages = [];
        public void SwitchLayout(ChatTarget target, TypingLanguage language) => Languages.Add(language);
        public bool Focused(ChatTarget target) => Active;
        public bool Ready => !Held;
        public ChatDraft? Read(ChatTarget target)
        {
            OnRead?.Invoke();
            if (++Reads == 3) OnVerify?.Invoke();
            if (Reads == 4) OnConfirm?.Invoke();
            return Draft;
        }
        public bool Commit(ChatTarget target, uint stamp, ChatChange edit)
        {
            Writes++;
            if (Failure) return false;
            if (!Active || Held || stamp != Stamp || Draft != edit.Source) throw new Exception("unsafe send");
            Draft = Draft with { Text = Simulate(edit) };
            if (Writes == 1) AfterFirstWrite?.Invoke();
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
        foreach (var app in new[] { Messenger.Telegram, Messenger.Discord, Messenger.Editor, Messenger.Browser })
        {
            var target = field with { App=app, Codex=app==Messenger.Editor };
            var input = new FakeInput { Draft=new("composer","","дальше") };
            var engine = new CorrectionEngine { Personal={["abc"]="apple",["xyz"]="it"} };
            var monitor = new ChatMonitor(engine,input);
            Wait(monitor.Poll(target));
            foreach (string text in new[] { "ab", "abc ", "abc xy", "abc xyz " })
            {
                input.Now += 22;
                input.Stamp = (uint)input.Now - 5;
                input.Draft = input.Draft! with { Text=text };
                Wait(monitor.Poll(target));
            }
            check("active typing samples without writing " + app, input.Writes==0);
            check("increase polling only during activity " + app, monitor.SuggestedInterval==22);
            input.Now += 55;
            Wait(monitor.Poll(target));
            Wait(monitor.Poll(target));
            check("middle of composer verifies both corrections " + app,
                input.Writes==2 && input.Draft==new ChatDraft("composer","apple it ","дальше"));
            monitor.RequestUndo(target);
            Wait(monitor.Poll(target));
            Wait(monitor.Poll(target));
            check("undo latest correction and preserve suffix " + app,
                input.Writes==3 && input.Draft==new ChatDraft("composer","apple xyz ","дальше"));
            input.Now += 351;
            check("return to idle interval " + app, monitor.SuggestedInterval==95);
        }
        {
            var live = new LiveSession(new CorrectionEngine());
            var fieldBefore = new Field(0,"",0,0,(uint)Environment.ProcessId+1,false);
            live.Observe(fieldBefore,true);
            live.Observe(fieldBefore with { Text="ab",Start=2,End=2 },true);
            check("native input accelerates on matching insertion",live.SuggestedInterval==22);
            live.Reset();
            check("native input stops accelerating on reset",live.SuggestedInterval==95);
        }
        foreach (string mode in new[] {"continued","deletion","other field","suffix","paste","different prefix","reset"})
        {
            var input = new FakeInput { Draft = new("one",mode=="deletion" ? "превет " : "") };
            var monitor = new ChatMonitor(new CorrectionEngine(),input);
            Wait(monitor.Poll(field));
            input.Draft = mode switch
            {
                "other field" => new("two","прев"),
                "suffix" => new("one","прев","etc"),
                "paste" => new("one","превет "),
                "different prefix" => new("one","прив"),
                _ => new("one","прев")
            };
            input.Stamp++;
            input.OnRead = () => input.Stamp++;
            Wait(monitor.Poll(field));
            check("read interrupted by typing never writes "+mode,input.Writes==0);
            if (mode=="reset") monitor.Reset();
            input.OnRead = null;
            input.Draft = new("one","превет ");
            Wait(monitor.Poll(field));
            check("revalidate intermediate prefix "+mode, mode=="continued"
                ? input.Writes==1 && input.Draft.Text=="привет " : input.Writes==0);
        }
        foreach (string mode in new[] { "early", "early undo", "late", "before poll", "next word", "other field", "suffix", "caret",
                                        "unsafe", "too long", "no focus", "pause", "changed word" })
        {
            var target = field with { App = Messenger.Editor, Codex = true };
            var input = new FakeInput { Draft = new("one","превет","дальше") };
            var monitor = new ChatMonitor(new CorrectionEngine(),input);
            var recorded = new List<TextEdit>();
            monitor.Corrected += recorded.Add;
            Wait(monitor.Poll(target));
            input.Stamp = 920;
            input.Draft = new("one","превет ","дальше");
            input.AfterFirstWrite = () =>
            {
                if (mode is "late" or "before poll") return;
                input.Stamp = 940;
                input.Draft = mode switch {
                    "other field" => new("two","привет м","дальше"),
                    "suffix" => new("one","привет м","изменение"),
                    "caret" => new("one","привет д","альше"),
                    "unsafe" => new("one","привет м\u200d","дальше"),
                    "too long" => new("one","привет оченьдлинно","дальше"),
                    "changed word" => new("one","привёл м","дальше"),
                    "next word" => new("one","привет сево","дальше"),
                    _ => new("one","привет м","дальше")
                };
                if (mode=="no focus") input.Active=false;
                if (mode=="pause") monitor.Reset();
                if (mode=="early undo") monitor.RequestUndo(target);
            };
            Wait(monitor.Poll(target));
            if (mode is "late" or "before poll")
            {
                input.Stamp=940;
                input.Draft=new("one","привет м","дальше");
                if (mode=="late") Wait(monitor.Poll(target));
            }
            if (mode=="next word")
            {
                input.Stamp=950;
                input.Draft=new("one","привет севодня ","дальше");
                Wait(monitor.Poll(target));
                check("next typo retains its observed prefix during confirmation",
                    input.Draft == new ChatDraft("one","привет сегодня ","дальше") && recorded.Count==2);
                continue;
            }
            bool valid=mode is "early" or "late" or "early undo" or "before poll";
            check("only confirm the exact edit and safe continuation " + mode,
                valid ? recorded is [{ Before:"превет", After:"привет" }] : recorded.Count==0);
            if (mode is "early" or "early undo" or "changed word")
                check("report verified versus unconfirmed " + mode,
                    monitor.LastOutcome == (valid ? ChatOutcome.Corrected : ChatOutcome.Unconfirmed));
            input.Stamp=950;
            if (mode!="early undo") monitor.RequestUndo(target);
            Wait(monitor.Poll(target));
            Wait(monitor.Poll(target));
            check("never replay, undo only the verified word " + mode, valid
                ? input.Writes==2 && input.Draft==new ChatDraft("one","превет м","дальше")
                : input.Writes==1);
            if (valid) check("report confirmed undo " + mode, monitor.LastOutcome==ChatOutcome.Undone);
        }
        {
            var input = new FakeInput { Draft = new("one","ghbdtn") };
            var monitor = new ChatMonitor(new CorrectionEngine(),input);
            Wait(monitor.Poll(field,true));
            input.Stamp=920;
            input.Draft=new("one","ghbdtn ");
            input.AfterFirstWrite=()=>{input.Stamp=930; input.Draft=new("one","привет м");};
            Wait(monitor.Poll(field,true));
            check("continued input confirms the word but cannot switch the current layout",
                monitor.Feedback is { Before:"ghbdtn",After:"привет" } && input.Languages.Count==0);
        }
        {
            var input = new FakeInput();
            var engine = new CorrectionEngine();
            var session = new LiveSession(engine);
            var monitor = new ChatMonitor(engine, input, session.Decline);
            var target = field with { App = Messenger.Editor };
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                input.Draft = new("one", "превет");
                input.Stamp++;
                Wait(monitor.Poll(target));
                input.Draft = new("one", "превет ");
                input.Stamp++;
                Wait(monitor.Poll(target));
                check("correct in app before undo " + attempt, input.Draft.Text == "привет ");
                monitor.RequestUndo(target);
                Wait(monitor.Poll(target));
                check("restore in app before learning " + attempt, input.Draft.Text == "превет " &&
                    engine.Ignored.Contains("превет") == (attempt == 2));
            }
            session.ApplyPreferences(new Preferences());
            check("second external undo protects the full word, not the trimmed letter",
                engine.Correct("превет севодня") == "превет сегодня" && !engine.Ignored.Contains("е"));
            check("a fresh session does not store external drafts", new CorrectionEngine().Correct("превет") == "привет");
        }
        foreach (string mode in new[] {"click","dismiss","switch","changed","suffix","lost","pause","typing","disabled","rejected"})
        {
            var target = field with {App=Messenger.Editor};
            var input = new FakeInput { Draft = new("pm","Я думаю что","завтра") };
            var monitor = new ChatMonitor(new CorrectionEngine(),input);
            var learned=new List<TextEdit>();
            monitor.Accepted += learned.Add;
            Wait(monitor.Poll(target));
            input.Draft = new("pm","Я думаю что\u00a0","завтра");
            input.Stamp++;
            Wait(monitor.Poll(target, hints: mode != "disabled"));
            check("external suggestion waits for click " + mode, input.Writes==0 &&
                (mode=="disabled" ? monitor.Suggestion==null : monitor.Suggestion?.Edit.After=="Я думаю, что"));
            if (mode=="dismiss") monitor.Dismiss();
            if (mode=="pause") monitor.Reset();
            if (mode=="lost") input.Active=false;
            if (mode=="changed") input.Draft=input.Draft with {Text="different"};
            if (mode=="suffix") input.Draft=input.Draft with {Suffix="другое"};
            if (mode=="switch") input.Draft=input.Draft with {Identity="other"};
            if (mode=="typing") input.OnVerify=()=>input.Stamp++;
            if (mode=="rejected") input.AfterFirstWrite=()=>input.Draft=new("pm","Я думаю что\u00a0","завтра");
            input.Stamp++;
            Wait(monitor.Accept(target));
            check("external acceptance " + mode, mode=="click"
                ? input.Writes==1 && input.Draft==new ChatDraft("pm","Я думаю, что\u00a0","завтра")
                : input.Writes==(mode=="rejected" ? 1 : 0));
            check("manual learning receives the full confirmed suggestion only "+mode, mode=="click"
                ? learned is [{ Before:"Я думаю что", After:"Я думаю, что" }] : learned.Count==0);
            if (mode=="click")
            {
                monitor.RequestUndo(target);
                Wait(monitor.Poll(target));
                check("external undo restores NBSP", input.Draft.Text=="Я думаю что\u00a0");
            }
        }
        {
            var mid=new ChatSession(new CorrectionEngine());
            mid.Observe(new("pm","превет","мир"));
            check("fix before caret preserves text after caret",mid.Observe(new("pm","превет ","мир"))?.Result ==
                new ChatDraft("pm","привет ","мир"));
            mid.Reset();
            mid.Observe(new("pm","превет"," мир"));
            check("moving across a separator cannot trigger a fix",mid.Observe(new("pm","превет ","мир"))==null);
        }
        foreach (string state in new[] { "off", "ru", "en", "failed", "rejected", "different", "lost", "late",
            "manual input", "pause", "typo", "held" })
        {
            string word = state == "en" ? "руддщ" : state == "typo" ? "превет" : "ghbdtn";
            var input = new FakeInput { Draft = new("one", word), Failure = state == "failed" };
            var monitor = new ChatMonitor(new CorrectionEngine(), input);
            var target = field with { App = state == "en" ? Messenger.Discord : Messenger.Telegram };
            Wait(monitor.Poll(target));
            input.Stamp = 930;
            input.Draft = new("one", word + " ");
            input.OnConfirm = () =>
            {
                if (state == "lost") input.Active = false;
                if (state == "rejected") input.Draft = new("one", word + " ");
                if (state == "different") input.Draft = new("two", "привет ");
                if (state == "manual input") input.Stamp++;
                if (state == "late") input.Now += 600;
                if (state == "held") input.Held = true;
                if (state == "pause") monitor.Reset();
            };
            if (state == "off") Wait(monitor.Poll(target));
            else Wait(monitor.Poll(target, true));
            check("chat post-edit language " + state, input.Writes == 1 &&
                (state == "ru" ? input.Languages is [TypingLanguage.Russian] :
                    state == "en" ? input.Languages is [TypingLanguage.English] : input.Languages.Count == 0));
            if (state is "rejected" or "different" or "lost" or "manual input" or "late" or "held")
                check("unconfirmed changes never appear as applied " + state, monitor.Feedback == null);
            if (state == "ru")
            {
                monitor.RequestUndo(target);
                Wait(monitor.Poll(target, true));
                check("undo never switches back on its own", input.Writes == 2 && input.Languages.Count == 1);
            }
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
            var input = new FakeInput();
            var monitor = new ChatMonitor(new CorrectionEngine(), input);
            var target = field with { App = Messenger.Browser };
            Wait(monitor.Poll(target));
            input.Stamp = 920;
            Wait(monitor.Poll(target)); // UIA is still one update behind at 80ms.
            input.Now += 95;
            input.Draft = new("one", "превет ");
            Wait(monitor.Poll(target));
            check("delayed browser text after the first timer interval", input.Writes == 1 && input.Draft.Text == "привет ");
            input.Stamp = 1020;
            Wait(monitor.Poll(target));
            input.Now += 95;
            Wait(monitor.Poll(target));
            int reads = input.Reads;
            Wait(monitor.Poll(target));
            check("one retry only for unchanged text", reads == input.Reads && input.Writes == 1);
        }
        foreach (var reason in new[]{ ChatOutcome.Unsupported, ChatOutcome.Extension, ChatOutcome.Protected })
        {
            var input = new FakeInput { Draft = null, ReadFailure = reason };
            var monitor = new ChatMonitor(new CorrectionEngine(), input);
            Wait(monitor.Poll(field));
            Wait(monitor.Poll(field));
            check("no repeated UIA reads in an idle search field", input.Reads == 1 && input.Writes == 0);
            check("report skipped editor without content "+reason, monitor.LastOutcome==reason);
            check("blocked provider stays at idle rate "+reason,monitor.SuggestedInterval==95);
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
                input.Stamp++;
                Wait(monitor.Poll(field));
                Wait(monitor.Poll(field));
                check("a mouse event without a text change keeps the last verified outcome",
                    monitor.LastOutcome==ChatOutcome.Corrected && input.Writes==1);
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
