using System.Text;
using System.Text.RegularExpressions;

namespace Untypo.Rules;

public sealed partial class CorrectionEngine
{
    // Explicit draft preview only. Never run transliteration during live correction.
    private static readonly (string Roman,string Cyrillic)[] Digraphs =
    [
        ("shch","щ"),("sch","щ"),("yo","ё"),("jo","ё"),("zh","ж"),("kh","х"),
        ("ts","ц"),("ch","ч"),("sh","ш"),("yu","ю"),("ju","ю"),("ya","я"),
        ("ja","я"),("iy","ий"),("yy","ый"),("ye","е")
    ];
    private static readonly Dictionary<string,string> CommonTranslit = new()
    {
        ["ya"]="я",["ty"]="ты",["vy"]="вы",["kak"]="как",["dela"]="дела",["gde"]="где",
        ["tebya"]="тебя",["menya"]="меня",["lyublyu"]="люблю",["lublu"]="люблю",
        ["shchas"]="сейчас",["chto"]="что",["kto"]="кто",["netu"]="нету",["tebe"]="тебе",
        ["budu"]="буду",["doma"]="дома",["esche"]="ещё",["eshche"]="ещё",["skolko"]="сколько",
        ["vse"]="всё",["kogda"]="когда",["zdes"]="здесь",["ochen"]="очень",["tozhe"]="тоже"
    };

    private static string? RomanWord(string word)
    {
        if(Words.Translit.TryGetValue(word,out var explicitWord)) return explicitWord;
        if(CommonTranslit.TryGetValue(word,out var frequent)) return frequent;
        if(word.Length<4 || Generic==null || Generic.EnglishWord(word)) return null;
        const string latin="abcdefghijklmnopqrstuvwxyz";
        const string cyrillic="абцдефгхийклмнопкрстуввхыз";
        var result=new StringBuilder();
        for(int i=0;i<word.Length;)
        {
            var match=Digraphs.FirstOrDefault(x=>word.AsSpan(i).StartsWith(x.Roman,StringComparison.Ordinal));
            if(match.Roman!=null)
            {
                result.Append(match.Cyrillic);i+=match.Roman.Length;
            }
            else result.Append(cyrillic[latin.IndexOf(word[i++])]);
        }
        string value=result.ToString();
        return Generic.RussianWord(value)?value:null;
    }

    public string Transliterate(string text)
    {
        string masked=ReviewText(text);
        var result=new StringBuilder(text.Length);
        int copied=0;
        foreach(Match m in Prose.Matches(masked))
        {
            if(!m.Groups["word"].Success || m.Length>32 || !m.Value.All(char.IsAsciiLetter) ||
                m.Value.All(char.IsUpper) || ProtectedContext(text,m.Index))continue;
            string? value=RomanWord(m.Value.ToLowerInvariant());
            if(value==null || Ignored.Contains(value) || WithCase(m.Index,m.Value,value) is not {} edit)continue;
            result.Append(text,copied,m.Index-copied).Append(edit.After);
            copied=m.Index+m.Length;
        }
        return result.Append(text,copied,text.Length-copied).ToString();
    }
}
