using Untypo.Desktop;
using Untypo.Rules;

internal static class ChatBurstTests
{
    public static void Run(Action<string,bool> check)
    {
        var engine = new CorrectionEngine();
        new Preferences().Apply(engine);
        CheckObservedWords(engine,check);
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName,"tests","fixtures","sequential10.txt")))
            root = root.Parent;
        if (root == null) throw new FileNotFoundException("sequential10.txt");
        var rows = File.ReadAllLines(Path.Combine(root.FullName,"tests","fixtures","sequential10.txt"));
        foreach (int sample in new[] {8, 4, 2, 1})
        {
            int total = 0, exact = 0, controls = 0, preserved = 0;
            foreach (string line in rows)
            {
                var pieces = line.Split('|');
                var result = Replay(engine,pieces[1]+" ",sample,8);
                if (pieces[2] == "")
                {
                    controls++;
                    if (result == pieces[1]+" ") preserved++;
                    else Console.WriteLine($"CHANGED {pieces[1]} -> {result}");
                }
                else
                {
                    total++;
                    if (result == pieces[2]+" ") exact++;
                }
            }
            Console.WriteLine($"ChatSession read={sample} write=8 exact={exact}/{total}, preserved={preserved}/{controls}");
            check("unchanged controls at sample "+sample,controls==80 && preserved==controls);
            if (sample <= 2) check("fast verified typing every "+sample,total==80 && exact>=70);
        }

        check("multiple corrections waiting in one batch",
            Replay(engine,"teh teh ",1,8)=="the the ");
        check("whole unknown input stays untouched",
            Replay(engine,"teh teh ",8,8)=="teh teh ");
    }

    private static void CheckObservedWords(CorrectionEngine engine,Action<string,bool> check)
    {
        var session = new ChatSession(engine);
        ChatChange? Insert(string before,string added,string suffix="")
        {
            session.Reset();
            session.Observe(new("composer",before,suffix));
            return session.Observe(new("composer",before+added,suffix));
        }

        check("unseen final word of exact pair cannot trigger correction",
            Insert("в ","принцепе ")==null && session.Suggestion==null);
        check("visible start of final word permits correction",
            Insert("в п","ринцепе ")?.Result.Text=="в принципе ");
        var pair = engine.AtCaret("в принцепе ",11)!;
        check("native pair needs a visible start of the second word",
            !LiveSession.SafeExternalBoundary(pair,2,9) && LiveSession.SafeExternalBoundary(pair,3,8));
        check("do not suggest a phrase whose final word was pasted",
            Insert("Я думаю ","что ")==null && session.Suggestion==null);
        check("correct punctuation between spaces without touching the suffix",
            Insert("превет","!"," ещё превет ")?.Result==new ChatDraft("composer","привет!"," ещё превет "));
        check("do not search existing suffix for a boundary",
            Insert("превет","т"," превет ")==null && session.Suggestion==null);
        check("punctuation in the middle of an address is not a word boundary",
            Insert("teh","!","bar@example.com")==null && session.Suggestion==null);
        check("a phrase inside an address cannot trigger a suggestion",
            Insert("Я думаю что","!","bar@example.com")==null && session.Suggestion==null);
        check("a space separates the correction from an address",
            Insert("teh"," ","bar@example.com")?.Result==new ChatDraft("composer","the ","bar@example.com"));
        var native = new LiveSession(engine);
        var field = new Field(0,"Я думаю чтоbar@example.com",11,11,(uint)Environment.ProcessId+1,false);
        native.Observe(field,true);
        native.Observe(field with { Text=field.Text.Insert(11,"!"),Start=12,End=12 },true);
        check("native suggestion cannot split address",native.Suggestion==null);

        session.Reset();
        foreach (string text in new[] {"","te","teh ","teh te"}) session.Observe(new("composer",text));
        var first = session.Observe(new("composer","teh teh "))!;
        var actual = new ChatDraft("composer","the teh a");
        var confirmed = first.ConfirmedBy(actual)!;
        session.Sent(confirmed);
        var second = session.Observe(actual);
        check("typing during confirmation keeps the next observed word",
            second!=null && ChatTypingTests.Simulate(second)=="the the a");
        session.Sent(second!);
        check("undo keeps the letters typed during confirmation",
            session.Undo(second!.Result)?.Result==actual);
    }

    private static string Replay(CorrectionEngine engine,string input,int sample,int batch)
    {
        var session = new ChatSession(engine);
        var draft = new ChatDraft("composer","");
        session.Observe(draft);
        foreach (var chunk in input.Chunk(batch))
        {
            ChatChange? proposal = null;
            foreach (var part in chunk.Chunk(sample))
            {
                draft = draft with { Text = draft.Text + new string(part) };
                proposal = session.Observe(draft);
            }
            for (int n=0; proposal!=null; n++)
            {
                if (n > 4) throw new Exception("Repeated commit");
                draft = draft with {Text=ChatTypingTests.Simulate(proposal)};
                session.Sent(proposal);
                proposal = session.Observe(draft);
            }
        }
        return draft.Text;
    }
}
