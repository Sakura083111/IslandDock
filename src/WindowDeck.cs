using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

// DWM owns the shared surfaces. No screenshots or window titles are written to disk.
sealed class WindowDeck : Window {
    [StructLayout(LayoutKind.Sequential)] struct Box {public int l,t,r,b;}
    [StructLayout(LayoutKind.Sequential)] struct SizePx {public int x,y;}
    [StructLayout(LayoutKind.Sequential)] struct Props {
        public int flags;public Box dest,source;public byte alpha;public int visible,client;
    }
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest,IntPtr source,out IntPtr thumb);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb,ref Props p);
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb,out SizePx size);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
    sealed class Card {
        internal Border border;
        internal Grid face;
        internal AppWindow app;
        internal IntPtr thumb;
    }
    readonly List<Card> cards=new List<Card>();
    readonly Canvas canvas=new Canvas();
    readonly bool rail;
    readonly Action<AppWindow,bool> pick;
    readonly Func<AppWindow,ImageSource> icon;
    readonly List<AppWindow> items=new List<AppWindow>();
    readonly TextBlock counter=Text("",12);
    int selected,columns,page,capacity;
    bool ready;
    IntPtr hwnd;
    static TextBlock Text(string s,double size){
        return new TextBlock{Text=s,FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),FontSize=size,
            Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    public WindowDeck(bool side,Action<AppWindow,bool> choose,Func<AppWindow,ImageSource> image){
        rail=side;pick=choose;icon=image;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.Manual;
        ShowInTaskbar=false;Topmost=true;ShowActivated=!rail;UseLayoutRounding=true;
        Title=rail?"浮岛 · 台前调度":"浮岛 · 调度中心";
        Background=Art.G("FF253348","FF121822",58);
        Content=canvas;canvas.Background=Brushes.Transparent;
        SourceInitialized+=delegate{
            hwnd=rail?Glass.Handle(this):new WindowInteropHelper(this).Handle;
            if(!SystemParameters.HighContrast&&Glass.Apply(hwnd,0x97352518)){
                HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor=Colors.Transparent;
                Background=Art.G("88172942","B5121825",56);
            }
        };
        Closing+=delegate{ready=false;};
        Loaded+=delegate{ready=true;Sync();};
        Closed+=delegate{ready=false;Release();};
        MouseWheel+=(s,e)=>{Turn(e.Delta>0?-1:1);e.Handled=true;};
        if(!rail){
            PreviewKeyDown+=Navigate;
            Deactivated+=delegate{if(ready&&IsVisible)Close();};
            canvas.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==canvas)Close();};
        }
    }
    void Release(){
        foreach(var c in cards)if(c.thumb!=IntPtr.Zero)DwmUnregisterThumbnail(c.thumb);
        cards.Clear();
    }
    public void Present(List<AppWindow> list){
        items.Clear();items.AddRange(list);page=selected=0;RenderPage();
    }
    void Turn(int direction){
        int next=page+direction;
        if(next<0||next*capacity>=items.Count)return;
        page=next;selected=0;RenderPage();
    }
    void Navigate(object sender,KeyEventArgs e){
        switch(e.Key){
            case Key.Escape:Close();return;
            case Key.PageDown:Turn(1);return;
            case Key.PageUp:Turn(-1);return;
            case Key.Enter:if(cards.Count>0)Choose(cards[selected]);return;
            case Key.Tab: selected+=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?-1:1;break;
            case Key.Left:selected--;break;
            case Key.Right:selected++;break;
            case Key.Up:selected-=columns;break;
            case Key.Down:selected+=columns;break;
            default:return;
        }
        if(cards.Count>0){selected=(selected+cards.Count)%cards.Count;Highlight();}
        e.Handled=true;
    }
    void Choose(Card c){
        bool add=(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
        if(!rail)Close();
        if(c.app.Valid())pick(c.app,add);
    }
    void Highlight(){
        for(int i=0;i<cards.Count;i++)
            cards[i].border.BorderBrush=i==selected?Art.B("FF7CCAFF"):Art.B("4AFFFFFF");
    }
    void Place(UIElement v,double x,double y){
        canvas.Children.Add(v);Canvas.SetLeft(v,x);Canvas.SetTop(v,y);
    }
    void RenderPage(){
        Release();canvas.Children.Clear();
        var a=SystemParameters.WorkArea;
        capacity=rail?Math.Max(1,Math.Min(5,(int)((a.Height-58)/112))):
            Math.Max(1,Math.Min(24,(int)(a.Width/225)*Math.Max(1,(int)((a.Height-120)/155))));
        page=Math.Min(page,Math.Max(0,items.Count-1)/capacity);
        int count=Math.Min(capacity,items.Count-page*capacity);
        columns=rail?1:Math.Max(1,Math.Min(count,(int)Math.Ceiling(Math.Sqrt(Math.Max(1,count)*a.Width/a.Height*.59))));
        int rows=Math.Max(1,(count+columns-1)/columns);
        Width=rail?146:a.Width;Height=rail?Math.Min(a.Height,rows*112+49):a.Height;
        Left=a.Left+(rail?9:0);Top=a.Top+(a.Height-Height)*.5;
        double top=rail?35:80;
        double w=rail?130:Math.Min(690,(Width-60)/columns);
        double h=rail?112:Math.Max(70,Math.Min(480,(Height-top-40)/rows));
        double y=top+(Height-top-(rail?14:40)-h*rows)*.5;
        var title=Text(rail?"台前调度":"调度中心",rail?12:23);
        title.FontWeight=FontWeights.SemiBold;
        Place(title,rail?15:38,rail?10:26);
        int pages=Math.Max(1,(items.Count+capacity-1)/capacity);
        counter.Text=pages>1?(page+1)+" / "+pages:items.Count+" 个";
        counter.Opacity=.75;Place(counter,Width-(rail?51:84),rail?10:36);
        if(!rail){
            var help=Text("方向键选择     回车打开     滚轮翻页     Esc 退出",13);
            help.Opacity=.8;Place(help,Math.Max(170,Width*.5-142),35);
            if(count==0)Place(Text("当前桌面没有可切换的窗口",17),Width*.5-100,Height*.5);
        }
        for(int i=0;i<count;i++){
            int row=i/columns,n=Math.Min(columns,count-row*columns);
            var app=items[page*capacity+i];
            var c=new Card{app=app};
            int index=i;
            var content=new DockPanel{Margin=new Thickness(rail?4:10)};
            var foot=new DockPanel{Height=rail?23:34};
            DockPanel.SetDock(foot,System.Windows.Controls.Dock.Bottom);content.Children.Add(foot);
            var image=icon(app);
            foot.Children.Add(new Image{Source=image,Width=rail?17:23,Height=rail?17:23,Margin=new Thickness(2,0,6,0)});
            var label=Text(rail?WindowList.Name(app):(app.minimized?"已最小化  ·  ":"")+app.title,rail?11.5:13);
            foot.Children.Add(label);
            c.face=new Grid{Margin=new Thickness(2,2,2,4),Background=Art.G("FF303E55","FF1B2332",35)};
            c.face.Children.Add(new Image{Source=image,MaxHeight=rail?38:68,MaxWidth=68});
            content.Children.Add(c.face);
            c.border=new Border{Width=w-(rail?0:14),Height=h-9,CornerRadius=new CornerRadius(rail?12:16),
                BorderThickness=new Thickness(2),Child=content,Background=Art.G("31FFFFFF","12FFFFFF",70),
                Cursor=Cursors.Hand,ToolTip=app.title+(rail?"\nShift + 单击加入当前组，滚轮翻页":"")};
            System.Windows.Automation.AutomationProperties.SetName(c.border,app.title);
            c.border.MouseEnter+=delegate{selected=index;Highlight();};
            c.border.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;c.border.CaptureMouse();};
            c.border.MouseLeftButtonUp+=(s,e)=>{
                e.Handled=true;if(!c.border.IsMouseCaptured)return;
                c.border.ReleaseMouseCapture();
                if(c.border.IsMouseOver)Choose(c);
            };
            cards.Add(c);
            Place(c.border,(Width-w*n)*.5+(i%columns)*w+(rail?0:7),y+row*h);
        }
        Highlight();if(ready)Sync();
    }
    void Sync(){
        if(!ready)return;
        UpdateLayout();
        if(rail)Glass.Round(hwnd,Width,Height,20);
        var scale=VisualTreeHelper.GetDpi(this);
        foreach(var c in cards){
            if(!c.app.Valid())continue;
            if(c.thumb==IntPtr.Zero&&DwmRegisterThumbnail(hwnd,c.app.hwnd,out c.thumb)!=0)continue;
            SizePx size;
            if(DwmQueryThumbnailSourceSize(c.thumb,out size)!=0||size.x<=0||size.y<=0)continue;
            Point pt=c.face.TranslatePoint(new Point(),this);
            double w=c.face.ActualWidth*scale.DpiScaleX,h=c.face.ActualHeight*scale.DpiScaleY;
            double factor=Math.Min(w/size.x,h/size.y);
            int dx=(int)Math.Round(size.x*factor),dy=(int)Math.Round(size.y*factor);
            int x=(int)Math.Round(pt.X*scale.DpiScaleX+(w-dx)*.5),y=(int)Math.Round(pt.Y*scale.DpiScaleY+(h-dy)*.5);
            var prop=new Props{flags=13,visible=1,alpha=255,dest=new Box{l=x,t=y,r=x+dx,b=y+dy}};
            DwmUpdateThumbnailProperties(c.thumb,ref prop);
        }
    }
}