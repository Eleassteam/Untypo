using Untypo.Desktop;
using Untypo.Rules;
using Untypo.Localization;
using System.IO;

internal static class ReviewTests
{
    public static void Run(Action<string,bool> check)
    {
        var profile = new Preferences { Automatic = true, AllApps = true, Hotkeys = true, Browsers = true,
            Ignored = "myword", Snippets = "word=private\n/foo=sensitive", Model = "custom-model",
            Style = "private", Styles = "private", Applications = "private", Language = "ru",
            BrowserMode = CorrectionMode.Aggressive, Mode = CorrectionMode.Cautious };
        var safe = LocalTools.Export(profile);
        var target = new Preferences { Snippets="x=keep" };
        var clean = LocalTools.Import(safe,target);
        check("default backup excludes user content, app grants and credentials",
            !new[]{"myword","private","sensitive","custom-model","Hotkeys","AllApps"}.Any(safe.Contains) &&
            clean.Snippets == target.Snippets && !clean.AllApps && !clean.Browsers && !clean.CodexTyping &&
            clean.Mode == CorrectionMode.Cautious && clean.BrowserMode == CorrectionMode.Aggressive);
        var complete = LocalTools.Import(LocalTools.Export(profile,true),target);
        check("optional dictionary import is staged",complete.Snippets == profile.Snippets && complete.Ignored == "myword" &&
            target.Ignored == "" && !complete.Hotkeys && !complete.AllApps && complete.Style == "");
        foreach (var bad in new[]{"{}",safe.Replace("Cautious","Unknown"),safe.Replace("Version","AllApps"),
                 LocalTools.Export(profile,true).Replace("word=private","bad")})
        {
            bool failed = false;
            try { LocalTools.Import(bad,target); }
            catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException) { failed = true; }
            check("reject bad profile before save",failed);
        }
        var report = LocalTools.Report(3,0);
        check("local issue report has no personal data",report.Contains("Codex") && report.Contains("Synthetic") &&
            report.Contains("Version") && !report.Contains("myword") && !report.Contains("Users"));
        check("missing LT path is detected",!LanguageReview.Detect(Path.GetTempPath()).Module);
        var options = new Preferences();
        var original = options.Snippets;
        check("refuse to save a personal rule silently on failure",
            !options.Remember("гитхаб","GitHub",()=>false) && options.Snippets == original);
        check("only explicit personal mappings are saved",options.Remember("гитхаб","GitHub",()=>true) &&
            !options.Remember("гитхаб","Repo",()=>true) && !options.Remember("ххх","не\nслово",()=>true));
        var engine = new CorrectionEngine();
        options.Apply(engine);
        check("personal mapping active",engine.Correct("гитхаб")=="GitHub");
        check("permanent exception survives settings round trip",
            options.Remember("превет",null,()=>true) && CorrectionEngine.ParseIgnored(options.Ignored).Contains("превет"));
        string code = "😀 text `I has` https://demo.test/я @ник #проба C:\\dev\\file.cs 10:50";
        string masked = engine.ReviewText(code);
        check("mask private tokens without shifting offsets",masked.Length == code.Length &&
            !masked.Contains("has") && !masked.Contains("demo") && !masked.Contains("ник") && !masked.Contains("file.cs"));
        var learned = new DraftLearning();
        TextEdit? Try(string value) => learned.Observe(new(1,value,value.Length,value.Length,11,false));
        check("one manual correction never persists",Try("гитхаб ") == null && Try("гитхаб") == null && Try("GitHub ") == null);
        learned.Selection(new(1,"гитхаб",0,6,11,false));
        check("explicit repeated edit keeps brand case",Try("GitHub ") is {Before:"гитхаб",After:"GitHub"});
        learned.Reset();
        check("learn an intentional repeated replacement",
            Try("проектт ") == null && Try("проект ") == null && Try("проект проектт ") == null &&
            Try("проект проект ") is { Before:"проектт", After:"проект" });
        foreach (string lang in new[]{"en","ru"})
        {
            Loc.SetLanguage(lang);
            using var popup = new ExternalHint();
            int clicks = 0;
            var edge = new Rectangle(-1280,0,1280,720);
            var edit = new TextEdit(0,"Я думаю что","Я думаю, что");
            popup.Prepare(edge,new Rectangle(-10,690,1,20),edit,()=>clicks++);
            var tile = popup.Controls["Hint"]!;
            check("popup stays on negative-coordinate screen above bottom caret",
                edge.Contains(popup.Bounds) && popup.Bottom < 690 && tile.Text==edit.After);
            check("hint announces original and proposed value",tile.AccessibleName!=null &&
                tile.AccessibleName.Contains(edit.Before) && tile.AccessibleName.Contains(edit.After));
            var activation = Message.Create(tile.Handle,0x21,0,0);
            var handler = tile.GetType().GetMethod("WndProc", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance)!;
            object[] call = [activation];
            handler.Invoke(tile,call);
            check("popup click must not activate its window", ((Message)call[0]).Result==3 && !popup.Visible);
            var click = tile.GetType().GetMethod("OnMouseClick", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance)!;
            void Pick(int x) => click.Invoke(tile,[new MouseEventArgs(MouseButtons.Left,1,x,15,0)]);
            Pick(tile.Width-12);
            check("popup close only dismisses",clicks==0 && tile.Text.Length==0);
            popup.Prepare(edge,new Rectangle(-1200,10,1,20),edit,()=>clicks++);
            Pick(25);
            Pick(25);
            check("popup accepts once",clicks==1 && tile.Text.Length==0);
            using var form = new Workbench(new Preferences());
            _ = form.Handle;
            var box = (TextBox)form.Controls["Draft"]!;
            _ = box.Handle;
            var card = form.Controls["Hint"]!;
            foreach(int width in new[]{590,790,1150})
            {
                form.Width=width;
                box.Text = new string('и',58)+" Я думаю что ";
                box.SelectionStart=box.Text.Length;
                form.UpdateHints(NativeField.Read(box.Handle)!,false);
                check($"{lang} {width}: narrow caret suggestion in draft",card.Text=="Я думаю, что" &&
                    box.Bounds.Contains(card.Bounds));
                check($"{lang} {width}: Tab applies and keeps trailing separator",HiddenFields.Command(form,Keys.Tab) &&
                    box.Text.EndsWith("Я думаю, что ") && box.SelectionStart==box.Text.Length);
                box.Text = "I has ";
                box.SelectionStart=box.Text.Length;
                form.UpdateHints(NativeField.Read(box.Handle)!,false);
                check("Esc dismisses the suggestion",HiddenFields.Command(form,Keys.Escape) && box.Text=="I has ");
            }
            box.Text="I has ";
            box.SelectionStart=box.Text.Length;
            form.UpdateHints(NativeField.Read(box.Handle)!,false);
            box.SelectionStart=0;
            HiddenFields.Command(form,Keys.Tab);
            check("caret movement invalidates pending acceptance",box.Text=="I has ");
            box.Text="I has an idea. She are here.";
            form.StartReview([new(new(2,"has","have"),"agreement"),new(new(19,"are","is"),"agreement")]);
            check("review first exact range",box.SelectedText=="has");
            check("second offset follows first edit",HiddenFields.Command(form,Keys.Tab) && box.SelectedText=="are");
            check("accept both independent edits",HiddenFields.Command(form,Keys.Tab) && box.Text=="I have an idea. She is here.");
            box.Text = "I has an idea. She are here.";
            form.StartReview([new(new(2,"has","have"),"agreement"),new(new(19,"are","is"),"agreement")]);
            check("skip keeps original range",HiddenFields.Command(form, Keys.Control|Keys.Right) && box.SelectedText=="are"
                && HiddenFields.Command(form,Keys.Tab) && box.Text=="I has an idea. She is here.");
            form.StartReview([new(new(2,"has","have"),"agreement")]);
            check("Esc leaves no selection to overwrite",HiddenFields.Command(form,Keys.Escape) &&
                box.SelectionLength == 0 && box.Text=="I has an idea. She is here.");
        }
        Loc.SetLanguage("ru");
    }

    public static void LocalIntegration(string root)
    {
        foreach(var (sample,wanted) in new[]{
            ("😀 Сообщение.\r\nОна пришёл домой.", "Она пришла"),
            ("😀 I has a cat.\r\nShe are here.", "have")})
        {
            var result = LanguageReview.Check(new CorrectionEngine().ReviewText(sample),
                CancellationToken.None, root).GetAwaiter().GetResult();
            if (!result.Any(i=>i.Edit.After==wanted && sample.Substring(i.Edit.Start,i.Edit.Before.Length)==i.Edit.Before))
                throw new InvalidDataException("No matching offline grammar result");
            Console.WriteLine($"LanguageTool: {wanted} OK");
        }
    }
}
