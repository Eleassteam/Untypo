using Untypo.Rules;

internal static class TopicTests
{
    public static int Run()
    {
        int passed = 0;
        void Check(bool result, string scenario)
        {
            if (!result) throw new Exception("Topic pack: " + scenario);
            passed++;
        }
        void Rejected(Action attempt)
        {
            try { attempt(); }
            catch (FormatException) { passed++; return; }
            throw new Exception("Invalid topic pack accepted");
        }

        Check(TopicPacks.Words("").Length == 0, "disabled");
        Check(TopicPacks.Words("constructor *").Length == 0, "unknown keys");
        var words = TopicPacks.Words("gaming,development ai internet");
        Check(words.Length == words.Distinct(StringComparer.OrdinalIgnoreCase).Count(), "deduplication");
        foreach (var word in new[] { "катку", "нерфа", "апнуть", "loot", "мержа", "коммитом", "commits",
            "промптами", "embeddings", "редита", "редиты", "кринжа", "reddit" })
            Check(words.Contains(word), word);
        Check(!TopicPacks.Words("gaming").Contains("мержа"), "independent selection");

        var editor = new CorrectionEngine();
        editor.ProtectedTerms.UnionWith(words);
        foreach (string word in new[] { "квестами", "пайплайнах", "инференсом", "реакциями" })
            Check(words.Contains(word), word);
        foreach (string word in words)
        {
            string input = $"про {word} ";
            Check(editor.AtCaret(input,input.Length) == null && editor.HintAt(input,input.Length) == null &&
                editor.CorrectMessage("севодня "+input) == "сегодня "+input, input);
        }
        foreach (string text in new[] { "откат до мержа ", "статус РОУТА ", "с редита ", "пару промптов " })
            Check(editor.AtCaret(text, text.Length) == null && editor.HintAt(text, text.Length) == null, text);
        Check(editor.CorrectMessage("после мержа севодня") == "после мержа сегодня", "nearby typo");
        Check(editor.CorrectMessage("открой репо ghbdtn") == "открой репо привет", "nearby layout");
        Check(editor.Correct("trasnformers") == "transformers", "topic words remain valid targets");
        Check(editor.Correct("кодеска") == "кодекса", "inflected target");
        editor.ProtectedTerms.UnionWith(["врят","privet"]);
        Check(editor.Correct("врят ли") == "врят ли", "protected first word of a phrase");
        Check(editor.HintAt("privet ",7) == null, "protected transliteration");
        Check(editor.ReviewText("мержа сегодня").EndsWith(" сегодня") &&
              !editor.ReviewText("мержа сегодня").Contains("мержа"), "masked in grammar review");
        editor.Personal["мержа"]="слияния";
        Check(editor.Correct("после мержа")=="после слияния", "user override");

        var pack = TopicPacks.Create("Моя игра", "Лютик,лютик \nЛютика\tPvP-2,1С");
        Check(pack.Words.SequenceEqual(["Лютик","Лютика","PvP-2","1С"]), "normalization");
        string json = TopicPacks.Export(pack);
        var read = TopicPacks.Parse("\ufeff" + json);
        Check(read.Name == "Моя игра" && read.Words.SequenceEqual(pack.Words), "round trip");
        Check(TopicPacks.Words("custom",json).SequenceEqual(pack.Words), "custom");
        Check(TopicPacks.Words("custom","").Length == 0, "custom not created");
        Check(TopicPacks.Words("gaming","{").SequenceEqual(TopicPacks.Words("gaming")), "inactive custom");
        Rejected(() => TopicPacks.Words("custom","{"));
        editor.ProtectedTerms.UnionWith(TopicPacks.Words("custom",TopicPacks.Export(TopicPacks.Create("Ник","превет"))));
        Check(editor.Correct("Превет севодня") == "Превет сегодня", "custom protection");

        foreach (string bad in new[] { "null", "[]", "{}", """{"version":2,"name":"A","words":["yes"]}""",
            """{"version":1,"name":"A","words":["yes"],"run":"echo"}""",
            """{"version":1,"name":"A","words":["yes"],"name":"B"}""",
            """{"version":1,"name":"A","words":[null]}""", """{"version":1,"name":"A","words":"test"}""",
            """{"version":1,"name":"A","words":["\ud800"]}""", new string(' ',131072)+json })
            Rejected(() => TopicPacks.Parse(bad));
        foreach (var invalid in new[] { "", "слово /run", "123", "сло\u202eво", "ab-", "_ab", new string('a',41),
            string.Join(" ",Enumerable.Repeat("да",1025)), new string('я',40).PadRight(131072) })
            Rejected(() => TopicPacks.Create("Клуб",invalid));
        Rejected(() => TopicPacks.Create("  ","да"));
        Rejected(() => TopicPacks.Create(new string('x',49),"да"));
        Rejected(() => TopicPacks.Export(new TopicPack("Клуб",["!"])));
        var limit = TopicPacks.Create(new string('A',48),string.Join(" ",
            Enumerable.Range(0,1024).Select(n => new string('я',36)+n)));
        Check(TopicPacks.Parse(TopicPacks.Export(limit)).Words.Length==1024,"capacity");
        return passed;
    }
}
