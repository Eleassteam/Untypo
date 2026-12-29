namespace Untypo.Rules;

public sealed partial class CorrectionEngine
{
    private sealed record Cue(string Left, string Right);
    private static readonly string[] Compounds =
        ["по-моему","по-твоему","по-нашему","по-вашему","по-русски","по-английски","по-другому","по-прежнему"];

    private sealed partial class GenericEngine
    {
        // The previous word restricts the possible targets of a single edit.
        // Known words and protected terminology take precedence over the cue.
        internal string? ByContext(CorrectionEngine owner,string text,int start,string word,string? previous)
        {
            if (word.Length is <3 or >16) return null;
            bool compound=word.StartsWith("по-",StringComparison.Ordinal);
            string canon=word.Replace('ё','е');
            bool ru=IsAllRuCanon(compound ? canon[3..] : canon);
            if (!ru && !IsAllLatin(word)) return null;
            var side=ru ? _ru : _en;
            if (Known.Contains(word) || Words.ShortWords.Contains(word) || Words.Vocabulary.Contains(word) ||
                side.Never.Contains(canon) || side.IsKnown(canon,_bloomK) || word.Length==3 && side.Rare(canon,true)!=null) return null;
            string left=previous ?? PrecedingWord(text,start);
            if (left.Length==0 && start>=4 && text[start-1]==' ' && text[start-2] is 't' or 'T' &&
                text[start-3] is '\'' or '’')
            {
                int pos=start-3;
                while (pos>0 && start-pos<14 && char.IsAsciiLetter(text[pos-1])) pos--;
                if (pos==0 || char.IsWhiteSpace(text[pos-1]))
                    left=text[pos..(start-1)].Replace('’','\'').ToLowerInvariant();
            }
            if (left.Length>0 && (owner.ignored.Contains(left) || owner.ignored.Contains(left+" "+word) ||
                owner.ProtectedTerms.Contains(left))) return null;
            bool Allowed(string value)=>!owner.ignored.Contains(value) && !owner.ProtectedTerms.Contains(value);
            if (ru && word.Length>5 && word.EndsWith("тся",StringComparison.Ordinal) &&
                "длнрс".Contains(word[^4]) && !Words.InfinitiveAfter.Contains(left) &&
                side.Rare(canon[..^3]+"ется") is { } accented && Allowed(accented)) return accented;
            if (ru && word.EndsWith("ься",StringComparison.Ordinal))
            {
                string? verb=Words.InfinitiveAfter.Contains(left) ? word[..^3]+"ться" :
                    word.Length>=7 && word[^4] is 'е' or 'ё' && left.Length>0 ? word[..^3]+"тся" : null;
                if (verb!=null && side.Rare(verb.Replace('ё','е'))!=null && Allowed(verb)) return verb;
            }
            if (ru && word.Length>=7 && word.EndsWith("сь",StringComparison.Ordinal) && word[^4]=='л' &&
                "аеёиоуыэюя".Contains(word[^5]) && (left.EndsWith('а') || left.EndsWith('я') ||
                left.EndsWith("ость",StringComparison.Ordinal) || left.EndsWith("ись",StringComparison.Ordinal) ||
                left.EndsWith("знь",StringComparison.Ordinal) || left.EndsWith("дь",StringComparison.Ordinal) ||
                left.EndsWith("чь",StringComparison.Ordinal)) && side.Adj.TryGetValue(word[^3],out var adj) && adj.Contains('а'))
            {
                var verb=word[..^3]+"ась";
                if (side.Rare(verb.Replace('ё','е'))!=null && Allowed(verb)) return verb;
            }
            bool initial=AtSentenceStart(text,start);
            if (initial && !compound && (word.Length<4 || word.Length>7)) return null;
            var pool=compound ? Compounds : ContextWords[initial ? "^" : left];
            string? result=null;
            foreach (var target in pool)
            {
                if (Math.Abs(word.Length-target.Length)>1 ||
                    word.Length==3 && target.Length>3 && word[^1]!=target[^1]) continue;
                bool canSwapFirst=!initial && target.Length==word.Length && word.AsSpan(2).SequenceEqual(target.AsSpan(2)) &&
                    word[1]==target[0] && word[0]==target[1];
                if (word[0]!=target[0] && !canSwapFirst) continue;
                int i=0;
                while (i<word.Length && i<target.Length && word[i]==target[i]) i++;
                if (i>=Math.Min(word.Length,target.Length)) continue;
                bool fits;
                if (target.Length>word.Length)
                    fits=(word.Length>3 || !ru || "аеёиоуыэюя".Contains(target[i])) &&
                        word.AsSpan(i).SequenceEqual(target.AsSpan(i+1));
                else if (target.Length<word.Length)
                    fits=word[i]==word[i-1] && word.AsSpan(i+1).SequenceEqual(target.AsSpan(i));
                else
                    fits=(word.Length>=4 || !initial) && (i+1<word.Length && word[i+1]==target[i] && word[i]==target[i+1] &&
                        word.AsSpan(i+2).SequenceEqual(target.AsSpan(i+2)) || (compound || word.Length>=5 || !initial && i>0) &&
                        side.Adj.TryGetValue(word[i],out var keys) && keys.Contains(target[i]) &&
                        word.AsSpan(i+1).SequenceEqual(target.AsSpan(i+1)));
                if (!fits) continue;
                if (result!=null && result!=target) return null;
                result=target;
            }
            return result!=null && Allowed(result) ? result : null;
        }
    }

    private TextEdit? Contraction(string text,int start,int end,int copied)
    {
        if (DictionaryOnly || Mode==CorrectionMode.Cautious || start<=copied || text[start-1] is not ('\'' or '’'))
            return null;
        string suffix=text[start..end];
        if (suffix is not ("s" or "re" or "ve" or "ll" or "d")) return null;
        int pos=start-1;
        while (pos>copied && start-pos<10 && text[pos-1] is >= 'a' and <= 'z') pos--;
        if (!CanStart(text,pos)) return null;
        string stem=text[pos..(start-1)], before=text[pos..end];
        if (ignored.Contains(stem) || ignored.Contains(before) || ProtectedTerms.Contains(stem) ||
            ProtectedTerms.Contains(before) || Personal.ContainsKey(before) || Emphasis(stem)) return null;
        for (int i=1;i<stem.Length;i++)
        {
            if (stem[i]!=stem[i-1]) continue;
            string clean=stem.Remove(i,1);
            bool valid=suffix switch
            {
                "s" => clean is "he" or "she" or "it" or "that" or "what" or "who" or "there" or "here" or "where" or "how" or "when" or "why" or "let",
                "re" or "ve" => clean is "you" or "they" or "we",
                _ => clean is "you" or "they" or "we" or "she" or "he" or "it" || suffix=="ll" && clean=="that"
            };
            string after=clean+text[(start-1)..end];
            return valid && !ignored.Contains(after) ? new(pos,before,after) : null;
        }
        return null;
    }
}
