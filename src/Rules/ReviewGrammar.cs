using System.Text.RegularExpressions;

namespace Untypo.Rules;

public static class PhraseReview
{
    // These constructions need context and are never applied while typing.
    private const RegexOptions LocalRules = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex Intro = new(
        @"(?:^|[.!?]\s+)(?<word>возможно|наверное|кстати|во-первых|во-вторых|к сожалению|по-моему|по-видимому|кажется)(?<gap> +)(?:я|мы|ты|он|она|они|вы|мне|нам|вам|этот|завтра|сегодня|это)\b",
        LocalRules|RegexOptions.Multiline);
    private static readonly Regex Request = new(
        @"\b(?:сообщи|сообщите|скажи|скажите|отправь|отправьте|пришли|пришлите|проверь|проверьте|напиши|напишите|помоги|помогите|подскажи|подскажите|объясни|объясните|посмотри|посмотрите|дай|дайте) +пожалуйста +\p{L}",LocalRules);
    private static readonly Regex Infinitive = new(
        @"\b(?:нужно|надо|пора|можно|нельзя|должен|должна|должны|можешь|можете|можем|хочу|хочет|хотим|хотят|буду|будем|будешь|стоит|решил|решила|хотел|хотела) +(?<verb>встретится|научится|вернутся|договорится|связатся|готовится|торопится|поторопится|постаратся|заниматся|остановится|повторится|проверится|определится|разобратся|добратся|собратся|подключится|присоединится|извинится|обратится|познакомится|поделится|защитится|зарегистрироватся|отправится|увидится|воспользоватся|изменится|появится|получится|включится|проснутся|решится|помирится|остатся|согласится|настроится|отключится)\b",LocalRules);
    private static readonly Regex PastModal = new(
        @"\b(?:could|should|would|might|must)(?<wrong> +of) +(?:been|had|done|gone|seen|sent|taken|left|read|said|made|known|written|bought|met|[a-z]{3,}ed)\b",LocalRules);
    private static readonly Regex BareVerb = new(
        @"\b(?:didn['’]t|don['’]t|doesn['’]t|couldn['’]t|can['’]t|won['’]t|wouldn['’]t|shouldn['’]t|did not|does not|do not|(?:did|does|can|could|will|would|should|must) +(?:he|she|they|you|it|we|i)) +(?<verb>[a-z]+)\b",LocalRules);
    private static readonly Dictionary<string,string> BareForms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["went"]="go",["goes"]="go",["saw"]="see",["sees"]="see",["gave"]="give",["gives"]="give",
        ["came"]="come",["comes"]="come",["makes"]="make",["made"]="make",["wrote"]="write",["writes"]="write",
        ["sends"]="send",["sent"]="send",["wants"]="want",["wanted"]="want",["knows"]="know",["knew"]="know",
        ["bought"]="buy",["buys"]="buy",["took"]="take",["takes"]="take",["says"]="say",["said"]="say",
        ["has"]="have",["had"]="have",["works"]="work",["worked"]="work",["plays"]="play",["played"]="play"
    };

    public static IEnumerable<TextEdit> ReviewGrammar(string masked)
    {
        foreach(Match m in Intro.Matches(masked))
        {
            var gap=m.Groups["gap"];
            yield return new(gap.Index,gap.Value,", ");
        }
        foreach(Match m in Request.Matches(masked))
        {
            string phrase=m.Value[..^1].TrimEnd();
            yield return new(m.Index,phrase,phrase[..phrase.IndexOf(' ')]+", пожалуйста,");
        }
        foreach(Match m in Infinitive.Matches(masked))
        {
            var v=m.Groups["verb"];
            if(v.Value.All(char.IsLower) && v.Value.EndsWith("тся",StringComparison.Ordinal))
                yield return new(v.Index,v.Value,v.Value[..^2]+"ься");
        }
        foreach(Match m in PastModal.Matches(masked))
        {
            var wrong=m.Groups["wrong"];
            yield return new(wrong.Index,wrong.Value," have");
        }
        foreach(Match m in BareVerb.Matches(masked))
        {
            var v=m.Groups["verb"];
            if(v.Value.All(char.IsLower) && BareForms.TryGetValue(v.Value,out var value))
                yield return new(v.Index,v.Value,value);
        }
    }
}
