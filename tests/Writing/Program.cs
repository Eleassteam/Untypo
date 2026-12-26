using Untypo.Writing;
using static Untypo.Writing.ActionKind;

try
{
    await Run(args);
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static async Task Run(string[] args)
{
    int passed = 0;
    void Expect(bool condition, string name)
    {
        if (!condition)
            throw new InvalidOperationException(name);
        passed++;
    }

    const string ru = "Слушай, я сегодня немного занят, поэтому, скорее всего, не смогу приехать к вам вечером.";
    const string en = "Well, I wanted to let you know that I cannot make it at 7:30.";
    var choices = new (ActionKind kind, int level, string input, string expected)[]
    {
        (Shorten, 1, "Слушай, я завтра не смогу к 15:40.", "Я завтра не смогу к 15:40."),
        (Shorten, 2, "Слушай, в данный момент я не могу.", "Сейчас я не могу."),
        (Shorten, 3, "У нас нет возможности прийти 3 июня.", "Мы не можем прийти 3 июня."),
        (Shorten, 3, "Не слушай, я не уверен.", "Не слушай, я не уверен."),
        (Shorten, 3, "Я не могу и не буду.", "Я не могу и не буду."),
        (Shorten, 3, "Кстати, не в 12, а в 15.", "Не в 12, а в 15."),
        (Shorten, 1, "Слушай, iOS не работает.", "iOS не работает."),
        (Shorten, 1, "Слушай,  ", "Слушай,  "),
        (Shorten, 1, ru, "Я сегодня немного занят, поэтому, скорее всего, не смогу приехать к вам вечером."),
        (Shorten, 2, ru, "Я сегодня немного занят, поэтому, вероятно, не смогу приехать к вам вечером."),
        (Shorten, 3, ru, "Сегодня слегка занят и, вероятно, не смогу приехать к вам вечером."),
        (Shorten, 3, "Я завтра немного занята, поэтому, скорее всего, не смогу в 14:30.", "Завтра слегка занята и, вероятно, не смогу в 14:30."),
        (Shorten, 1, en, "I wanted to let you know that I cannot make it at 7:30."),
        (Shorten, 2, en, "I cannot make it at 7:30."),
        (Shorten, 3, en, "I can't make it at 7:30."),
        (Shorten, 3, "Я вчера не работал.", "Я вчера не работал."),
        (Expand, 3, "I'm sorry, I won't be there at 5.", "I am sorry, I will not be there at 5."),
        (Expand, 3, "Файл весит 12 МБ.", "Файл весит 12 МБ."),
        (Expand, 1, "Спс за помощь!", "Спасибо за помощь!"),
        (Formal, 1, "Привет, Даня!", "Здравствуйте, Даня!"),
        (Formal, 2, "Привет, скинь файл.", "Здравствуйте, пришлите файл."),
        (Formal, 3, "https://foo.ru/привет @скинь #привет", "https://foo.ru/привет @скинь #привет"),
        (Casual, 1, "Здравствуйте!", "Привет!"),
        (Formal, 3, "Ты не готов к пятнице?", "Ты не готов к пятнице?"),
        (Formal, 3, "Ты можешь прислать отчёт?", "Вы можете прислать отчёт?"),
        (Formal, 1, "Hey, can you send it? Thanks!", "Hello, can you send it? Thanks!"),
        (Formal, 2, "Hey, can you send it? Thanks!", "Hello, could you send it? Thank you!"),
        (Formal, 3, "Hey, can you send it? Thanks!", "Hello, could you please send it? Thank you!"),
        (Formal, 3, "Can you please check?", "Could you please check?"),
        (Formal, 3, "Я передал привет. Вчера пришли мне письма.", "Я передал привет. Вчера пришли мне письма."),
        (Casual, 2, "Здравствуйте, вы можете прислать отчёт?", "Привет, ты можешь прислать отчёт?"),
        (Casual, 3, "Hello, could you please send it? Thank you!", "Hey, can you send it? Thanks!"),
        (Casual, 3, "Мне было хорошо.", "Мне было хорошо."),
        (Synonym, 2, "Крутая!", "Отличная!"),
        (Synonym, 1, "крутые", "классные"),
        (Synonym, 2, "крутое", "отличное"),
        (Synonym, 3, "beautiful", "stunning"),
        (Synonym, 1, "крутой", "классный"),
        (Synonym, 2, "Крутой!", "Отличный!"),
        (Synonym, 3, "  КРУТОЙ ", "  ЗДОРОВСКИЙ "),
        (Synonym, 2, "неизвестное_слово", "неизвестное_слово"),
        (Thought, 1, "напиши что я задержусь на 20 минут", "Я задержусь на 20 минут."),
        (Thought, 1, "Когда встреча?", "Когда встреча?"),
        (Thought, 1, "завтра не смогу встреча перенести четверг желательно после обеда извини", "Извини, завтра не смогу. Можем перенести встречу на четверг, желательно после обеда?"),
        (Thought, 1, "сегодня не могу перенести созвон на пятницу в 14:30", "Сегодня не могу перенести созвон на пятницу в 14:30."),
        (Thought, 1, "write that i won't be there at 7:45", "I won't be there at 7:45."),
        (Thought, 1, "напиши что я задержусь минут на 20", "Я задержусь минут на 20."),
        (Thought, 1, "скажи, что встреча в 17:30", "Встреча в 17:30."),
        (ReplyYes, 1, "Сможешь?", "Да, смогу."),
        (ReplyNo, 1, "Сможешь?", "К сожалению, не получится."),
        (ReplyClarify, 1, "Встреча?", "Можешь уточнить детали?"),
        (ReplyLater, 1, "Встреча?", "Давай выберем другое время?"),
        (ReplyNo, 1, "Can you come?", "Sorry, I can't."),
        (ReplyYes, 1, "  ", "  "),
        (Translate, 1, "Do not translate", "Do not translate"),
    };
    foreach (var (kind, level, input, expected) in choices)
    {
        var output = Writer.Quick(kind, input, level);
        Expect(output == expected, $"{kind}({level}) {input} -> {output}, expected {expected}");
    }

    const string models = """
        {"models":[
          {"name":"qwen2.5:3b-instruct","size":1900000000},
          {"name":"qwen3-embedding:0.6b","size":639000000},
          {"name":"fake:latest","remote_host":"https://example.com","size":1800000000},
          {"name":"aliased:latest","remote_model":"some-model","size":1800000000},
          {"name":"big:cloud","size":1800000000},
          {"name":"big:7b-cloud","size":1800000000},
          {"name":"http://example.com","size":800000000},
          {"name":"other","size":0}
        ]}
        """;
    Expect(LocalModels.Parse(models).SequenceEqual(["qwen2.5:3b-instruct"]), "local models only");
    Expect(LocalModels.Parse("""{"models":[null, {"name":false}]}""").Length == 0, "untrusted model data");

    Expect(Writer.ChangedFacts(Shorten, "Не могу в 15:40.", "Могу в 15:40."), "lost negation");
    Expect(Writer.ChangedFacts(Formal, "Смогу в 15:40.", "Смогу в 15:00."), "changed time");
    Expect(!Writer.ChangedFacts(Thought, "не приду 3 мая", "Я не приду 3 мая."), "stable details");
    Expect(!Writer.ChangedFacts(ReplyNo, "Придёшь?", "Нет."), "reply can negate the source");

    Expect(Writer.ChangedFacts(Shorten, ru, "Сегодня занят, не смогу приехать к вам вечером."), "lost uncertainty");
    Expect(Writer.ChangedFacts(Shorten, ru, "Сегодня немного занят и, вероятно, не смогу приехать к вам утром."), "changed part of day");
    Expect(Writer.ChangedFacts(Thought, "I probably won't be there at 15:00.", "I won't be there at 15:00."), "lost probability");
    Expect(Writer.ChangedFacts(Shorten, "Не смогу приехать.", "Не приеду."), "changed ability");
    Expect(!Writer.ChangedFacts(Shorten, ru, Writer.Quick(Shorten, ru, 3)), "safe shortened demo");
    Expect(!Writer.ChangedFacts(Expand, "I can't in the morning.", "I cannot in the morning."), "same English denial");

    var offline = new Writer("");
    var quick = await offline.RewriteAsync(Shorten, "Слушай, не сейчас.");
    Expect(quick is {Text: "Не сейчас.", UsedModel: false, Notice: not null}, "offline rewrite");
    var skipped = await offline.RewriteAsync(Translate, "Please translate");
    Expect(skipped is { Text: "Please translate", UsedModel: false, Notice: not null }, "no invented translation");
    var cloud = await new Writer("demo:cloud").RewriteAsync(Formal, "Привет!");
    Expect(cloud is { Text: "Здравствуйте!", UsedModel: false, Notice: not null }, "cloud model refused");
    try
    {
        await offline.RewriteAsync(Shorten, "Слушай, я не могу.", cancellationToken: new CancellationToken(true));
        throw new Exception("caller cancellation ignored");
    }
    catch (OperationCanceledException) { passed++; }

    using var local = new HttpClient(new SimulatedOllama(models))
    {
        BaseAddress = new Uri("http://127.0.0.1:11434/api/")
    };
    var simulated = new Writer("qwen2.5:3b-instruct", local);
    var success = await simulated.RewriteAsync(Thought, "  не приду завтра в 16:45  ");
    Expect(success is { Text: "  Я не приду завтра в 16:45.  ", UsedModel: true, Notice: null }, "chat response and selection boundaries");

    foreach (var input in new[] { "broken", "truncated", "remote", "thoughts", "lost time", "wrong role" })
    {
        var invalid = await simulated.RewriteAsync(Formal, input);
        Expect(!invalid.UsedModel && invalid.Text == input && invalid.Notice != null, $"unsafe model output: {input}");
    }
    var unsupported = await simulated.RewriteAsync((ActionKind)999, "sample");
    Expect(!unsupported.UsedModel && unsupported.Text == "sample", "unsupported operation");
    var noAlias = await new Writer("fake:latest", local).RewriteAsync(Translate, "must never reach chat");
    Expect(!noAlias.UsedModel && noAlias.Notice != null, "refused cloud alias");

    if (args.Contains("--ollama"))
    {
        var writer = new Writer();
        var available = await writer.ModelsAsync();
        Expect(available.Contains("qwen2.5:3b-instruct"), "qwen2.5:3b-instruct must be installed");
        var result = await writer.RewriteAsync(Thought, "напиши что я не смогу приехать завтра в 15:40");
        Console.WriteLine($"Ollama: {result.Text} {result.Notice}");
        Expect(result.UsedModel && result.Text.Contains("не ") && result.Text.Contains("15:40"), "preserve denial and time");
    }
    Console.WriteLine($"Writing: {passed} passed");
}

sealed class SimulatedOllama(string models) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        static HttpResponseMessage Json(string json) => new() { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

        if (request.Method == HttpMethod.Get && request.RequestUri?.AbsoluteUri == "http://127.0.0.1:11434/api/tags")
            return Json(models);
        if (request.Method != HttpMethod.Post || request.RequestUri?.AbsoluteUri != "http://127.0.0.1:11434/api/chat")
            throw new Exception("Unexpected endpoint");
        using var body = System.Text.Json.JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        var data = body.RootElement;
        if (data.GetProperty("model").GetString() != "qwen2.5:3b-instruct" || data.GetProperty("stream").GetBoolean())
            throw new Exception("Unexpected model or stream");
        var text = data.GetProperty("messages")[1].GetProperty("content").GetString()?.Trim();
        return Json(text switch
        {
            "не приду завтра в 16:45" => """{"done":true,"done_reason":"stop","message":{"role":"assistant","content":"Я не приду завтра в 16:45."}}""",
            "broken" => "{",
            "truncated" => """{"done":true,"done_reason":"length","message":{"role":"assistant","content":"Stopped..."}}""",
            "remote" => """{"done":true,"remote_host":"https://example.com","message":{"role":"assistant","content":"remote response"}}""",
            "thoughts" => """{"done":true,"message":{"role":"assistant","content":"internal thoughts</think> response"}}""",
            "lost time" => """{"done":true,"message":{"role":"assistant","content":"tomorrow"}}""",
            "wrong role" => """{"done":true,"message":{"role":"system","content":"wrong"}}""",
            _ => throw new Exception("Unexpected request")
        });
    }
}
