using System.IO;
using Untypo.Desktop;
using Untypo.Rules;

internal static class PreviewTests
{
    internal static void Run(Action<string,bool> check)
    {
        check("desktop yields to enabled browser extension",
            !ChatReader.EligibleEditor("Chrome","textarea untypo-extension-active","",true,true));
        var prefs = new Preferences();
        check("persistence requires opt-in", !prefs.SaveDraft && !prefs.SavePockets);
        var dir = Directory.CreateTempSubdirectory("untypo-recovery-");
        try
        {
            var disk = new Recovery(dir.FullName);
            var clips = new Scratchbook(30);
            clips.Remember("own one");
            clips.Remember("from external", false);
            clips.Remember("own two");
            check("default writes nothing", disk.Save(prefs, "draft",clips) && !dir.EnumerateFiles().Any());
            prefs.SaveDraft = prefs.SavePockets = true;
            check("recoverable save", disk.Save(prefs,"draft",clips));
            var restart = new Recovery(dir.FullName);
            var read = new Scratchbook(30);
            check("recover only local records",restart.Load(prefs,read,out var draft) && draft=="draft" &&
                read.Items.SequenceEqual(new[]{"own two","own one"}));
            check("no plain text on disk",dir.EnumerateFiles().All(f=>!File.ReadAllText(f.FullName).Contains("own")));
            File.WriteAllText(Path.Combine(dir.FullName,"clip0.bin"),"broken");
            read.Clear();
            check("isolated bad record",!restart.Load(prefs,read,out draft) && draft=="draft" &&
                read.Items.SequenceEqual(new[]{"own one"}));
            prefs.SavePockets=false;
            check("disabling pockets erases only stored pockets",disk.Save(prefs,"draft",clips) &&
                dir.EnumerateFiles().Single().Name=="draft.bin");
            prefs.SaveDraft=false;
            check("turning off clears saved draft",disk.Save(prefs,"draft",clips) && !dir.EnumerateFiles().Any());
        }
        finally { dir.Delete(true); }

        var folder = Directory.CreateTempSubdirectory("untypo-session-");
        try
        {
            var files=new Recovery(folder.FullName);
            var local=new Preferences { SaveDraft=true };
            using (var app=new Workbench(local,storage:files))
            {
                app.StartTray(false);
                ((TextBox)app.Controls["Draft"]!).Text="аварийное восстановление";
                var watch=System.Diagnostics.Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds<900) { Application.DoEvents(); Thread.Sleep(10); }
                using var afterCrash=new Workbench(local,storage:files);
                check("draft durable before shutdown",afterCrash.Controls["Draft"]!.Text=="аварийное восстановление");
                app.Controls["Draft"]!.Text="last change before exit";
            }
            using var afterExit=new Workbench(local,storage:files);
            check("shutdown flushes pending draft", afterExit.Controls["Draft"]!.Text=="last change before exit");
        }
        finally { folder.Delete(true); }

        foreach(var language in new[]{"ru","en"})
        {
            var o=new TrayPanel(new Preferences{Language=language},false,false).Options;
            o.Welcome();
            o.Trial.Text="ghbdtn ";
            check(language+" live onboarding practice",o.Trial.Text=="привет ");
            o.SelectPage(4);
            o.Detail("report");
            o.Sample.Text="fictional";
            o.Got.Text="wrong";
            o.Wanted.Text="right";
            check(language+" report preview reflects only manual examples",o.ReportView.Text.Contains("fictional") &&
                o.ReportView.Text.Contains("wrong") && o.ReportView.Text.Contains("right") &&
                o.ReportView.Text.Contains("Windows") && !o.ReportView.Text.Contains("ghbdtn"));
            check(language+" tools back navigation",o.BackDetail() && !o.BackDetail());
            o.Detail("data");o.SaveClips.IsChecked=true;o.Recent.IsChecked=false;
            check(language+" independent privacy settings", o.Collect() is { SavePockets:true, SaveDraft:false, Recent:false });
        }
        check("do not rewrite a whole pasted word in a foreign native field",
            !LiveSession.SafeExternalBoundary(4,4,7) && !LiveSession.SafeExternalBoundary(3,4,16) &&
            LiveSession.SafeExternalBoundary(1,4,2));

        var changes = new RecentChanges();
        for (int i=0;i<40;i++) changes.Add(new(i,"превет","привет"));
        changes.Add(new(0,"sensitive fragment","do not store"));
        check("history limited to 20 single words",changes.Items.Count==20 && changes.Items[0].Before=="превет" &&
            changes.Items.All(x=>x.Start==0));
        changes.Clear();
        check("history clear",changes.Items.Count==0);
        var text = "Я вижу как работает API. She don't agree. 😀";
        var engine = new CorrectionEngine();
        var edits = engine.Hints(engine.ReviewText(text)).ToList();
        check("bilingual review only",edits.Any(x=>x.After=="Я вижу, как") &&
            edits.Any(x=>x.After=="She doesn't") && edits.All(e=>text.Substring(e.Start,e.Before.Length)==e.Before));
        check("separate local grammar languages",LanguageReview.Fragments(text).Select(x=>x.Language).SequenceEqual(new[]{"ru","en-US"}));
        check("nothing inside code or links",!engine.Hints(engine.ReviewText("`She don't` https://example.org/hello")).Any());
        using var box=new TextBox { Text="I has a cat." };
        box.Select(0,5);
        var selected=NativeField.Read(box.Handle)!;
        check("cannot replace an unfocused selection",!SelectionReview.Apply(selected,"I have") && box.Text=="I has a cat.");
        box.Text="I has changed";
        box.Select(0,5);
        check("stale selection rejected",!SelectionReview.Apply(selected,"I have") && box.Text=="I has changed");
        check("report has expected values",LocalTools.Report(3,0,new Preferences {CodexMode=CorrectionMode.Cautious},
            "synthetic","expected","actual").Contains("Cautious"));
    }
}
