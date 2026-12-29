namespace Untypo.Rules;

public sealed partial class CorrectionEngine
{
    private static class CalendarData
    {
        internal static readonly ILookup<string,string[]> Cues =
            (from rule in Words.Calendar
             let forms = rule.Right.Split(' ')
             from cue in rule.Left.Split(' ')
             select (cue,forms)).ToLookup(x=>x.cue,x=>x.forms);
    }

    private sealed partial class GenericEngine
    {
        // A title-cased English weekday can be repaired away from sentence start,
        // but only after a calendar cue and only with a single unambiguous edit.
        internal string? CalendarWord(CorrectionEngine owner,string text,int start,string before,string word)
        {
            if (start<2 || word.Length is <4 or >16 || text[start-1] is not (' ' or '\u00a0')) return null;
            string left=PrecedingWord(text,start);
            if (left.Length==0)
            {
                int pos=start-1;
                while (pos>0 && start-pos<=2 && char.IsAsciiDigit(text[pos-1])) pos--;
                if (!CanStart(text,pos) || !int.TryParse(text.AsSpan(pos,start-1-pos),out int day) ||
                    day is <1 or >31) return null;
                left="#";
            }
            if (!CalendarData.Cues.Contains(left) || !before.AsSpan(1).SequenceEqual(word.AsSpan(1))) return null;
            string canonical=word.Replace('ё','е');
            bool ru=IsAllRuCanon(canonical);
            if (ru ? before!=word : !IsAllLatin(word)) return null;
            var side=ru ? _ru : _en;
            if (Known.Contains(word) || Words.ShortWords.Contains(word) || Words.Vocabulary.Contains(word) ||
                side.Never.Contains(canonical) || side.IsKnown(canonical,_bloomK)) return null;
            string? prior=left is "or" or "and" or "или" or "и" ? PrecedingWord(text,start-1-left.Length) : null;
            string? result=null;
            foreach (var forms in CalendarData.Cues[left])
            {
                if (forms.Contains(word)) return null;
                if (prior!=null && !forms.Contains(prior)) continue;
                foreach (string target in forms)
                {
                    if (target.Length<5 || target[0]!=word[0] || Math.Abs(target.Length-word.Length)>1) continue;
                    int i=1;
                    while (i<word.Length && i<target.Length && word[i]==target[i]) i++;
                    if (i==Math.Min(word.Length,target.Length)) continue;
                    bool fits=target.Length>word.Length ? word.AsSpan(i).SequenceEqual(target.AsSpan(i+1)) :
                        target.Length<word.Length ? word[i]==word[i-1] && word.AsSpan(i+1).SequenceEqual(target.AsSpan(i)) :
                        i+1<word.Length && word[i]==target[i+1] && word[i+1]==target[i] &&
                        word.AsSpan(i+2).SequenceEqual(target.AsSpan(i+2)) ||
                        word.Length>=6 && side.Adj.TryGetValue(word[i],out var keys) && keys.Contains(target[i]) &&
                        word.AsSpan(i+1).SequenceEqual(target.AsSpan(i+1));
                    if (!fits) continue;
                    if (result!=null && result!=target) return null;
                    result=target;
                }
            }
            if (result==null) return null;
            // A blocked calendar match must not fall through to a generic replacement.
            bool blocked=owner.ignored.Contains(left) || owner.ProtectedTerms.Contains(left) ||
                owner.ignored.Contains(left+" "+word) || owner.ignored.Contains(result) ||
                owner.ProtectedTerms.Contains(result);
            return blocked ? "" : result;
        }
    }
}
