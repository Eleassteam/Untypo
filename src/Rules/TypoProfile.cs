using System.Text.RegularExpressions;

namespace Untypo.Rules;

// Learn one edit at a time. Only a language, an edit class and one or two letters
// are retained. Automatic transpositions require a separate opt-in.
public sealed class TypoProfile
{
    private readonly Dictionary<string,int> counts = new(StringComparer.Ordinal);
    private const int Limit = 384;
    private static readonly Regex Valid = new(@"^(?:r(?:[ts][а-яё]{2}|[di][а-яё])|e(?:[ts][a-z]{2}|[di][a-z]))\z",RegexOptions.CultureInvariant);
    public TypoProfile(IReadOnlyDictionary<string,int>? data=null)
    {
        if(data==null) return;
        foreach(var (key,value) in data)
        {
            if(counts.Count>=Limit) break;
            if(key.Length<=4 && value is >0 and <=255 && Valid.IsMatch(key)) counts[key]=value;
        }
    }
    public Dictionary<string,int> Snapshot()=>new(counts);
    public int Count=>counts.Values.Sum();

    private static string? Classify(string before,string after)
    {
        if(before.Length is <4 or >24 || after.Length is <4 or >24 ||
            Math.Abs(before.Length-after.Length)>1) return null;
        string a=before.ToLowerInvariant(), b=after.ToLowerInvariant();
        bool latin=a[0] is >= 'a' and <= 'z';
        bool Allowed(char c)=>latin ? c is >= 'a' and <= 'z' : c is >= 'а' and <= 'я' or 'ё';
        if(!a.All(Allowed)||!b.All(Allowed)) return null;
        string lang=latin?"e":"r";
        int i=0;
        while(i<Math.Min(a.Length,b.Length) && a[i]==b[i]) i++;
        if(a.Length>b.Length) return a.Remove(i,1)==b ? lang+"d"+a[i] : null;
        if(b.Length>a.Length) return b.Remove(i,1)==a ? lang+"i"+b[i] : null;
        if(i==a.Length) return null;
        if(a[(i+1)..]==b[(i+1)..]) return lang+"s"+a[i]+b[i];
        return i+1<a.Length && a[i]==b[i+1] && a[i+1]==b[i] && a[(i+2)..]==b[(i+2)..]
            ? lang+"t"+a[i]+a[i+1] : null;
    }

    public bool Learn(string before,string after)
    {
        string? key=Classify(before,after);
        if(key==null || counts.Count>=Limit && !counts.ContainsKey(key)) return false;
        int prior=counts.GetValueOrDefault(key);
        if(prior==255) return false;
        counts[key]=prior+1;
        return true;
    }

    // No stored words. Restrict automatic transfers to the exact transposition,
    // never to a related letter, insertion, deletion or a weaker category match.
    internal bool FrequentSwap(string typed,string suggested) =>
        Classify(typed,suggested) is { Length: 4 } key && key[1]=='t' && counts.GetValueOrDefault(key)>=6;

    public string? Choose(string typed,IReadOnlyList<(int Score,int Rank,string Word)> sorted)
    {
        if(counts.Count==0 || sorted.Count==0) return null;
        string? winner=null;
        int highest=0;
        foreach(var (cost,rank,word) in sorted.Take(8))
        {
            if(rank>=12000 || cost>sorted[0].Score+2) continue;
            string? key=Classify(typed,word);
            if(key==null) continue;
            int exact=counts.GetValueOrDefault(key);
            int kind=counts.Where(p=>p.Key[0]==key[0] && p.Key[1]==key[1]).Sum(p=>p.Value);
            if(exact<3 && kind<6) continue;
            int score=4*Math.Min(exact,12)+Math.Min(kind,12);
            if(score==highest) winner=null;
            if(score>highest){ highest=score; winner=word; }
        }
        return winner;
    }
}

public sealed partial class CorrectionEngine
{
    public bool PersonalAuto { get; set; }
    public TypoProfile? Profile { get; set; }
}
