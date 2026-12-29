using System.IO;
using Untypo.Rules;

namespace Untypo.Desktop;

internal sealed partial class Workbench
{
    private enum HintPurpose { Live, Review, Learn, Exception }
    private readonly HintCard card = new();
    private readonly DraftLearning learning = new();
    private HintPurpose purpose;
    private Field? snapshot;
    private TextEdit? proposed;
    private bool typed, reviewing;
    private CancellationTokenSource? checking;
    private List<ReviewItem> queue = [];
    private int index, shift;
    private bool basic;

    private void SetupHints()
    {
        Controls.Add(card);
        card.Pick += ChooseHint;
        draft.TextChanged += (_, _) =>
        {
            if (reviewing) return;
            if (checking != null || proposed != null) StopHints();
            typed = true;
        };
        draft.MouseDown += (_, _) => StopHints();
        draft.KeyPress += (_, e) =>
        {
            if (!paused && !busy && options.Automatic && options.ShowHints && char.IsLetter(e.KeyChar) &&
                draft.SelectionLength is >= 3 and <= 40 && NativeField.Read(draft.Handle) is { } field)
                learning.Selection(field);
        };
        draft.MouseWheel += (_, _) => StopHints();
        draft.LostFocus += (_, _) => StopHints();
        Resize += (_, _) => StopHints();
        VisibleChanged += (_, _) => { if (!Visible) StopHints(); };
    }

    private void StopHints()
    {
        var token = checking;
        checking = null;
        token?.Cancel();
        if (!card.IsDisposed) { card.Visible = false; card.Forget(); }
        proposed = null;
        snapshot = null;
        typed = false;
        queue.Clear();
        learning.Reset();
        if (token != null && !IsDisposed && !Disposing) status.Text = Loc.T("CheckStopped");
    }

    internal void UpdateHints(Field current, bool autoFixed)
    {
        if (autoFixed)
        {
            typed = false;
            learning.Reset();
            if (NativeField.Read(draft.Handle) is { } fixedText && fixedText.Start == fixedText.End)
                current = fixedText;
            else return;
        }
        else if (proposed != null && current != snapshot) { StopHints(); return; }
        else if (!typed || checking != null || proposed != null) return;
        typed = false;
        if (paused || busy || !options.Automatic || !options.ShowHints || current.Start != current.End) return;
        if (!autoFixed && learning.Observe(current) is { } pair && !engine.Personal.ContainsKey(pair.Before) &&
            !engine.Ignored.Contains(pair.Before) && !engine.Ignored.Contains(pair.After))
        {
            Offer(current, pair, HintPurpose.Learn, Loc.T("HintPersonal"));
            return;
        }
        if (engine.HintAt(current.Text,current.End) is { } edit)
            Offer(current, edit, HintPurpose.Live, Loc.T("HintType"));
    }

    private void Offer(Field field, TextEdit edit, HintPurpose kind, string reason)
    {
        purpose = kind;
        snapshot = field;
        proposed = edit;
        typed = false;
        var anchor = draft.GetPositionFromCharIndex(kind == HintPurpose.Review ? field.Start : Math.Max(0,field.End-1));
        anchor.Offset(draft.Left,draft.Top);
        string label = kind == HintPurpose.Learn ? edit.Before + " → " + edit.After : edit.After;
        card.Present(draft.Bounds, anchor, draft.Font.Height, label, reason, kind == HintPurpose.Review && index + 1 < queue.Count,
            kind is HintPurpose.Review or HintPurpose.Live ? edit.Before : null);
        tips.SetToolTip(status, reason);
    }

    private bool HandleHintKey(Keys keys)
    {
        if (keys == Keys.F7) { _ = ReviewDraft(); return true; }
        if (keys == Keys.Escape && (checking != null || proposed != null))
        { CloseHint(); return true; }
        if (proposed == null) return false;
        if (keys == Keys.Tab) { ChooseHint(0); return true; }
        if (keys == (Keys.Control | Keys.Right) && purpose == HintPurpose.Review)
        { ChooseHint(1); return true; }
        if (keys is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown)
            StopHints();
        return false;
    }

    private void CloseHint()
    {
        if (proposed != null && purpose == HintPurpose.Review && snapshot is { } state &&
            NativeField.Read(draft.Handle) == state) draft.Select(state.End,0);
        StopHints();
        status.Text = Loc.T("CheckStopped");
    }

    private void ChooseHint(int action)
    {
        if (proposed is not { } edit || snapshot is not { } field) return;
        if (action == 2) { CloseHint(); return; }
        if (NativeField.Read(draft.Handle) != field || busy)
        { StopHints(); status.Text = Loc.T("StatusTextChangedRetry"); return; }
        if (purpose is HintPurpose.Learn or HintPurpose.Exception)
        {
            bool saved = !invalidFile && options.Remember(edit.Before,
                purpose == HintPurpose.Exception ? null : edit.After, () => options.Save());
            if (saved)
            {
                if (purpose==HintPurpose.Learn) LearnConfirmed(edit);
                live.ApplyPreferences(options);
            }
            StopHints();
            status.Text = Loc.T(saved ? "HintSaved" : "StatusSaveFailed");
            draft.Focus();
            return;
        }
        bool inReview = purpose == HintPurpose.Review;
        bool applied = action == 0;
        if (applied)
        {
            int delta = edit.After.Length - edit.Before.Length;
            int caret = inReview ? edit.Start + edit.After.Length : field.End + delta;
            reviewing = true;
            try
            {
                if (edit.Start < 0 || edit.Start + edit.Before.Length > field.Text.Length ||
                    field.Text.Substring(edit.Start, edit.Before.Length) != edit.Before ||
                    !NativeField.Replace(field,edit.Start,edit.Before.Length,edit.After,caret))
                { StopHints(); status.Text = Loc.T("StatusCantChange"); return; }
                live.IgnoreNext(NativeField.Read(draft.Handle));
                LearnConfirmed(edit);
                shift += delta;
            }
            finally { reviewing = false; }
        }
        draft.Focus();
        if (inReview && ++index < queue.Count) { ShowNext(); return; }
        if (inReview && !applied) draft.Select(field.End,0);
        StopHints();
        status.Text = Loc.T(inReview ? "CheckDone" : "HintAccepted");
    }

    private void ShowNext()
    {
        var item = queue[index];
        var edit = item.Edit with { Start = item.Edit.Start + shift };
        draft.Select(edit.Start, edit.Before.Length);
        draft.ScrollToCaret();
        if (NativeField.Read(draft.Handle) is not { } field || field.Selection != edit.Before)
        { StopHints(); status.Text = Loc.T("StatusTextChangedRetry"); return; }
        Offer(field, edit, HintPurpose.Review, item.Reason);
        status.Text = Loc.T("CheckProgress", index+1, queue.Count) + (basic ? " · " + Loc.T("CheckBasic") : "");
    }

    internal void StartReview(IEnumerable<ReviewItem> items)
    {
        queue.Clear();
        shift = index = 0;
        int end = 0;
        foreach (var item in items.OrderBy(x => x.Edit.Start).ThenByDescending(x => x.Edit.Before.Length))
        {
            if (item.Edit.Start < end || item.Edit.Before == item.Edit.After) continue;
            queue.Add(item);
            end = item.Edit.Start + item.Edit.Before.Length;
        }
        if (queue.Count == 0) { status.Text = Loc.T(basic ? "CheckBasic" : "CheckNone"); return; }
        ShowNext();
    }

    private async Task ReviewDraft()
    {
        if (busy) return;
        StopHints();
        draft.Focus();
        if (NativeField.Read(draft.Handle) is not { } field) return;
        var range = WholeIfEmpty(field);
        var text = range.Selection;
        if (string.IsNullOrWhiteSpace(text)) { status.Text = Loc.T("CheckEmpty"); return; }
        if (text.Length > LanguageReview.Limit) { status.Text = Loc.T("CheckLarge"); return; }
        status.Text = Loc.T("CheckWorking");
        using var source = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        checking = source;
        basic = false;
        string masked = engine.ReviewText(field.Text).Substring(range.Start,text.Length);
        var items = PhraseReview.ReviewGrammar(masked).Concat(engine.Hints(masked)).Concat(engine.Punctuation(masked))
            .Select(e => new ReviewItem(e, Loc.T("HintType"))).ToList();
        try
        {
            var deep = await LanguageReview.Check(masked, source.Token, options.GrammarFolder);
            items.AddRange(deep);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException
            or System.ComponentModel.Win32Exception or UnauthorizedAccessException or OperationCanceledException
            or System.Text.Json.JsonException or KeyNotFoundException or FormatException)
        {
            if (checking != source) return;
            basic = true;
        }
        if (checking != source || IsDisposed) return;
        checking = null;
        if (!draft.Focused || NativeField.Read(draft.Handle) != field)
        { status.Text = Loc.T("StatusTextChangedRetry"); return; }
        StartReview(items.Where(x => CorrectionEngine.ReviewAllowed(field.Text,range.Start+x.Edit.Start) && !x.Edit.Before.Contains('\ufffc') &&
            text.AsSpan(x.Edit.Start, x.Edit.Before.Length).SequenceEqual(x.Edit.Before))
            .Select(x => x with { Edit = x.Edit with { Start = x.Edit.Start + range.Start } }));
    }
}
