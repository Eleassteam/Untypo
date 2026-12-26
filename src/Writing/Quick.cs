using System.Text.RegularExpressions;
using static Untypo.Writing.ActionKind;

namespace Untypo.Writing;

public sealed partial class Writer
{
    // The wheel always recomputes from the original selection, never a previous step.
    public static string Quick(ActionKind kind, string text, int level = 1)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 30_000) return text;
        level = Math.Clamp(level, 1, 3);
        var value = text.Trim();
        var ru = Regex.IsMatch(value, "[а-яА-ЯёЁ]");
        switch (kind)
        {
            case ReplyYes: return ru ? "Да, смогу." : "Yes, I can.";
            case ReplyNo: return ru ? "К сожалению, не получится." : "Sorry, I can't.";
            case ReplyClarify: return ru ? "Можешь уточнить детали?" : "Could you share the details?";
            case ReplyLater: return ru ? "Давай выберем другое время?" : "Could we pick another time?";
            case Thought:
                value = Draft(value);
                break;
            case Synonym:
                var word = value.TrimEnd('.', ',', '!', '?', ';', ':', '…');
                if (!Synonyms.TryGetValue(word, out var words)) return text;
                value = MatchCase(word, words[level - 1]) + value[word.Length..];
                break;
            case Shorten:
                value = RemoveIntro(value, @"(?:слушай|кстати|в общем|если честно|честно говоря|well|to be honest),[ \t]+");
                if (level >= 2)
                    value = RemoveIntro(value, @"(?:(?:я )?(?:хочу|хотел[аи]? бы) (?:сообщить|сказать), что|I (?:just )?(?:want|wanted) to let you know that)[ \t]+");
                if (level >= 3)
                    value = RemoveIntro(value, @"я (?=(?:сегодня|завтра|вчера) (?:немного )?занят[аы]?\b)");
                break;
        }

        if (Rules.TryGetValue(kind, out var rules))
        {
            foreach (var (strength, pattern, replacement) in rules)
            {
                if (level < strength) continue;
                value = pattern.Replace(value, m => MatchCase(m.Value, replacement));
            }
        }
        return KeepSpacing(text, value);
    }

    private static string KeepSpacing(string text, string value) =>
        text[..(text.Length - text.TrimStart().Length)] + value + text[text.TrimEnd().Length..];

    private static string Draft(string text)
    {
        text = RemoveIntro(text, @"(?:(?:напиши|скажи|ответь),?[ \t]+что|write that|tell (?:him|her|them) that)[ \t]+");
        // Only handle explicit note order. «Не могу перенести встречу» means the opposite.
        var plan = Regex.Match(text,
            @"^(?<when>сегодня|завтра|послезавтра) (?<no>не могу|не смогу) " +
            @"(?<event>встреча|встречу|звонок|созвон) перенести (?:на )?" +
            @"(?<day>понедельник|вторник|сред[ау]|четверг|пятниц[ау]|суббот[ау]|воскресенье)" +
            @"(?: (?<time>(?:желательно )?(?:утром|вечером|после обеда|до обеда|в \d{1,2}:\d{2})))?" +
            @"(?: (?<sorry>извини|извините))?[.!?]?$", IgnoreCase);
        if (plan.Success)
        {
            string Part(string name) => plan.Groups[name].Value.ToLowerInvariant();
            static string Accusative(string noun) => noun.EndsWith('а') ? noun[..^1] + "у" : noun;
            var intro = Part("sorry") is { Length: > 0 } sorry ? sorry + ", " : "";
            var time = Part("time");
            if (time.Length > 0) time = (time.StartsWith("желательно ") ? ", " : " ") + time;
            return Capitalize($"{intro}{Part("when")} {Part("no")}. Можем перенести " +
                $"{Accusative(Part("event"))} на {Accusative(Part("day"))}{time}?");
        }

        text = Capitalize(text);
        return char.IsLetterOrDigit(text[^1]) ? text + "." : text;
    }

    private static string RemoveIntro(string text, string pattern)
    {
        var start = Regex.Match(text, "^" + pattern + @"(?=\S)", IgnoreCase);
        return start.Success ? Capitalize(text[start.Length..]) : text;
    }

    private static string Capitalize(string text) =>
        text.Length == 0 || text.Length > 1 && char.IsUpper(text[1])
            ? text
            : char.ToUpperInvariant(text[0]) + text[1..];

    private static string MatchCase(string source, string target)
    {
        if (source.All(c => !char.IsLetter(c) || char.IsUpper(c))) return target.ToUpperInvariant();
        return char.IsUpper(source[0]) ? Capitalize(target) : target;
    }

    private const RegexOptions IgnoreCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // Match prose at token boundaries, skipping handles, paths and mixed identifiers.
    private static (int, Regex, string) Rule(int level, string pattern, string replacement) =>
        (level, new Regex(@"(?<![^\s(«“])(?:" + pattern + @")(?=$|[\s,;!?…»”):]|\.(?=\s|$))", IgnoreCase), replacement);

    private static readonly Dictionary<ActionKind, (int, Regex, string)[]> Rules = new()
    {
        [Shorten] = [
            Rule(1, "в настоящее время|на данный момент", "сейчас"),
            Rule(1, "in order to", "to"),
            Rule(2, "в данный момент|на сегодняшний день", "сейчас"),
            Rule(2, "в связи с тем, что|по причине того, что", "потому что"),
            Rule(2, "at this point in time", "now"),
            Rule(2, "скорее всего", "вероятно"),
            Rule(3, @"немного(?= занят[аы]?\b)", "слегка"),
            Rule(3, "cannot", "can't"),
            Rule(3, "will not", "won't"),
            Rule(3, "do not", "don't"),
            Rule(3, "is not", "isn't"),
            (3, new Regex(@", поэтому, вероятно,(?= (?:не )?(?:смогу|могу|буду)\b)", IgnoreCase), " и, вероятно,"),
            Rule(3, "у нас нет возможности|мы не имеем возможности", "мы не можем"),
            Rule(3, "у меня нет возможности|я не имею возможности", "я не могу"),
            Rule(3, "в самое ближайшее время", "скоро"),
            Rule(3, "due to the fact that", "because")
        ],
        [Expand] = [
            Rule(1, "спс|спсб", "спасибо"),
            Rule(1, "пж|плиз|плз", "пожалуйста"),
            Rule(1, "^мб", "может быть"),
            Rule(1, "щас|ща|счас", "сейчас"),
            Rule(1, "thx", "thanks"),
            Rule(1, "pls|plz", "please"),
            Rule(2, "ок", "хорошо"),
            Rule(2, "прив", "привет"),
            Rule(2, "can['’]t", "cannot"),
            Rule(2, "i['’]m", "I am"),
            Rule(2, "won['’]t", "will not"),
            Rule(2, "don['’]t", "do not"),
            Rule(2, "isn['’]t", "is not"),
            Rule(3, "i['’]ll", "I will"),
            Rule(3, "не могу", "не имею возможности"),
            Rule(3, "спасибо", "большое спасибо")
        ],
        [Formal] = [
            Rule(1, "^(?:привет|прив|здарова)", "здравствуйте"),
            Rule(1, "ок|окей", "хорошо"),
            Rule(1, "спс|спсб", "спасибо"),
            Rule(1, "^(?:hey|hi)", "hello"),
            Rule(2, "скинь", "пришлите"),
            Rule(2, "ты можешь", "вы можете"),
            Rule(2, "^(?:можешь)|(?<=, )можешь", "можете"),
            Rule(2, "плиз|пж|плз", "пожалуйста"),
            Rule(2, "thanks", "thank you"),
            Rule(2, "can you", "could you"),
            Rule(3, "could you(?= (?:send|review|check|help|confirm|share|tell|explain|look|reply|call))", "could you please"),
            Rule(3, "напиши", "напишите"),
            Rule(3, "позвони", "позвоните"),
            Rule(3, "извини", "извините")
        ],
        [Casual] = [
            Rule(1, "^(?:здравствуйте|добрый день)", "привет"),
            Rule(1, "^hello", "hey"),
            Rule(2, "пришлите", "скинь"),
            Rule(2, "вы можете", "ты можешь"),
            Rule(2, "^можете|(?<=, )можете", "можешь"),
            Rule(2, "извините", "извини"),
            Rule(2, "thank you", "thanks"),
            Rule(2, "could you please", "could you"),
            Rule(3, "could you", "can you"),
            Rule(3, "^хорошо", "окей"),
            Rule(3, "напишите", "напиши"),
            Rule(3, "позвоните", "позвони")
        ],
        [Soften] = [
            Rule(1, "скинь", "можешь прислать"),
            Rule(1, "пришлите", "пожалуйста, пришлите"),
            Rule(1, "не согласен", "не совсем согласен"),
            Rule(1, "не согласна", "не совсем согласна")
        ],
        [Confident] = [
            Rule(1, "хотелось бы предложить|хочу предложить", "предлагаю"),
            Rule(1, "я полагаю, что|мне кажется, что", "я считаю, что")
        ]
    };

    private static readonly Dictionary<string, string[]> Synonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["крутой"] = ["классный", "отличный", "здоровский"],
        ["крутая"] = ["классная", "отличная", "здоровская"],
        ["крутые"] = ["классные", "отличные", "здоровские"],
        ["крутое"] = ["классное", "отличное", "здоровское"],
        ["круто"] = ["классно", "отлично", "здорово"],
        ["хороший"] = ["неплохой", "достойный", "отличный"],
        ["хорошо"] = ["ладно", "отлично", "прекрасно"],
        ["плохо"] = ["неважно", "скверно", "ужасно"],
        ["интересный"] = ["любопытный", "увлекательный", "захватывающий"],
        ["красивый"] = ["симпатичный", "привлекательный", "прекрасный"],
        ["очень"] = ["весьма", "крайне", "невероятно"],
        ["быстро"] = ["оперативно", "стремительно", "мгновенно"],
        ["важно"] = ["существенно", "принципиально", "критично"],
        ["важный"] = ["значимый", "существенный", "ключевой"],
        ["сложно"] = ["трудно", "непросто", "тяжело"],
        ["проблема"] = ["сложность", "затруднение", "препятствие"],
        ["идея"] = ["мысль", "замысел", "концепция"],
        ["сделать"] = ["выполнить", "подготовить", "реализовать"],
        ["сказать"] = ["сообщить", "объяснить", "заявить"],
        ["спасибо"] = ["благодарю", "большое спасибо", "огромное спасибо"],
        ["привет"] = ["здравствуй", "добрый день", "здравствуйте"],
        ["good"] = ["nice", "great", "excellent"],
        ["great"] = ["excellent", "wonderful", "fantastic"],
        ["beautiful"] = ["lovely", "gorgeous", "stunning"],
        ["fast"] = ["quick", "rapid", "swift"],
        ["interesting"] = ["curious", "engaging", "fascinating"],
        ["happy"] = ["pleased", "glad", "delighted"],
        ["difficult"] = ["hard", "challenging", "demanding"],
        ["help"] = ["assist", "support", "aid"],
        ["quick"] = ["fast", "rapid", "swift"],
        ["important"] = ["significant", "essential", "critical"]
    };
}
