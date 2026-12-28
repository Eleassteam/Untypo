using static Untypo.Desktop.Ui;

namespace Untypo.Desktop;

internal sealed partial class Workbench
{
    private void PreviewTranslit()
    {
        if(busy || NativeField.Read(draft.Handle) is not {} field)return;
        var range=WholeIfEmpty(field);
        if(range.Selection.Length>LanguageReview.Limit){status.Text=Loc.T("CheckLarge");return;}
        string value=engine.Transliterate(range.Selection);
        if(value==range.Selection){status.Text=Loc.T("StatusNoReplacements");return;}
        BeginBusy();
        try
        {
            using var dialog=new Form{Text="untypo  /  "+Loc.T("TranslitButton"),ClientSize=new(610,390),
                MinimumSize=new(450,320),StartPosition=FormStartPosition.CenterParent};
            Graphite(dialog);
            var source=Area("Original",Loc.T("OriginalTextLabel"),range.Selection);
            var preview=Area("Preview",Loc.T("ReviewResult"),value);
            source.ReadOnly=preview.ReadOnly=true;
            var apply=Btn(Loc.T("InsertButton"),()=>dialog.DialogResult=DialogResult.OK);
            var cancel=Btn(Loc.T("CancelButton"),dialog.Close);
            dialog.CancelButton=cancel;
            dialog.Controls.Add(Stack((Note(Loc.T("OriginalTextLabel")),0),(source,50),
                (Note(Loc.T("ReviewResult")),0),(preview,50),(Row(apply,cancel),0)));
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            status.Text=NativeField.Read(draft.Handle)==field && Insert(field,range,value)
                ? Loc.T("StatusDone") : Loc.T("StatusTextChangedRetry");
        }
        finally{busy=false;RefreshTimer();draft.Focus();}
    }
}
