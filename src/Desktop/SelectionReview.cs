using Untypo.Rules;
using static Untypo.Desktop.Ui;

namespace Untypo.Desktop;

// Review works on a private copy. One explicit action applies the accepted
// changes only if the originating native selection is still exactly the same.
internal static class SelectionReview
{
    internal static bool Apply(Field field, string value)
    {
        string replacement=field.Normalize(value);
        return field.Start < field.End && !string.IsNullOrWhiteSpace(value) && replacement!=field.Selection &&
            NativeField.Focus().Control==field.Handle &&
            NativeField.Replace(field,field.Start,field.End-field.Start,replacement,field.Start+replacement.Length,true);
    }

    internal static string? Review(string text, IEnumerable<ReviewItem> proposals, bool native)
    {
        using var window = new Form { Text="untypo  /  "+Loc.T("CheckGrammar"),
            ClientSize=new Size(650,460), MinimumSize=new Size(520,400),StartPosition=FormStartPosition.CenterScreen };
        Graphite(window);
        var original=Area("Source",Loc.T("OriginalTextLabel"),text);
        var preview=Area("Result",Loc.T("ReviewResult"),text);
        original.ReadOnly=preview.ReadOnly=true;
        var note=Note("");
        note.MaximumSize=new Size(580,0);
        string value=text;
        var edits=new Queue<ReviewItem>();
        int end=0,delta=0;
        foreach (var item in proposals.OrderBy(x=>x.Edit.Start).ThenByDescending(x=>x.Edit.Before.Length))
        {
            var e=item.Edit;
            if (e.Start<end || e.Before.Length==0 || e.Start>text.Length-e.Before.Length ||
                !text.AsSpan(e.Start,e.Before.Length).SequenceEqual(e.Before)) continue;
            end=e.Start+e.Before.Length;
            edits.Enqueue(item);
        }
        int total=edits.Count;
        var accept=Btn(Loc.T("AcceptChange"),()=>{});
        var skip=Btn(Loc.T("SkipChange"),()=>{});
        var apply=Btn(Loc.T(native?"InsertButton":"CopyButton"),()=>{
            if (native || Copy(value)) window.DialogResult=DialogResult.OK;
            else note.Text=Loc.T("CopyFailed");
        });
        var cancel=Btn(Loc.T("CancelButton"),window.Close);
        window.CancelButton=cancel;
        window.Controls.Add(Stack((Note(Loc.T("OriginalTextLabel")),0),(original,45),
            (Note(Loc.T("ReviewResult")),0),(preview,55),(note,0),(Row(accept,skip,apply,cancel),0)));
        void Step(bool yes)
        {
            if (!edits.TryDequeue(out var item)) return;
            if (yes)
            {
                var e=item.Edit;
                value=value.Remove(e.Start+delta,e.Before.Length).Insert(e.Start+delta,e.After);
                delta+=e.After.Length-e.Before.Length;
            }
            ShowNext();
        }
        void ShowNext()
        {
            accept.Enabled=skip.Enabled=edits.Count>0;
            apply.Enabled=edits.Count==0 && value!=text;
            window.AcceptButton=accept.Enabled ? accept : null;
            if (edits.TryPeek(out var item))
            {
                var e=item.Edit;
                note.Text=$"{total-edits.Count+1} / {total}    {e.Before}  →  {e.After}";
                preview.Text=value.Remove(e.Start+delta,e.Before.Length).Insert(e.Start+delta,e.After).ReplaceLineEndings();
                original.Select(text[..e.Start].ReplaceLineEndings().Length,e.Before.Length);
                preview.Select(value[..(e.Start+delta)].ReplaceLineEndings().Length,e.After.Length);
                original.ScrollToCaret(); preview.ScrollToCaret();
                return;
            }
            preview.Text=value.ReplaceLineEndings();
            original.DeselectAll();
            note.Text=Loc.T(total==0 ? "CheckNone" : value==text ? "StatusNoReplacements" : native ? "ReviewConfirm" : "ReviewCopy");
        }
        accept.Click+=(_,_)=>Step(true);
        skip.Click+=(_,_)=>Step(false);
        ShowNext();
        return window.ShowDialog()==DialogResult.OK && native ? value : null;
    }
}

internal sealed partial class Workbench
{
    private async Task CheckSelection()
    {
        if (bridge==null || paused || busy) return;
        var origin=NativeField.Focus();
        var field=bridge.Current(options,origin);
        var editor=field==null ? DesktopInput.ChatTargetFor(options,origin) : null;
        if (field==null && (NativeField.Standard(origin.Control,out _) ||
            bridge.AllowedApp(options,origin.Pid)==null && editor==null)) return;
        BeginBusy();
        RefreshTimer();
        try
        {
            var text = field?.Selection ?? await SelectionReader.FromFocus(origin,editor?.App);
            if (string.IsNullOrWhiteSpace(text) || text.Length>LanguageReview.Limit || NativeField.Focus()!=origin) return;
            string masked=field==null ? engine.ReviewText(text) : engine.ReviewText(field.Text).Substring(field.Start,text.Length);
            var items=engine.Hints(masked).Select(e=>new ReviewItem(e,Loc.T("HintType"))).ToList();
            if (LanguageReview.Detect(options.GrammarFolder) is (true,true))
            {
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
                try { items.AddRange(await LanguageReview.Check(masked,timeout.Token,options.GrammarFolder)); }
                catch (Exception e) when (LanguageReview.Unavailable(e)) { status.Text=Loc.T("CheckBasic"); }
            }
            if (IsDisposed || paused || NativeField.Focus()!=origin ||
                field!=null && bridge.Current(options,origin)!=field) return;
            string? accepted=SelectionReview.Review(text,items,field!=null);
            if (accepted==null || field==null) return;
            if (NativeField.Focus()==origin && bridge.Current(options,origin)==field &&
                SelectionReview.Apply(field,accepted)) return;
            MessageBox.Show(Loc.T("StatusTextChangedRetry"),"untypo");
        }
        finally { busy=false; live.Reset(); if (!IsDisposed) RefreshTimer(); }
    }
}
