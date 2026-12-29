using System.IO;
using W=System.Windows;
using C=System.Windows.Controls;
using B=System.Windows.Media.Imaging;
using Untypo.Localization;
using Untypo.Desktop;
using Untypo.Rules;

internal static class SmartReviewTests
{
    internal static void Run(Action<string,bool> check)
    {
        var engine=new CorrectionEngine();
        var input="😀 ghbdtn, севодня\r\nI has a plan. https://teh.org `ghbdtn`";
        var local=SmartReview.Collect(engine,input);
        var corrected=SmartReview.Render(input,local);
        check("whole message spelling layout grammar and original UTF16",corrected==
            "😀 привет, сегодня\r\nI have a plan. https://teh.org `ghbdtn`");
        check("accept only the second change", SmartReview.Render(input,local.Skip(1).Take(1))==
            input.Replace("севодня","сегодня"));
        check("skip all",SmartReview.Render(input,[])==input);
        check("do not review a command or protected name", SmartReview.Collect(engine,"/msg teh ghbdtn\n@ghbdtn #teh").Count==0);
        check("resolve stale and overlapping ranges",SmartReview.Order("abc",[
            new(new(0,"ab","x"),"first"),new(new(1,"b","y"),"overlap"),
            new(new(1,"d","a"),"stale"),new(new(3,"d","z"),"bad")]).Count==1);
        check("punctuation belongs to manual review",SmartReview.Render("привет,как дела?",
            SmartReview.Collect(engine,"привет,как дела?"))=="привет, как дела?");
        check("decimal stays intact",SmartReview.Collect(engine,"1,25 12:30 3.14").Count==0);
        check("protect code comments across correction types", SmartReview.Collect(engine,
            "// ghbdtn привет,как дела? I has a plan.").Count==0);
        check("preserve keyboard comma in wrong Russian layout",SmartReview.Render("cgfcb,j",
            SmartReview.Collect(engine,"cgfcb,j"))=="спасибо");
        foreach(var (sourceText,fixedText) in new[]{
            ("Возможно ты знаешь почему он ушёл","Возможно, ты знаешь, почему он ушёл"),
            ("Сообщи пожалуйста когда будешь дома","Сообщи, пожалуйста, когда будешь дома"),
            ("Нам нужно встретится завтра","Нам нужно встретиться завтра"),
            ("Она хочет научится плавать","Она хочет научиться плавать"),
            ("He didn't went home","He didn't go home"),
            ("Can she sends a message?","Can she send a message?"),
            ("I could of stayed","I could have stayed"),
            ("We saw an unusual bird","We saw an unusual bird"),
            ("Это возможно сделать","Это возможно сделать"),
            ("В 14:00 — https://teh.org, цена 12,50","В 14:00 — https://teh.org, цена 12,50")
        })
            check("manual grammar "+sourceText,SmartReview.Render(sourceText,
                SmartReview.Collect(engine,sourceText))==fixedText);
        var compact="ghbdtn,как дела?";
        check("punctuation next to layout error",SmartReview.Render(compact,SmartReview.Collect(engine,compact))=="привет, как дела?");
        var trained=new TypoProfile();
        var confirmed=new ReviewItem(new(0,"проврею","проверю"),"test");
        check("one message with repeated words counts once",SmartReview.Teach(trained,
            [confirmed,confirmed,new(new(5,"потом","потом,"),"comma")]) && trained.Count==1);
        var profile=new TypoProfile();
        for(int i=0;i<5;i++)profile.Learn("проврею","проверю");
        var personal=new Preferences{LearnPatterns=true,PatternCounts=profile.Snapshot()};
        personal.Apply(engine);
        check("sensitive preferences opt out by default",engine.CorrectMessage("размре")=="размре");
        personal.PersonalAuto=true;
        personal.Apply(engine);
        check("personal swap waits for repeated confirmations",engine.CorrectMessage("размре")=="размре");
        profile.Learn("проврею","проверю");
        personal.PatternCounts=profile.Snapshot();
        personal.Apply(engine);
        check("recurrent transposition can autocorrect by opt-in",engine.CorrectMessage("размре")=="размер");
        check("personal mode protects names and URLs",engine.CorrectMessage("Размре размре.ru @размре")=="Размре размре.ru @размре");
        engine.ProtectedTerms.Add("размре");
        check("topic protection above profile",engine.CorrectMessage("размре")=="размре");
        personal.DictionaryOnly=true;
        personal.Apply(engine);
        check("dictionary-only above profile",engine.CorrectMessage("размре")=="размре");
        personal.DictionaryOnly=false;personal.LearnPatterns=false;
        personal.Apply(engine);
        check("learning off disarms automatic edits",engine.CorrectMessage("размре")=="размре");
        var pair=new Field(1,"A teh X ghbdtn B",2,14,2,true);
        var pieces=SelectionReview.RichPieces(pair,SmartReview.Collect(new CorrectionEngine(),pair.Selection));
        check("RichEdit keeps formatting outside chosen changes",pieces.Count==2 &&
            pieces[0]==(8,6,"привет") && pieces[1]==(2,3,"the"));
        var source=new Field(5,"abc",2,2,12,false);
        check("no selection checks the whole field",SelectionReview.Scope(source)==(0,3));
        check("selection keeps its range",SelectionReview.Scope(source with {Start=1})==(1,1));
        check("empty or inaccessible drafts cannot be changed", !SelectionReview.Apply(source,"x"));
    }
    // Only use synthetic fixture files. “exact” assumes every suggested change was selected.
    internal static void Measure(string path)
    {
        var engine=new CorrectionEngine();
        int total=0,exact=0,untouched=0,controls=0,kept=0;
        foreach(var line in File.ReadLines(path))
        {
            var parts=line.Split('|');
            string before=parts[1],expected=parts[2];
            var result=SmartReview.Render(before,SmartReview.Collect(engine,before));
            if(expected==""){controls++;if(before==result)kept++;else Console.WriteLine($"Control {before} -> {result}");continue;}
            total++;
            if(result==expected)exact++;
            if(result==before)untouched++;
        }
        Console.WriteLine($"Select all: exact={exact}/{total}, unchanged={untouched}, controls={kept}/{controls}");
    }

    internal static void Screens(Action<string,bool> check,string? folder=null)
    {
        var previous=Loc.Language;
        try
        {
            foreach(var lang in new[]{"ru","en"})
            {
                Loc.SetLanguage(lang);
                string text=lang=="ru" ? "ghbdtn,как дела? Я думаю что севодня успею." :
                    "I has a plan. Let's meet at teh office,can you join?";
                var items=SmartReview.Collect(new CorrectionEngine(),text);
                var panel=new MessagePanel(text,items,true);
                void Shot(string name,MessagePanel view)
                {
                    view.Measure(new W.Size(view.Width,view.Height));
                    view.Arrange(new W.Rect(0,0,view.Width,view.Height));
                    view.UpdateLayout();
                    if(folder==null) return;
                    Directory.CreateDirectory(folder);
                    var bitmap=new B.RenderTargetBitmap((int)view.Width,(int)view.Height,96,96,
                        System.Windows.Media.PixelFormats.Pbgra32);
                    bitmap.Render(view);
                    var png=new B.PngBitmapEncoder();
                    png.Frames.Add(B.BitmapFrame.Create(bitmap));
                    using var file=File.Create(Path.Combine(folder,lang+"-"+name+".png"));
                    png.Save(file);
                }
                Shot("review",panel);
                check(lang+" new panel uses the complete source",panel.Rows.Children.Count>=2 &&
                    panel.Preview!=text && panel.Apply.IsEnabled && panel.Apply.ActualWidth>45);
                var cb=(C.CheckBox)panel.Rows.Children[0];
                cb.IsChecked=false;
                cb.RaiseEvent(new W.RoutedEventArgs(C.CheckBox.ClickEvent));
                check(lang+" individual approval",panel.Preview==SmartReview.Render(text,items.Skip(1)));
                panel.ToggleAll.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
                check(lang+" all restored",panel.Preview==SmartReview.Render(text,items));
                panel.ToggleAll.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
                check(lang+" no selection no write",panel.Preview==text && !panel.Apply.IsEnabled);
                var blank=new MessagePanel("OK",[],false);
                Shot("empty",blank);
                check(lang+" empty footer inside surface",
                    blank.Apply.TranslatePoint(new W.Point(0,blank.Apply.ActualHeight),blank).Y<=blank.Height);
                check(lang+" close empty preview",blank.Apply.IsEnabled && blank.ToggleAll.Visibility==W.Visibility.Collapsed);
                var copy=new MessagePanel(text,items,false);
                Shot("copy",copy);
                check(lang+" copy only action",copy.Apply.Content.ToString()==Loc.T("SmartCopy"));
            }
        }
        finally { Loc.SetLanguage(previous); }
    }
}
