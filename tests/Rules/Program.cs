using Untypo.Rules;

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
Equal("спасибо", engine.Correct("cgfcb,j"), "punctuation inside a layout error");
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

Console.WriteLine($"Rules: {total - failed}/{total} passed");
return failed == 0 ? 0 : 1;
