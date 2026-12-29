using Untypo.Rules;

internal static class ContextTests
{
    public static int Run()
    {
        var editor = new CorrectionEngine();
        int passed = 0;
        void Check(string input, string expected)
        {
            string actual = editor.CorrectMessage(input);
            if (actual != expected) throw new Exception($"{input} → {actual}, expected {expected}");
            passed++;
        }
        foreach (var word in new[] { "вооот", "coool", "дааа", "noooo", "ууух", "heeeey" })
        {
            Check(word,word);
            if (editor.HintAt(word + " ",word.Length+1) != null) throw new Exception("Unexpected hint: " + word);
        }
        Check("только что ншаёл адрес","только что нашёл адрес");
        Check("холодный дждь","холодный дождь");
        Check("потом скачаал оба файла","потом скачал оба файла");
        Check("we bought a mvie","we bought a movie");
        Check("the light is bsck","the light is back");
        Check("let me check the sharnig settings","let me check the sharing settings");
        Check("name Coool","name Coool");
        Check("ахаах","ахаах");
        Check("on Frifay","on Friday");
        Check("Tuesday or Wednedsay","Tuesday or Wednesday");
        Check("25 Decmeber","25 December");
        Check("до вторнкиа","до вторника");
        Check("по воскресеньяям","по воскресеньям");
        Check("12 феврлая","12 февраля");
        Check("Alex or Monady","Alex or Monady");
        Check("in May","in May");
        Check("git log on Frifay","git log on Frifay");
        Check("можно добавиь папку", "можно добавить папку");
        Check("вы провериил ссылку", "вы проверили ссылку");
        Check("буду тестиорвать заново", "буду тестировать заново");
        Check("гле встречаемся", "где встречаемся");
        Check("знаешь кгда вернёмся", "знаешь когда вернёмся");
        Check("встреть мня вечером", "встреть меня вечером");
        Check("мы тбя оень ждём", "мы тебя очень ждём");
        Check("пора домй", "пора домой");
        Check("let us chek again", "let us check again");
        Check("спасиbо за пoмoщь", "спасибо за помощь");
        Check("аnswеr soon", "answer soon");
        Check("ghjdth. позже", "проверю позже");
        foreach (string text in new[] { "Тайр приехал", "учитывай EXIF", "пишу в docx", "AVIF", "heif", "AppX", "apng",
            "вопроce", "ceтки", "ukаза" })
            Check(text,text);
        Check("Превет, сохрани docx", "Привет, сохрани docx");
        foreach (string code in new[] { "let ghbdtn = false", "const teh = 21", "class prevet extends Base",
            "var превет = 42", "def teh(x)", "  function ghbdtn () {}" }) Check(code,code);
        Check("let us sned it", "let us send it");
        Check("we fflash twice", "we flash twice");
        Check("I bbring snacks", "I bring snacks");
        Check("они ттут", "они тут");
        Check("ББудем рядом", "Будем рядом");
        Check("they wi ndow shop", "they window shop");
        Check("открой окн о", "открой окно");
        Check("почемуони молчат", "почему они молчат");
        Check("we do needthe report","we do need the report");
        Check("скажи се годня", "скажи сегодня");
        foreach (string text in new[] { "a way out", "the rapist", "на встречу", "по этому делу", "стоит на месте",
            "see readme", "check justfile", "our codeowners", "open dockerfile", "покажи роут", "we use whereis" })
            Check(text,text);
        foreach (string text in new[] { "встреть Барта", "Гле", "барт", "я мгу", "эт норм", "парк Гле", "tell me chek",
            "мы закончил", "я увидел провериил", "привет ChatГПТ", "прoеKT", "мой ник пpoект",
            "let us chek.json", "npm install chek", "почта спасиbо@example.test", "https://example.org/пpoект" })
            Check(text,text);
        Check("we must tke care","we must take care");
        Check("you could sve that","you could save that");
        Check("i saw yur ticket","i saw your ticket");
        Check("last wek in town","last week in town");
        Check("хочу вернуься","хочу вернуться");
        Check("ты взл куртку","ты взял куртку");
        Check("можно подключиься","можно подключиться");
        Check("по-моемк","по-моему");
        Check("whaat’s up","what’s up");
        Check("thhey're on time","they're on time");
        foreach (string text in new[]{"tke","sve","my LTE","you can see","you can sew","we must ski","the fund",
            "a fight","код tke","we must @tke","открой tke.io","npm run tke"})
            Check(text,text);
        foreach (var text in new[]{"after the reboot","you can sew","he will sip","the sow","they said yup",
            "your CPU","our gpu","я из конфы","ты из нового чата","милота","после ребута всё нормально",
            "пора чилить","откати до мержа","помоги с LDAP","this is my LTE","дома есть кот"})
            Check(text,text);
        editor.Mode = CorrectionMode.Cautious;
        Check("we must tke","we must tke");
        Check("вы провериил", "вы провериил");
        Check("пpoект", "пpoект");
        editor.Mode = CorrectionMode.Balanced;
        editor.Ignored.UnionWith(["проверили", "проект"]);
        Check("вы провериил", "вы провериил");
        Check("пpoект", "пpoект");
        return passed;
    }
}
