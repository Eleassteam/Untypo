using System.Text;
using Untypo.Rules;

namespace Untypo.Desktop;

internal static class SmartReview
{
    internal static List<ReviewItem> Collect(CorrectionEngine engine,string text)
    {
        var masked=engine.ReviewText(text);
        var items=engine.MessageEdits(text)
            .Select(edit=>new ReviewItem(edit,Loc.T("SmartSpelling")))
            .Concat(PhraseReview.ReviewGrammar(masked).Select(edit=>new ReviewItem(edit,Loc.T("CheckGrammar"))))
            .Concat(engine.Hints(masked).Select(edit=>new ReviewItem(edit,Loc.T("HintType"))))
            .Concat(engine.Punctuation(masked).Select(edit=>new ReviewItem(edit,Loc.T("SmartPunctuation"))));
        return Order(text,items.Where(item=>CorrectionEngine.ReviewAllowed(text,item.Edit.Start)));
    }

    internal static bool Teach(TypoProfile profile,IEnumerable<ReviewItem> approved)
    {
        bool changed=false;
        foreach(var pair in approved.Select(item=>(item.Edit.Before,item.Edit.After)).Distinct())
            changed |= profile.Learn(pair.Before,pair.After);
        return changed;
    }

    // The same immutable source backs each checkbox and the final write.
    internal static List<ReviewItem> Order(string text,IEnumerable<ReviewItem> proposals)
    {
        List<ReviewItem> edits=[];
        int end=0;
        foreach (var item in proposals.OrderBy(x=>x.Edit.Start).ThenByDescending(x=>x.Edit.Before.Length))
        {
            var e=item.Edit;
            if(e.Start<end || e.Before.Length==0 || e.Before==e.After || e.Start>text.Length-e.Before.Length ||
                !text.AsSpan(e.Start,e.Before.Length).SequenceEqual(e.Before)) continue;
            end=e.Start+e.Before.Length;
            edits.Add(item);
        }
        return edits;
    }

    internal static string Render(string text,IEnumerable<ReviewItem> selected)
    {
        var preview=new StringBuilder(text.Length);
        int offset=0;
        foreach(var item in selected)
        {
            var e=item.Edit;
            preview.Append(text,offset,e.Start-offset).Append(e.After);
            offset=e.Start+e.Before.Length;
        }
        return preview.Append(text,offset,text.Length-offset).ToString();
    }
}
