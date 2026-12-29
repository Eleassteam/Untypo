using Untypo.Rules;

if (args is ["--parity", var file])
{
    var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
    var desktop = new CorrectionEngine();
    int rows = 0;
    foreach (string line in File.ReadLines(file))
    {
        var row = System.Text.Json.JsonSerializer.Deserialize<ParityCase>(line, options)!;
        desktop.Mode = Enum.Parse<CorrectionMode>(row.Mode,true);
        var actual = desktop.AtCaret(row.Text,row.Text.Length);
        var hint = actual == null ? desktop.HintAt(row.Text,row.Text.Length) : null;
        rows++;
        if (row.Change != actual || row.Hint != hint)
            throw new Exception($"Desktop/browser mismatch at row {rows}, mode {row.Mode}");
    }
    Console.WriteLine($"Desktop/browser parity: {rows} boundaries");
    return rows > 0 ? 0 : 1;
}

int total = 0, failed = 0;
void Equal<T>(T expected, T actual, string scenario)
{
    total++;
    if (EqualityComparer<T>.Default.Equals(expected, actual)) return;
    failed++;
    Console.Error.WriteLine($"{scenario}: expected [{expected}], got [{actual}]");
}

var engine = new CorrectionEngine();
TextEdit? Last(string text) => engine.AtCaret(text, text.Length);

var chat = new CorrectionEngine { Snippets = new() { ["/спс"] = "Спасибо!" } };
TextEdit? AtChat(string text, int added = 1) => chat.AtMessageBoundary(text, text.Length - added);
Equal(new TextEdit(0,"превет","привет"), AtChat("превет "), "chat typing boundary");
Equal(new TextEdit(0,"превет","привет"), AtChat("превет м", 2), "chat typing fast boundary");
Equal(new TextEdit(2,"превет","привет"), AtChat("**превет** "), "chat bold typing");
Equal(new TextEdit(2,"незнаю","не знаю"), AtChat("я незнаю!"), "chat punctuation");
Equal(new TextEdit(0,"cgfcb,j","спасибо"), AtChat("cgfcb,j\u00a0"), "chat nonbreaking space");
foreach (var protectedText in new[] { "/спс ", "@превет ", "#превет ", "https://site.test/(превет) ",
    "`превет ", "```\nпревет ", "<:превет:12345> ", "превет  ", "превет.рф ", "превет\n", "превет", "🤖 " })
    Equal(null, AtChat(protectedText), "no automatic chat edit " + protectedText);
string Message(string text) => chat.CorrectMessage(text);
Equal("привет  я не смогу в 15:40\r\n  спасибо 🙌  ", Message("превет  я не смогу в 15:40\r\n  cgfcb,j 🙌  "), "chat spacing, case and facts");
Equal("/спс @превет #превет привет", Message("/спс @превет #превет превет"), "chat slash commands and names");
Equal("Спасибо!", chat.Correct("/спс"), "snippets still expand outside chat");
Equal("**привет** ||не знаю|| __сегодня__ ~~the~~ *привет*",
      Message("**превет** ||незнаю|| __севодня__ ~~teh~~ *ghbdtn*"), "chat markup is kept around words");
Equal("привет <@123> <:teh:456> <#123> :teh: <t:1345678900:R>",
      Message("превет <@123> <:teh:456> <#123> :teh: <t:1345678900:R>"), "Discord mentions and emoji");
Equal("https://example.org/(превет) [link](https://example.org/teh) the",
      Message("https://example.org/(превет) [link](https://example.org/teh) teh"), "chat URL and Markdown destination");
Equal("`**превет**` \n```\nпревет\n```\nпривет", Message("`**превет**` \n```\nпревет\n```\nпревет"), "chat code spans");
Equal("**привет** `unfinished превет", Message("**превет** `unfinished превет"), "chat unfinished code");
Equal("foo__teh__bar ||привет!||", Message("foo__teh__bar ||превет!||"), "chat identifier and spoiler");
Equal(null, AtChat("открой teh."), "wait for a possible domain");
Equal(new TextEdit(0,"teh.","the."), AtChat("teh. "), "chat waits for separator after period");
Equal(null, AtChat("введи /ban ghbdtn "), "inline slash argument");
Equal("введи /ban ghbdtn", Message("введи /ban ghbdtn"), "manual inline slash argument");
Equal("привет. спасибо: правильно!", Message("превет. cgfcb,j: правильно!"), "manual chat correction keeps punctuation");
chat.AutoLayout = false;
chat.Ignored.Add("севодня");
chat.Personal["гитхаб"] = "GitHub";
Equal("ghbdtn **севодня** GitHub", Message("ghbdtn **севодня** гитхаб"), "chat respects personal preferences");

Equal(new TextEdit(3, "Превет", "Привет"), Last("🦊 Превет!"), "UTF-16 offsets");
Equal(new TextEdit(0, "teh", "the"), engine.AtCaret("teh fox", 4), "middle of document");
Equal(new TextEdit(0, "незнаю", "не знаю"), Last("незнаю "), "split joined words");
Equal(new TextEdit(1, "СЕВОДНЯ", "СЕГОДНЯ"), Last("«СЕВОДНЯ»"), "quoted uppercase");
Equal(new TextEdit(0, "превет", "привет"), Last("превет\r\n"), "Windows newline");
Equal(null, Last("превет"), "unfinished word");
Equal(null, Last("превет  "), "do not reapply on second space");
Equal(null, engine.AtCaret("teh ", -1), "negative caret");
Equal(null, engine.AtCaret("teh ", 5), "caret past end");
Equal(null, engine.AtCaret("teh.org", 4), "domain at caret");
Equal("the. привет: the...", engine.Correct("teh. превет: teh..."), "manual correction preserves punctuation");
Equal(null, Last("REcieVe "), "mixed case identifier");
Equal(null, Last("щас "), "intentional slang");
Equal(null, Last("🤔 "), "emoji");
Equal("я короче сегодня не знаю во сколько освобожусь",
      engine.Correct("я кароче севодня незнаю ва скока освобожусь"), "RU sentence");
Equal("The quick fox,\r\nreceive!", engine.Correct("Teh quick fox,\r\nrecieve!"), "EN with punctuation");
Equal("Привет Hello", engine.Correct("пРИВЕТ hELLO"), "inverted Caps Lock on known words");
Equal("Привет", engine.Correct("пРЕВЕТ"), "Caps Lock and typo together");
Equal("iPHONE iOS ПРИВЕТ GitHub", engine.Correct("iPHONE iOS ПРИВЕТ GitHub"), "preserve names and deliberate caps");
Equal("привет", engine.Correct("превет"), "final word");
Equal("«Привет!» — спасибо…", engine.Correct("«Превет!» — спосибо…"), "punctuation");
Equal("", engine.Correct(""), "empty selection");
foreach (var s in new[] {
    "https://teh.test/превет", "teh@example.org", "name@teh.org", "user+teh@example.org",
    "C:\\notes\\teh", "@превет", "#превет", "my_teh", "teh123", "foo-teh", "пРевет",
    "file.teh", "teh.json", "obj.teh()", "teh()", "teh() => null", "teh=123", "превет/тест",
    "превет@example.org", "превет_тест", "непревет", "abcпревет", "teh's"
})
{
    Equal(s, engine.Correct(s), "protected token");
    Equal(null, Last(s + " "), $"protected typing: {s}");
}
Equal("the " + "\u0060teh fox\u0060 the", engine.Correct("teh \u0060teh fox\u0060 teh"), "inline code");
Equal(null, Last("\u0060\u0060\u0060cs\nvar foo = teh "), "fenced code");
Equal("Привет, мир!", engine.Correct("Ghbdtn, vbh!"), "EN keys to RU");
Equal("HELLO", engine.Correct("РУДДЩ"), "RU keys to EN");
Equal("держи меня за руку", engine.Correct("держи меня за руку"), "real Russian words are not a layout error");
foreach (var phrase in new[] { "turn on my camera", "we need a ticket", "go to sleep", "пишу из дома",
    "работаю в офисе", "сегодня не работаю", "загляни", "подвинь", "move a lot" })
    Equal(phrase,engine.CorrectMessage(CorrectionEngine.SwitchLayout(phrase)),"layout run: " + phrase);
Equal(new TextEdit(5,"щт ьн сфьукф","on my camera"),engine.AtMessageBoundary("turn щт ьн сфьукф ",17), "layout run supports one-step undo");
Equal(null,engine.AtMessageBoundary("turn щт ьн сфьукф ",11),"layout anchor may not be a paste");
Equal("мечтаю. Читаю. отправляю. завершаю!",engine.CorrectMessage("vtxnf.. Xbnf.. jnghfdkz.. pfdthif.!"),"layout period followed by sentence punctuation");
foreach (var phrase in new[] { "на море", "на связи", "не откроется", "я про музыку", "я за проект",
    "выйди", "give it", "call me", "good job" })
    Equal(phrase, engine.CorrectMessage(CorrectionEngine.SwitchLayout(phrase)), "corroborated layout: " + phrase);
foreach (var safe in new[] { "это не на английском", "Ли и Ян", "Jon и Max на месте", "Tim is in Berlin",
    "Mark ше", "send гы", "check Ше", "Пётр and Jane", "have you met Иван?", "git switch yf cdzpb" })
    Equal(safe, engine.CorrectMessage(safe), "protected layout: " + safe);
Equal("крем для рук camera", engine.CorrectMessage("крем для рук сфьукф"), "do not rewrite a valid short noun");
Equal("5 шт camera", engine.CorrectMessage("5 шт сфьукф"), "keep units after a number");
Equal("git add d jabct",engine.CorrectMessage("git add d jabct"),"no layout inside commands");
Equal("я yt дома",new CorrectionEngine {Ignored = new() { "yt" }}.CorrectMessage("я yt ljvf"),"ignored layout fragment");
Equal("спасибо", engine.Correct("cgfcb,j"), "punctuation inside a layout error");
Equal("я работаю, думаю и делаю", engine.Correct("я hf,jnf., levf. и ltkf."), "a period key can finish a Russian word");
Equal("так; привет!", engine.Correct("nfr; ghbdtn!"), "keep a real separator after a layout prefix");
Equal("hello мир", engine.Correct("hello мир"), "leave normal words");
Equal("Привет мир", CorrectionEngine.SwitchLayout("Ghbdtn vbh"), "manual RU layout");
Equal("Hello world", CorrectionEngine.SwitchLayout("Руддщ цщкдв"), "manual EN layout");
Equal("Ghbdtn vbh", CorrectionEngine.SwitchLayout("Привет мир"), "manual reverse");
engine.AutoLayout = false;
Equal("Ghbdtn привет", engine.Correct("Ghbdtn превет"), "disable only layout");
engine.AutoLayout = true;
engine.Snippets = new() { ["/почта"] = "user@example.org", ["brb"] = "be right back" };
Equal(new TextEdit(2, "/почта", "user@example.org"), Last("я /почта "), "expand snippet");
Equal("be right back!", engine.Correct("/brb!"), "unprefixed snippet key");
Equal("/missing https://t.me/brb brb", engine.Correct("/missing https://t.me/brb brb"), "skip non-commands");
engine.Ignored = ["Превет", "ghbdtn"];
Equal("превет ПРЕВЕТ Ghbdtn", engine.Correct("превет ПРЕВЕТ Ghbdtn"), "case-insensitive exceptions");
engine.Ignored.Clear();
Equal("привет", engine.Correct("превет"), "remove exception");

Equal("привет спасибо завтра сегодня пожалуйста сейчас",
    engine.Correct("пирвет сапсибо затвра сгеодня пожлауйста сйечас"), "frequent mobile transpositions");
Equal("действительно извини позвоню через несколько минут",
    engine.Correct("действтельно извнии позовню черзе несоклько минту"), "chat transpositions");
Equal("message tomorrow thanks please definitely example",
    engine.Correct("messaeg tomrrow thnaks plesae defintely exampel"), "English transpositions");
Equal("встреча вечером", engine.Correct("dcnhtxf dtxthjv"), "layout in a sentence");
Equal("meeting later", engine.Correct("ьууештп дфеук"), "English meeting in RU layout");
Equal("пока я дома", engine.Correct("gjrf я ljvf"), "RU layout in mixed input");
Equal(new TextEdit(3, "Сапсибо", "Спасибо"), Last("✨  Сапсибо "), "fresh rule at caret");
foreach (string phrase in new[] {
    "щас спс пж чё чо норм крч короч хз оч рил имба бро лол окей ааааа приветик",
    "нет нету топ сам вас раз мой мне два для что руку рун руки вся мир есть",
    "who where here hey open up name yes no good help user text file time work",
    "API URL HTTP HTML SQL TLS CSS GPU CPU DNS PDF USB SDK XML UTC FPS CSV",
    "iOS iPhone macOS eBay JavaScript untypo foo.bar x64 WiFi GitHub",
    "https://сгеодня.рф/сапсибо?key=пирвет @сапсибо #пирвет login@пирвет.ru",
    "пирвет.рф D:\\docs\\пиРвет.txt example.com/messaeg tmp_messaeg test-messaeg"
})
    Equal(phrase, engine.Correct(phrase), "preserve valid or protected input");
Equal("Привет мир! Как дела?", engine.Polish("превет  мир!как дела ?"), "manual prose cleanup");
Equal("«Привет мир! Как дела?»", engine.Polish("«превет  мир!как дела ?»"), "quoted prose");
Equal("Спасибо, уже еду. Буду в 17:45!", engine.Polish("спосибо ,уже  еду. буду в 17:45 !"), "comma and time");
Equal("Цена 1 200,50 руб. за 3.5 кг", engine.Polish("цена 1 200,50 руб. за 3.5 кг"), "units and decimal separators");
Equal("Ответ API v1.2.3, код HTTP 404.", engine.Polish("ответ API v1.2.3,  код HTTP 404."), "acronyms and versions");
Equal("iOS и macOS. GitHub и eBay.", engine.Polish("iOS и macOS. GitHub и eBay."), "brand capitalization");
Equal("Сайт https://teh.test/a?x=1&y=2 и @превет. Пиши на teh@example.org",
    engine.Polish("сайт https://teh.test/a?x=1&y=2 и @превет. пиши на teh@example.org"), "links, mentions and emails");
Equal("example.org @teh #превет /hello", engine.Polish("example.org @teh #превет /hello"), "protected tokens at start");
Equal("Код \u0060превет  мир!как ?\u0060, затем привет.",
    engine.Polish("код  \u0060превет  мир!как ?\u0060 ,затем превет ."), "verbatim inline code");
Equal("Первая строка\r\n\r\n  Вторая строка\nТретья строка",
    engine.Polish("первая  строка\r\n\r\n  вторая строка\nтретья строка"), "newlines and indentation");
Equal("Hello, world! Yes?! Really?", engine.Polish("hello,world !yes?!really ?"), "Latin sentence and punctuation cluster");
Equal("привет  мир!как дела ?", engine.Correct("превет  мир!как дела ?"), "explicit cleanup only");
Equal("", engine.Polish(""), "empty prose");
Equal("  \r\n\t", engine.Polish("  \r\n\t"), "whitespace-only prose");
var polished = engine.Polish("где  ты ?я уже на месте! тел. +380 67 000 00 00");
Equal(polished, engine.Polish(polished), "cleanup is idempotent");


Equal("``превет  мир`` привет", engine.Correct("``превет  мир`` превет"), "double-backtick span stays verbatim");
Equal("Код ``превет  мир``, затем привет", engine.Polish("код  ``превет  мир`` ,затем превет"), "Polish keeps double-backtick span verbatim");
Equal("До\n````\nпревет  мир!как ?\n````\nПривет", engine.Polish("до\n````\nпревет  мир!как ?\n````\nпревет"), "Polish keeps 4-backtick fence verbatim");
Equal("the \\` the the", engine.Correct("teh \\` teh teh"), "escaped backtick outside code is literal");
Equal("<!-- превет --> привет", engine.Correct("<!-- превет --> превет"), "HTML comment span protected, prose after corrected");
Equal("to` -> ещё".Split(" -> ")[1], engine.Correct("to`"), "layout key ` converts to е");
Equal(new TextEdit(0, "/АП", "да"), new CorrectionEngine { Snippets = { ["/ап"] = "да" } }.AtCaret("/АП ", 4), "default Snippets lookup is case-insensitive");

// Shared C#/JS parity fixture: same expectations run in tests/browser/engine.test.cjs
string? repoRoot = AppContext.BaseDirectory;
while (repoRoot is not null && !File.Exists(Path.Combine(repoRoot, "tests", "fixtures", "caret_cases.json")))
    repoRoot = Path.GetDirectoryName(repoRoot);
if (repoRoot is null) throw new Exception("caret_cases.json not found from " + AppContext.BaseDirectory);
void RunSharedFixture(string fileName)
{
using var fixtureDoc = System.Text.Json.JsonDocument.Parse(
    File.ReadAllText(Path.Combine(repoRoot, "tests", "fixtures", fileName)));
int fixtureIndex = 0;
foreach (var item in fixtureDoc.RootElement.EnumerateArray())
{
    fixtureIndex++;
    var local = new CorrectionEngine();
    if (item.TryGetProperty("mode", out var mode)) local.Mode = Enum.Parse<CorrectionMode>(mode.GetString()!, true);
    if (item.TryGetProperty("dictionaryOnly", out var strict)) local.DictionaryOnly = strict.GetBoolean();
    if (item.TryGetProperty("layout", out var layoutEl) && layoutEl.ValueKind == System.Text.Json.JsonValueKind.False)
        local.AutoLayout = false;
    if (item.TryGetProperty("snippets", out var snippetsEl))
        foreach (var line in snippetsEl.GetString()!.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string key = line[..eq].Trim(), value = line[(eq + 1)..].Trim();
            if (key.StartsWith('/')) local.Snippets[key] = value; else local.Personal[key] = value;
        }
    if (item.TryGetProperty("ignored", out var ignoredEl))
        local.Ignored = CorrectionEngine.ParseIgnored(ignoredEl.GetString()!);

    string inputText = item.GetProperty("text").GetString()!;
    int caretPos = item.TryGetProperty("caret", out var caretEl) ? caretEl.GetInt32() : inputText.Length;
    TextEdit? expectedEdit = null;
    if (item.TryGetProperty("expected", out var expectedEl) && expectedEl.ValueKind == System.Text.Json.JsonValueKind.Object)
        expectedEdit = new TextEdit(expectedEl.GetProperty("start").GetInt32(), expectedEl.GetProperty("before").GetString()!,
            expectedEl.GetProperty("after").GetString()!);
    var result = fileName == "grammar.json" ? local.HintAt(inputText, caretPos) : local.AtCaret(inputText, caretPos);
    Equal(expectedEdit, result, $"{fileName} #{fixtureIndex}: {inputText.Replace("\r", "\\r").Replace("\n", "\\n")}");
}

}

Equal("информация и согласен, information!", engine.Correct("инфармация и сагласен, informtion!"), "generic full-text Correct");
RunSharedFixture("caret_cases.json");
RunSharedFixture("recognition_cases.json");
Equal("я проверю, вот видишь, не все далеко сообщения",
    engine.CorrectMessage("я провкрю, вот вмдитшь, не вск далекр сообщения"), "several kinds of edit per message");
RunSharedFixture("grammar.json");
Equal("новая таска и новую таску", Message("новая таска и новую таску"), "inflections in chat");
Equal("git add ghbdtn\nпривет", new CorrectionEngine().CorrectMessage("git add ghbdtn\nпревет"), "shell line ends at newline");
Equal("/ban ghbdtn", Message("/ban ghbdtn"), "command arguments in chat");
Equal("не знаю", Message("незнаю"), "normal chat");
Equal("📌 новая работа", Message("📌 новая рабта"), "context resolves noun");
Equal("Я думаю что это важно", new CorrectionEngine().Correct("Я думаю что это важно"), "a hint never silently rewrites prose");
Equal("привет как дела", engine.Correct("превет как дила"), "keep the context word intact");
Equal("я хочу чтобы все работало", Message("я хачу штоб все роботало"), "no military headquarters in chat");
Equal("Я сегодня не пойду домой", new CorrectionEngine().CorrectMessage("Я севодня нипайду дамой"), "use corrected words as context");
Equal("автозамена в кодексе не срабатывает", Message("автозамна в кодксе не сробатывает"), "tech vocabulary");
Equal("с дамой иду домой", Message("с дамой иду дамой"), "do not rewrite a valid noun");

total += TopicTests.Run();
total += ContextTests.Run();
var profile=new TypoProfile();
for(int i=0;i<3;i++) Equal(true,profile.Learn("проврею","проверю"),"confirmed letter swap");
Equal(false,profile.Learn("hello world","hello there"),"ignore phrases");
Equal(false,profile.Learn("ссылка","preview"),"ignore layout / language changes");
Equal(false,profile.Learn("пароль123","пароль124"),"ignore digits");
Equal(3,profile.Count,"only accepted isolated slips");
Equal("rtре",profile.Snapshot().Single().Key,"only operation and letters stored");
var adaptive=new CorrectionEngine {Profile=new TypoProfile(profile.Snapshot())};
Equal(null,new CorrectionEngine().HintAt("размре ",7),"cold profile abstains");
Equal(new TextEdit(0,"размре","размер"),adaptive.HintAt("размре ",7),"same swap in a different word");
Equal(null,adaptive.AtCaret("размре ",7),"personalisation is suggestion only");
adaptive.DictionaryOnly=true;
Equal(null,adaptive.HintAt("размре ",7),"dictionary-only blocks personalised hints");
adaptive.DictionaryOnly=false;
adaptive.Ignored.Add("размре");
Equal(null,adaptive.HintAt("размре ",7),"personal model respects exceptions");
Equal("Привет, как дела?",engine.Transliterate("Privet, kak dela?"),"preview phrase");
Equal("привет GitHub user @privet https://privet.org `privet`",engine.Transliterate("privet GitHub user @privet https://privet.org `privet`"),"translit preserves names, English, tags, links and code");
Equal("hello take notes",engine.Transliterate("hello take notes"),"preserve English");
Equal("я тебя люблю",engine.Transliterate("ya tebya lyublyu"),"manual transliteration");
Equal("сегодня буду дома",engine.Transliterate("segodnya budu doma"),"manual phrase");

Console.WriteLine($"Rules: {total - failed}/{total} passed");
return failed == 0 ? 0 : 1;

record ParityCase(string Mode, string Text, TextEdit? Change, TextEdit? Hint);
