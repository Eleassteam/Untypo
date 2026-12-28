using Untypo.Rules;

namespace Untypo.Desktop;

// One in-memory outcome per adapter. Never keep a handle, title, process name, URL or input.
internal static class TypingStatus
{
    internal enum Surface { Codex, Telegram, Discord, Browser, Standard, Other, Draft }
    private static readonly Dictionary<Surface,ChatOutcome> latest = [];
    private static Dictionary<Surface,ChatOutcome> visible = [];
    internal static void Record(Surface surface,ChatOutcome outcome)
    {
        if(outcome is not (ChatOutcome.None or ChatOutcome.Waiting)) latest[surface]=outcome;
    }
    internal static void Publish() => visible=new(latest);
    internal static string Status(Surface surface,Preferences prefs)
    {
        if(!prefs.Automatic) return "DiagnosticOff";
        bool granted=surface switch
        {
            Surface.Codex=>prefs.CodexTyping, Surface.Telegram=>prefs.TelegramTyping,
            Surface.Discord=>prefs.DiscordTyping, Surface.Browser=>prefs.Browsers,
            Surface.Standard=>prefs.External||prefs.AllApps||prefs.CodexTyping,
            Surface.Other=>prefs.AllApps, _=>true
        };
        if(!granted)return "DiagnosticDenied";
        return "Diagnostic"+visible.GetValueOrDefault(surface);
    }
}

internal sealed partial class Workbench
{
    private void LearnConfirmed(TextEdit edit)
    {
        if(invalidFile || !options.LearnPatterns || engine.Profile is not {} profile ||
            !profile.Learn(edit.Before,edit.After)) return;
        options.PatternCounts=profile.Snapshot();
        if(!options.Save()) status.Text=Loc.T("StatusSaveFailed");
    }

    private void TrackChat(ChatTarget target,ChatOutcome outcome)
    {
        var surface=target.App switch {
            Messenger.Telegram=>TypingStatus.Surface.Telegram,
            Messenger.Discord=>TypingStatus.Surface.Discord,
            Messenger.Browser=>TypingStatus.Surface.Browser,
            _=>target.Codex ? TypingStatus.Surface.Codex : TypingStatus.Surface.Other
        };
        TypingStatus.Record(surface,outcome);
    }

    private void TrackField(Field current,bool changed)
    {
        var surface=current.Handle==draft.Handle ? TypingStatus.Surface.Draft :
            Preferences.IsCodex(bridge!.Origin(current)) ? TypingStatus.Surface.Codex : TypingStatus.Surface.Standard;
        if(changed || live.Suggestion!=null || current.End>0 && current.End<=current.Text.Length &&
            char.IsWhiteSpace(current.Text[current.End-1]))
            TypingStatus.Record(surface,changed || live.Feedback!=null ? ChatOutcome.Corrected :
                live.Suggestion!=null ? ChatOutcome.Suggested : ChatOutcome.Skipped);
    }
}
