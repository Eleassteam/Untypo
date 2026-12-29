namespace Untypo.Rules;

public sealed partial class CorrectionEngine
{
    // A one-key preposition is ambiguous on its own. Revisit only the adjacent
    // short fragments once a longer token confirms the same layout.
    private TextEdit ExtendLayout(string text, TextEdit anchor, int copied, TextEdit? last)
    {
        if (!AutoLayout || DictionaryOnly || Mode == CorrectionMode.Cautious ||
            anchor.Start < 2 || anchor.Before.Length is < 3 or > 24 ||
            Personal.ContainsKey(anchor.Before) || Ignored.Contains(anchor.After) ||
            anchor.Before != anchor.Before.ToLowerInvariant() ||
            SwitchLayout(anchor.Before) != anchor.After.Replace('ё','е')) return anchor;

        bool toRussian = !char.IsAsciiLetterLower(anchor.After[0]);
        int start = anchor.Start;
        string after = anchor.After;
        for (int count = 0; count < 3 && start >= copied + 2 && text[start-1] == ' '; count++)
        {
            string word = PrecedingWord(text,start);
            int prev = start-word.Length-1;
            if (word.Length is < 1 or > 3 || prev < copied ||
                !text.AsSpan(prev,word.Length).SequenceEqual(word) ||
                char.IsAsciiLetterLower(word[0]) != toRussian ||
                Words.ShortWords.Contains(word) || Known.Contains(word) || Words.Preserve.Contains(word) ||
                Words.Context.ContainsKey(word) || Words.Typos.ContainsKey(word) ||
                Ignored.Contains(word) || Personal.ContainsKey(word) || ProtectedTerms.Contains(word)) break;
            string switched = SwitchLayout(word);
            if (!Words.ShortWords.Contains(switched) || Ignored.Contains(switched) ||
                word.Length == 3 && Generic?.LayoutStem(word,toRussian) == true) break;
            after = switched + " " + after;
            start = prev;
        }
        if (start == anchor.Start) return anchor;
        // Isolated Latin initials and single keys need a word on the left too.
        int firstLength = after.IndexOf(' ');
        if (!AtSentenceStart(text,start) || (firstLength == 1 || toRussian && firstLength == 2) &&
            !(toRussian && SupportedOnset(after[..^(anchor.After.Length+1)],anchor.After)))
        {
            string left = last != null && start == copied+1 ? last.After.Split(' ')[^1].ToLowerInvariant()
                : PrecedingWord(text,start);
            if (left.Length == 0 || char.IsAsciiLetterLower(left[0]) == toRussian ||
                !(Words.ShortWords.Contains(left) || Known.Contains(left) ||
                  (toRussian ? Generic?.RussianWord(left) : Generic?.EnglishWord(left)) == true)) return anchor;
        }
        string before = text[start..(anchor.Start+anchor.Before.Length)];
        return Ignored.Contains(before) || Ignored.Contains(after) ? anchor : new(start,before,after);
    }

    // Never infer a layout from one isolated Latin key. A second fragment
    // or the grammatical form of the next word must corroborate a short onset.
    private static bool SupportedOnset(string prefix,string word)
    {
        if (word.Length < 4) return false;
        int split = prefix.IndexOf(' ');
        if (split > 0) return prefix[..split] is "я" or "ты" or "мы" or "он" or "вы" &&
            prefix[(split+1)..] is "не" or "про" or "за" or "на" or "из" or "по";
        return prefix switch
        {
            "не" => word.EndsWith("ться",StringComparison.Ordinal) || word.EndsWith("ется",StringComparison.Ordinal) ||
                word.EndsWith("ится",StringComparison.Ordinal) || word.EndsWith("ешь",StringComparison.Ordinal) ||
                word.EndsWith("ишь",StringComparison.Ordinal) || word.EndsWith("ать",StringComparison.Ordinal),
            "на" or "по" => word[^1] is 'е' or 'у' or 'и' or 'ю',
            "из" or "до" or "от" => word[^1] is 'а' or 'я' or 'ы' or 'и',
            _ => false
        };
    }

    private sealed partial class GenericEngine
    {
        // The main dictionaries begin at four letters. Preserve possible
        // shorter noun stems such as рук (рука) rather than guessing “her”.
        public bool LayoutStem(string word,bool latin) => latin
            ? _en.Rare(word+"s") != null || _en.Rare(word+"ed") != null
            : _ru.Rare(word+"а") != null || _ru.Rare(word+"и") != null || _ru.Rare(word+"ы") != null;

        // Rare forms require an exact lexicon hit and a source consonant cluster.
        // The probabilistic filter is only suitable for protecting input.
        private static string? RareLayout(GenericSide target,string source,string switched)
        {
            if (source.Length is < 6 or > 24 || target.Never.Contains(switched)) return null;
            string vowels = target.IsRu ? "aeiou" : "аеёиоуыэюя";
            int run = 0;
            foreach (char c in source)
            {
                run = vowels.Contains(c) ? 0 : run+1;
                if (run < 4) continue;
                if (target.Rare(switched) is { } exact) return exact;
                // Some imperative forms have only a plural or reflexive entry.
                if (target.IsRu && switched[^1] is 'ь' or 'й' or 'и' &&
                    (target.Rare(switched+"те") != null ||
                     target.Rare(switched+"ся") != null && target.Rare(switched+"тесь") != null))
                    return switched;
                break;
            }
            return null;
        }
    }
}
