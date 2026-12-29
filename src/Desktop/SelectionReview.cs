using Untypo.Rules;

namespace Untypo.Desktop;

// Review works on a private copy. One explicit action applies the accepted
// changes only if the originating native field is still exactly the same.
internal static class SelectionReview
{
    internal static (int Start,int Length) Scope(Field field) =>
        field.Start==field.End ? (0,field.Text.Length) : (field.Start,field.End-field.Start);

    internal static List<(int Start,int Length,string Value)> RichPieces(Field field,IEnumerable<ReviewItem> items)
    {
        var (start,length)=Scope(field);
        return SmartReview.Order(field.Text.Substring(start,length),items).AsEnumerable().Reverse()
            .Select(item=>(start+item.Edit.Start,item.Edit.Before.Length,field.Normalize(item.Edit.After))).ToList();
    }

    internal static bool Apply(Field field,string value,IEnumerable<ReviewItem>? selected=null)
    {
        string replacement=field.Normalize(value);
        var (start,length)=Scope(field);
        if(length==0 || string.IsNullOrWhiteSpace(value) || replacement==field.Text.Substring(start,length) ||
            NativeField.Focus().Control!=field.Handle) return false;
        if(!field.Rich) return NativeField.Replace(field,start,length,replacement,start+replacement.Length,true);
        if(selected==null) return false;
        // RichEdit would apply one style to the whole paragraph. Only touch checked spans.
        var pieces=RichPieces(field,selected);
        return NativeField.ReplaceEdits(field,pieces,start+replacement.Length,true,out _);
    }

}

internal sealed partial class Workbench
{
    private async Task CheckSelection()
    {
        if (bridge==null || paused || busy) return;
        bool local=draft.Focused;
        var origin=local ? default : NativeField.Focus();
        var field=local ? NativeField.Read(draft.Handle) : bridge.Current(options,origin);
        if(local && field==null) return;
        bool Current() => local ? draft.Focused && NativeField.Read(draft.Handle)==field :
            NativeField.Focus()==origin && (field==null || bridge.Current(options,origin)==field);
        var editor=field==null ? DesktopInput.ChatTargetFor(options,origin,manual:true) : null;
        if (field==null && (NativeField.Standard(origin.Control,out _) ||
            bridge.AllowedApp(options,origin.Pid)==null && editor==null)) return;
        var anchor=local ? new Rectangle(draft.PointToScreen(draft.GetPositionFromCharIndex(draft.SelectionStart)),
            new Size(1,draft.Font.Height)) : NativeField.Caret(origin.Control);
        if(!local && anchor.IsEmpty && editor!=null && origin==lastFocus) anchor=chat.Anchor;
        BeginBusy();
        RefreshTimer();
        try
        {
            var (start,length)=field==null ? (0,0) : SelectionReview.Scope(field);
            var text = field==null ? await SelectionReader.FromFocus(origin,editor?.App,true) :
                field.Text.Substring(start,length);
            if(string.IsNullOrWhiteSpace(text) || text.Length>LanguageReview.Limit || IsDisposed || !Current())
            {
                if(!IsDisposed && Current()) status.Text=Loc.T("SmartUnavailable");
                return;
            }
            var checker=new CorrectionEngine();
            options.Apply(checker);
            checker.Ignored.UnionWith(engine.Ignored);
            if(editor is {} target) checker.Mode=options.For(target);
            else if(field!=null && field.Handle!=draft.Handle)
                checker.Mode=(Preferences.IsCodex(bridge.Origin(field)) ? options.CodexMode : options.EditorMode) ?? options.Mode;
            string context=field?.Text??text;
            var masked=checker.ReviewText(context).Substring(start,text.Length);
            var proposals=SmartReview.Collect(checker,context)
                .Where(i=>i.Edit.Start>=start && i.Edit.Start+i.Edit.Before.Length<=start+text.Length)
                .Select(i=>i with { Edit=i.Edit with { Start=i.Edit.Start-start } }).ToList();
            if(LanguageReview.Detect(options.GrammarFolder) is (true,true))
            {
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
                try { proposals.AddRange(await LanguageReview.Check(masked,timeout.Token,options.GrammarFolder)); }
                catch(Exception e) when(LanguageReview.Unavailable(e)) { status.Text=Loc.T("CheckBasic"); }
            }
            if(IsDisposed || paused || !Current()) return;
            if(field==null && (await SelectionReader.FromFocus(origin,editor?.App,true)!=text ||
                IsDisposed || paused || NativeField.Focus()!=origin)) return;
            var panel=new MessagePanel(text,SmartReview.Order(text,proposals.Where(p=>CorrectionEngine.ReviewAllowed(context,start+p.Edit.Start))),field!=null);
            var accepted=panel.Open(anchor);
            if(accepted==null || field==null || IsDisposed || paused) return;
            bool applied=local ? Insert(field,WholeIfEmpty(field),accepted) :
                Current() && SelectionReview.Apply(field,accepted,panel.Selected);
            if(applied)
            {
                status.Text=Loc.T("StatusDone");
                if(!invalidFile && options.LearnPatterns && engine.Profile is {} profile &&
                    SmartReview.Teach(profile,panel.Selected))
                {
                    options.PatternCounts=profile.Snapshot();
                    if(!options.Save()) status.Text=Loc.T("StatusSaveFailed");
                }
                return;
            }
            if(local) status.Text=Loc.T("StatusTextChangedRetry");
            else MessageBox.Show(Loc.T("StatusTextChangedRetry"),"untypo");
        }
        finally { busy=false; live.Reset(); if (!IsDisposed) RefreshTimer(); }
    }
}
