using Untypo.Rules;
using static Untypo.Desktop.Ui;

namespace Untypo.Desktop;

// The undo state stays in the editor sessions. History only gets short word pairs.
internal sealed class RecentChanges
{
    internal readonly List<TextEdit> Items = [];
    internal void Add(TextEdit edit)
    {
        if (edit.Before == edit.After || LiveSession.Note(0,edit.Before,edit.After) is not { } item) return;
        Items.Insert(0,item);
        if (Items.Count>20) Items.RemoveAt(20);
    }
    internal void Clear() => Items.Clear();
}

internal sealed partial class Workbench
{
    private readonly RecentChanges recent = new();
    private TextEdit? undoEntry;
    private void Record(TextEdit edit)
    {
        if (!options.Recent || edit.Before == edit.After) return;
        recent.Add(edit);
        undoEntry = recent.Items.FirstOrDefault();
    }

    private void ShowRecent()
    {
        if (busy) return;
        using var dialog = new Form { Text="untypo  /  "+Loc.T("RecentTitle"), ClientSize=new Size(510,343),
            MinimumSize=new Size(470,300),StartPosition=FormStartPosition.CenterParent };
        Graphite(dialog);
        var rows = new ListBox { IntegralHeight=false, BackColor=Color.FromArgb(27,27,30),
            ForeColor=dialog.ForeColor, BorderStyle=BorderStyle.FixedSingle, HorizontalScrollbar=true,
            AccessibleName=Loc.T("RecentTitle") };
        foreach (var item in recent.Items) rows.Items.Add(item.Before+"   →   "+item.After);
        var note=Note(Loc.T(!options.Recent ? "RecentOff" : rows.Items.Count==0 ? "RecentEmpty" : "RecentHint"));
        var field=NativeField.Read(draft.Handle);
        var undo=Btn(Loc.T("UndoButton"),() => {
            if (rows.SelectedIndex!=0 || recent.Items.Count==0 || undoEntry!=recent.Items[0] ||
                field==null || NativeField.Read(draft.Handle)!=field || !TryUndo(field))
            { note.Text=Loc.T("StatusNoUndo"); return; }
            dialog.Close();
        });
        var except=Btn(Loc.T("ToDictionaryButton"),() => {
            if (rows.SelectedIndex<0) return;
            SaveException(recent.Items[rows.SelectedIndex].Before);
            note.Text=status.Text;
            undo.Enabled=false;
        });
        var clear=Btn(Loc.T("ClearButton"),() => {
            recent.Clear(); undoEntry=null; rows.Items.Clear();
            note.Text=Loc.T("RecentEmpty"); undo.Enabled=except.Enabled=false;
        });
        var close=Btn(Loc.T("CloseButton"),dialog.Close);
        void UpdateActions()
        {
            except.Enabled=rows.SelectedIndex>=0;
            undo.Enabled=!paused && rows.SelectedIndex==0 && ReferenceEquals(recent.Items[0],undoEntry) &&
                field!=null && live.CanUndo(field);
        }
        rows.SelectedIndexChanged+=(_,_)=>UpdateActions();
        if (rows.Items.Count>0) rows.SelectedIndex=0;
        UpdateActions();
        dialog.Controls.Add(Stack((note,0),(rows,100),(Row(undo,except,clear,close),0)));
        dialog.CancelButton=close;
        BeginBusy();
        RefreshTimer();
        try { dialog.ShowDialog(this); }
        finally { busy=false; RefreshTimer(); }
    }
}
