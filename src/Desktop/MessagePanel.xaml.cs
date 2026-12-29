using System.Runtime.InteropServices;
using W=System.Windows;
using C=System.Windows.Controls;
using D=System.Windows.Documents;
using M=System.Windows.Media;
using K=System.Windows.Input;

namespace Untypo.Desktop;

internal partial class MessagePanel
{
    private readonly string source;
    private readonly List<ReviewItem> items;
    private readonly bool insert;
    private readonly List<C.CheckBox> choices=[];
    private W.Window? window;
    private string? approved;
    internal string Preview { get; private set; }="";
    internal IEnumerable<ReviewItem> Selected => items.Where((_,i)=>choices[i].IsChecked==true);

    internal MessagePanel(string text,List<ReviewItem> changes,bool native)
    {
        InitializeComponent();
        source=text;
        items=changes;
        insert=native;
        Apply.Content=Loc.T(insert?"SmartApply":"SmartCopy");
        Help.Text=Loc.T(insert?"SmartReady":"SmartCopyTip");
        foreach(var item in changes)
        {
            var e=item.Edit;
            static string Visible(string value)=>value.Length==0 ? Loc.T("SmartRemove") :
                string.IsNullOrWhiteSpace(value) ? Loc.T("SmartSpace") :
                value.Length>1 && value.Trim()!=value ? value.Replace(" ","·") : value;
            string title=Loc.T("SmartChange",Visible(e.Before),Visible(e.After));
            if(e.Before.Length==1 && e.After==e.Before+" ") title=Loc.T("SmartGap",e.Before);
            var grid=new C.Grid();
            grid.ColumnDefinitions.Add(new());
            grid.ColumnDefinitions.Add(new(){ Width=new W.GridLength(178) });
            var change=new C.TextBlock { Text=title,FontSize=15,TextTrimming=W.TextTrimming.CharacterEllipsis };
            var reason=new C.TextBlock { Text=item.Reason,FontSize=12,Foreground=(M.Brush)Resources["Quiet"],
                HorizontalAlignment=W.HorizontalAlignment.Right,VerticalAlignment=W.VerticalAlignment.Center,
                Margin=new W.Thickness(12,0,0,0),TextTrimming=W.TextTrimming.CharacterEllipsis };
            C.Grid.SetColumn(reason,1);
            grid.Children.Add(change);
            grid.Children.Add(reason);
            var cb=new C.CheckBox {Content=grid,IsChecked=true,ToolTip=title+Environment.NewLine+item.Reason};
            W.Automation.AutomationProperties.SetName(cb,title+" · "+item.Reason);
            cb.Click+=(_,_)=>Refresh();
            choices.Add(cb);
            Rows.Children.Add(cb);
        }
        Refresh();
    }

    private void Refresh()
    {
        var selected=Selected.ToList();
        int n=selected.Count;
        Count.Text=items.Count==0 ? Loc.T("SmartNone") : Loc.T("SmartCount",n,items.Count);
        ToggleAll.Visibility=items.Count==0 ? W.Visibility.Collapsed : W.Visibility.Visible;
        ToggleAll.Content=Loc.T(n==items.Count?"SmartClear":"SmartAll");
        Apply.IsEnabled=n>0;
        if(items.Count==0)
        {
            Height=232;
            StatusLine.Height=new W.GridLength(0);
            Help.Text=Loc.T("SmartNone");
            Count.Text="";
            Apply.Content=Loc.T("SmartClose");
            Apply.IsEnabled=true;
        }
        Preview=SmartReview.Render(source,selected);
        Result.Inlines.Clear();
        int offset=0;
        foreach(var item in selected)
        {
            var e=item.Edit;
            if(e.Start>offset) Result.Inlines.Add(new D.Run(source[offset..e.Start]));
            var run=new D.Run(e.After){FontWeight=W.FontWeights.SemiBold,TextDecorations=W.TextDecorations.Underline};
            Result.Inlines.Add(run);
            offset=e.Start+e.Before.Length;
        }
        if(offset<source.Length) Result.Inlines.Add(new D.Run(source[offset..]));
    }

    private void PickAll(object sender,W.RoutedEventArgs e)
    {
        bool select=choices.Any(b=>b.IsChecked!=true);
        foreach(var cb in choices) cb.IsChecked=select;
        Refresh();
    }
    private void Confirm(object sender,W.RoutedEventArgs e)
    {
        if(!Apply.IsEnabled || window==null) return;
        if(items.Count>0)
        {
            if(!insert && !Ui.Copy(Preview)) { Help.Text=Loc.T("CopyFailed");return; }
            approved=Preview;
        }
        window.Close();
    }
    private void Drag(object sender,K.MouseButtonEventArgs e)
    {
        if(e.LeftButton==K.MouseButtonState.Pressed && !e.Handled) window?.DragMove();
    }
    private void CloseReview(object sender,W.RoutedEventArgs e)=>window?.Close();
    private void KeysPressed(object sender,K.KeyEventArgs e)
    {
        if(e.Key==K.Key.Escape){e.Handled=true;window?.Close();}
        else if(e.Key==K.Key.Enter && K.Keyboard.Modifiers==K.ModifierKeys.Control)
        {e.Handled=true;Confirm(sender,e);}
    }
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int w,int h,uint flags);

    internal string? Open(Rectangle anchor)
    {
        if(anchor.IsEmpty) anchor=new Rectangle(System.Windows.Forms.Cursor.Position,new Size(1,1));
        var area=Screen.FromRectangle(anchor).WorkingArea;
        var popup=window=new W.Window {Title="untypo  /  "+Loc.T("SmartTitle"),WindowStyle=W.WindowStyle.None,
            AllowsTransparency=true,Background=M.Brushes.Transparent,ShowInTaskbar=false,
            ResizeMode=W.ResizeMode.NoResize,SizeToContent=W.SizeToContent.WidthAndHeight,Content=this};
        void Place()
        {
            double dpi=M.VisualTreeHelper.GetDpi(popup).DpiScaleX;
            double scale=Math.Min(1,Math.Min((area.Width-16)/(Width*dpi),(area.Height-16)/(Height*dpi)));
            if(Math.Abs(LayoutTransform.Value.M11-scale)>.001) LayoutTransform=new M.ScaleTransform(scale,scale);
            var size=new Size((int)Math.Ceiling(Width*dpi*scale),(int)Math.Ceiling(Height*dpi*scale));
            var pos=ExternalHint.Place(area,anchor,size);
            SetWindowPos(new W.Interop.WindowInteropHelper(popup).Handle,0,pos.X,pos.Y,0,0,0x15);
        }
        popup.SourceInitialized+=(_,_)=>Place();
        popup.Loaded+=(_,_)=>{
            Place();
            if(choices.Count>0) choices[0].Focus();else Apply.Focus();
            if(W.SystemParameters.ClientAreaAnimation)
            {
                Surface.Opacity=0;
                Motion.To(Surface,1,true,125);
            }
        };
        popup.ShowDialog();
        window=null;
        return approved;
    }
}
