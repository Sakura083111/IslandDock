using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Globalization;

partial class IslandMenu : Window{
    const double barHeight=32;
    Action disable;
    DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(850)};
    Border root=new Border();
    StackPanel left=Row(),right=Row();
    Image battery=StatusIcon("power",27),wifi=StatusIcon("wifi",21),speaker=StatusIcon("sound",20);
    TextBlock percent=Label("",13),date=Label("",14),time=Label("",14,true);
    Popup popup=new Popup{StaysOpen=true,AllowsTransparency=true,Placement=PlacementMode.Bottom,VerticalOffset=5,PopupAnimation=PopupAnimation.Fade};
    Border current,windowButton;
    StackPanel body;
    int seq=0,lastPower=-100,lastNet=-100,lastSound=-100;
    bool pending=false;
    static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
    static TextBlock Label(string s,double size=13.6,bool bold=false){
        return new TextBlock{Text=s,Foreground=Brushes.White,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    static Image StatusIcon(string kind,double width){return new Image{Width=width,Height=22,Source=Status.Glyph(kind,0),VerticalAlignment=VerticalAlignment.Center};}
    Border Item(StackPanel p,UIElement content,Action action,double margin=9){
        var b=new Border{CornerRadius=new CornerRadius(6),Padding=new Thickness(margin,0,margin,0),Height=barHeight-3,Background=Brushes.Transparent,Child=content};
        b.MouseEnter+=delegate{b.Background=Art.B("36FFFFFF");};
        b.MouseLeave+=delegate{if(current!=b)b.Background=Brushes.Transparent;};
        b.MouseLeftButtonUp+=(s,e)=>{
            e.Handled=true;
            bool same=popup.IsOpen&&current==b;
            if(popup.IsOpen)popup.IsOpen=false;
            if(same)return;
            current=b;action();
            if(!popup.IsOpen)current=null;
        };
        p.Children.Add(b);return b;
    }
    static void Settings(string s){Shell.Open("ms-settings:"+s);}
    readonly Dock dock;
    public IslandMenu(Action off,bool preview=false,Dock owner=null){
        dock=owner;
        disable=off;
        Title="浮岛菜单栏";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        ShowInTaskbar=false;ShowActivated=false;AllowsTransparency=true;Background=Brushes.Transparent;
        WindowStartupLocation=WindowStartupLocation.Manual;Left=0;Top=0;Height=barHeight;
        Width=preview?1280:SystemParameters.PrimaryScreenWidth;UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        Content=root;root.Background=Art.G("55363A4C","67101220");root.BorderBrush=Art.B("55FFFFFF");root.BorderThickness=new Thickness(0,0,0,.7);
        var line=new DockPanel{LastChildFill=false,Margin=new Thickness(12,0,12,0)};
        root.Child=line;DockPanel.SetDock(right,System.Windows.Controls.Dock.Right);line.Children.Add(right);line.Children.Add(left);
        var mark=Row();mark.Children.Add(StatusIcon("island",20));
        Item(left,mark,Island).ToolTip="浮岛 · 设置与更新";
        activeName.MaxWidth=148;
        var activeButton=Item(left,activeName,ActiveMenu);
        var goButton=Item(left,Label("前往"),Go);
        var appsButton=Item(left,Label("应用"),Apps);
        windowButton=Item(left,Label("窗口"),WindowsList);
        var charge=Row();percent.Margin=new Thickness(0,0,5,0);
        charge.Children.Add(percent);charge.Children.Add(battery);
        Item(right,charge,()=>Settings("powersleep"),8);
        Item(right,wifi,()=>QuickPanel(1),8);
        System.Windows.Automation.AutomationProperties.SetName(wifi,"Wi-Fi 快捷选择");
        System.Windows.Automation.AutomationProperties.SetName(speaker,"音量快捷调节");
        var audioButton=Item(right,speaker,()=>QuickPanel(0),8);
        audioButton.PreviewMouseWheel+=RollVolume;
        audioButton.MouseRightButtonUp+=(s,e)=>{e.Handled=true;FlipMute();};
        Item(right,StatusIcon("control",21),Controls,8).ToolTip="控制中心";
        var clock=Row();clock.Children.Add(date);time.Margin=new Thickness(10,0,0,0);clock.Children.Add(time);
        Item(right,clock,CalendarMenu,9);
        popup.Closed+=delegate{ResetPanel();if(current!=null)current.Background=Brushes.Transparent;current=null;};
        SizeChanged+=delegate{
            date.Visibility=ActualWidth<690?Visibility.Collapsed:Visibility.Visible;
            activeName.MaxWidth=Math.Max(64,Math.Min(148,ActualWidth*.5-385));
            activeButton.Visibility=ActualWidth<730||ActualWidth>890&&ActualWidth<990?Visibility.Collapsed:Visibility.Visible;
            appsButton.Visibility=ActualWidth<620||ActualWidth>890&&ActualWidth<1090?Visibility.Collapsed:Visibility.Visible;
            goButton.Visibility=ActualWidth<560?Visibility.Collapsed:Visibility.Visible;
        };
        BuildControls(preview);
        Clock();Power();
        MakePod(line);
        WatchPanels();
        if(preview){Sensors(Status.Wifi(),Status.Sound());return;}
        SourceInitialized+=delegate{Attach();if(!Glass.Apply(handle,0x46322B24))root.Background=Art.G("C5252633","AD1A1C26");};
        Loaded+=delegate{CheckLevel();Scan();timer.Start();};
        Closing+=delegate{Detach();};
        timer.Tick+=delegate{
            Clock();
            if(target!=IntPtr.Zero&&dock!=null){
                string name=dock.AppLabel(target,targetPid);
                if(!String.IsNullOrWhiteSpace(name)&&name!=activeName.Text){activeName.Text=name;activeName.ToolTip=name;}
            }
            if(popup.IsOpen&&volumeTrack!=null&&!volumeTrack.IsMouseCaptureWithin)ReflectVolume(Status.Audio());
            Power();Scan(++seq%5==0);
            if(seq%12==0&&!registered)PositionBar();
        };
    }
    void Clock(){
        var now=DateTime.Now;
        string a=now.ToString("M月d日  ddd",CultureInfo.GetCultureInfo("zh-CN")),b=now.ToString("HH:mm");
        if(date.Text!=a)date.Text=a;
        if(time.Text!=b)time.Text=b;
    }
    void Power(){
        Status.Power p;
        if(!Status.GetSystemPowerStatus(out p)||p.percent>100){
            percent.Text="";battery.Visibility=Visibility.Collapsed;lastPower=-1;return;
        }
        bool plug=p.AC==1;
        int key=p.percent+(plug?200:0);
        if(lastPower==key)return;
        if(lastPower>=0&&(lastPower>=200)!=plug)Flash((plug?"已接电源   ":"使用电池   ")+p.percent+"%");
        lastPower=key;
        battery.Visibility=Visibility.Visible;
        percent.Text=p.percent+"%";battery.Source=Status.Glyph("power",p.percent,plug);
        ((StackPanel)battery.Parent).ToolTip=(plug?(p.percent==100?"已充满 · 已接电源":(p.flags&8)!=0?"正在充电":"已接电源"):"使用电池")+"  "+percent.Text;
    }
    async void Scan(bool network=true){
        if(pending||closed)return;pending=true;
        try{
            var pair=await Task.Run(()=>new[]{network?Status.Wifi():lastNet,Status.Sound()});
            if(!closed)Sensors(pair[0],pair[1]);
        }finally{pending=false;}
    }
    void Sensors(int net,int vol){
        if(net!=lastNet){
            lastNet=net;wifi.Source=Status.Glyph("wifi",net);
            wifi.ToolTip=net==-1?"Wi-Fi 未连接":net==-2?"Wi-Fi 已连接":"Wi-Fi 信号  "+net+"%";
        }
        if(vol!=lastSound){
            if(vol>=0&&lastSound>=0){flashValue.Width=vol*.66;Flash(vol==0?"已静音":"音量    "+vol+"%");}
            lastSound=vol;speaker.Source=Status.Glyph("sound",vol);
            speaker.ToolTip=vol<0?"声音设置":vol==0?"静音":"音量  "+vol+"%";
        }
    }
    void Begin(double width=230,bool liquid=false){
        ResetPanel();
        body=new StackPanel{Width=width};
        popup.PlacementTarget=current;
        popup.HorizontalOffset=current.TranslatePoint(new Point(0,0),root).X>ActualWidth/2?current.ActualWidth-width-14:0;
        if(liquid)popup.Child=new GlassSurface(19){Child=body,Padding=new Thickness(7),Background=Art.G("F0414857","F31B202D",66)};
        else popup.Child=new Border{Child=body,Padding=new Thickness(5),Background=Art.B("FA272932"),CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),BorderBrush=Art.B("60FFFFFF")};
        popup.Child.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)popup.IsOpen=false;};
    }
    void End(){
        popup.IsOpen=true;
        if(current!=null)current.Background=Art.B("40FFFFFF");
    }
    void Link(string title,Action action){
        var label=Label(title,13.4);
        var b=new Border{CornerRadius=new CornerRadius(6),Height=31,Padding=new Thickness(11,0,11,0),Child=label,Background=Brushes.Transparent};
        b.MouseEnter+=delegate{b.Background=Art.B("2879EB");};b.MouseLeave+=delegate{b.Background=Brushes.Transparent;};
        b.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;popup.IsOpen=false;action();};
        body.Children.Add(b);
    }
    void Rule(){body.Children.Add(new Border{Height=1,Margin=new Thickness(9,4,9,4),Background=Art.B("30FFFFFF")});}
    void Island(){
        Begin();if(dock!=null)Link(dock.UpdateLabel,dock.Updates);
        Link("关于这台电脑",()=>Settings("about"));Link("系统设置…",()=>Settings(""));Rule();
        Link(File.Exists(noIsland)?"开启灵动岛":"关闭灵动岛",()=>{if(File.Exists(noIsland))File.Delete(noIsland);else File.WriteAllText(noIsland,"1");SetPod();});
        Rule();
        for(int i=0;i<4;i++){int k=i;Link((Cards.On(i)?"✓   ":"      ")+Cards.names[i],()=>Cards.Toggle(k));}
        Link("恢复小组件布局",Cards.Reset);Rule();
        Link(Shell.Visible()==true?"隐藏桌面图标":"显示桌面图标",()=>Shell.Icons(Shell.Visible()!=true));
        Link(Shell.HideBar?"恢复 Windows 任务栏":"隐藏 Windows 任务栏",()=>Shell.SetBar(Shell.HideBar));
        Link((lightsOn?"✓   ":"      ")+"应用红黄绿按钮",ToggleControls);
        Link("隐藏顶部菜单栏",()=>Dispatcher.BeginInvoke(disable));End();
    }
    void Go(){
        Begin(200);if(dock!=null)Link("访达",dock.OpenFinder);
        Link("此电脑",()=>Shell.Open("shell:MyComputerFolder"));Link("桌面",()=>Shell.Open("shell:Desktop"));Link("下载",()=>Shell.Open("shell:Downloads"));
        Link("文档",()=>Shell.Open("shell:Personal"));Link("图片",()=>Shell.Open("shell:My Pictures"));Link("视频",()=>Shell.Open("shell:My Video"));
        Rule();Link("回收站",()=>Shell.Open("shell:RecycleBinFolder"));End();
    }
    void Apps(){
        Begin(214);
        if(dock!=null){
            var container=body;
            var appsList=new StackPanel();
            var scroll=new ScrollViewer{Content=appsList,MaxHeight=Math.Min(480,SystemParameters.WorkArea.Height-150),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            container.Children.Add(scroll);
            body=appsList;
            dock.AddPinnedLinks(Link);
            body=container;
        }
        Rule();
        if(dock!=null)Link("添加常驻应用…",dock.PickApps);
        Rule();if(dock!=null)Link("启动台",dock.OpenLaunchpad);Link("Windows 所有应用",()=>Shell.Open("shell:AppsFolder"));End();
    }
    void WindowsList(){
        Begin(350);DesktopActions();WindowCommands();
        var list=body;
        var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=Math.Max(100,Math.Min(480,SystemParameters.WorkArea.Height-405))};
        body=new StackPanel();scroll.Content=body;list.Children.Add(scroll);
        foreach(var w in Status.Windows()){IntPtr target=w.Key;Link(w.Value,()=>Status.Focus(target));}
        body=list;Rule();Link("任务管理器",()=>Shell.Open(Path.Combine(Environment.SystemDirectory,"Taskmgr.exe")));End();
    }
    int panelSerial;
    bool adjusting,connecting;
    Slider volumeTrack;
    Image volumeSymbol;
    Border muteControl;
    TextBlock volumeText;
    static Border Tile(UIElement child){
        return new Border{Child=child,CornerRadius=new CornerRadius(13),Background=Art.G("1FFFFFFF","10ECF5FF"),BorderBrush=Art.B("23FFFFFF"),BorderThickness=new Thickness(.7),Padding=new Thickness(12,10,12,11),Margin=new Thickness(3,3,3,5)};
    }
    static Border ActionTile(UIElement child,Action action){
        var b=new Border{Child=child,Background=Brushes.Transparent,CornerRadius=new CornerRadius(8),Padding=new Thickness(7,5,7,5),Cursor=Cursors.Hand};
        bool pressedHere=false;
        b.MouseLeftButtonDown+=(s,e)=>{pressedHere=true;e.Handled=true;};
        b.MouseEnter+=delegate{b.Background=Art.B("21FFFFFF");};
        b.MouseLeave+=delegate{pressedHere=false;b.Background=Brushes.Transparent;};
        b.MouseLeftButtonUp+=(s,e)=>{if(!pressedHere)return;pressedHere=false;e.Handled=true;action();};
        return b;
    }
    static DockPanel Pair(UIElement main,UIElement tail){
        var line=new DockPanel();
        DockPanel.SetDock(tail,System.Windows.Controls.Dock.Right);line.Children.Add(tail);line.Children.Add(main);return line;
    }
    static TextBlock Hint(string text){
        var t=Label(text,12);t.Foreground=Art.B("BCE9F1FF");return t;
    }
    static ControlTemplate soundSkin;
    static ControlTemplate SoundSkin(){
        if(soundSkin==null)soundSkin=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
<Grid Height='30' Background='Transparent'>
 <Border Height='7' Margin='6,0' CornerRadius='4' Background='#46FFFFFF'/>
 <Track x:Name='PART_Track' Orientation='Horizontal' Focusable='False'>
  <Track.DecreaseRepeatButton><RepeatButton IsTabStop='False' Focusable='False' Command='Slider.DecreaseLarge'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Height='7' Margin='6,0,-11,0' CornerRadius='4' Background='#FF53ACFF'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
  <Track.Thumb><Thumb Width='19' Height='19'><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Fill='White' Stroke='#45000000' StrokeThickness='.65'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
  <Track.IncreaseRepeatButton><RepeatButton IsTabStop='False' Focusable='False' Command='Slider.IncreaseLarge'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
 </Track>
</Grid>
</ControlTemplate>");
        return soundSkin;
    }
    void ResetPanel(){
        panelSerial++;volumeTrack=null;volumeSymbol=null;muteControl=null;volumeText=null;connecting=false;
    }
    void ReflectVolume(Status.Mixer mix){
        if(volumeTrack==null)return;
        adjusting=true;
        try{
            volumeTrack.IsEnabled=muteControl.IsEnabled=mix!=null;
            if(mix==null){volumeText.Text="无输出设备";return;}
            if(!volumeTrack.IsMouseCaptureWithin)volumeTrack.Value=mix.level;
            volumeText.Text=(mix.muted?"已静音   ":"")+mix.level+"%";
            muteControl.ToolTip=mix.muted?"取消静音":"静音";
            muteControl.Background=Art.B(mix.muted?"36FFFFFF":"FF2084EF");
            volumeSymbol.Source=Status.Glyph("sound",mix.muted?0:mix.level);
        }finally{adjusting=false;}
    }
    void SetAudio(int? level,bool? mute){
        var state=Status.Audio(level,mute);
        if(state==null){ReflectVolume(null);return;}
        int volume=state.muted?0:state.level;
        Sensors(lastNet,volume);
        ReflectVolume(state);
    }
    void FlipMute(){
        var a=Status.Audio();if(a!=null)SetAudio(null,!a.muted);
    }
    void RollVolume(object sender,MouseWheelEventArgs e){
        var a=Status.Audio();if(a==null||e.Delta==0)return;
        int step=e.Delta/120;if(step==0)step=Math.Sign(e.Delta);
        int next=Math.Max(0,Math.Min(100,a.level+step*2));
        SetAudio(next,a.muted&&step<0);e.Handled=true;
    }
    void SoundTile(){
        var stack=new StackPanel();
        volumeText=Hint("");
        stack.Children.Add(Pair(Label("声音",14,true),volumeText));
        volumeSymbol=StatusIcon("sound",18);
        muteControl=new Border{Child=volumeSymbol,Width=31,Height=31,CornerRadius=new CornerRadius(16),Background=Art.B("FF2084EF"),Cursor=Cursors.Hand};
        muteControl.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;FlipMute();};
        var row=new DockPanel{Margin=new Thickness(0,7,0,0)};
        volumeTrack=new Slider{Template=SoundSkin(),Minimum=0,Maximum=100,TickFrequency=1,SmallChange=1,LargeChange=5,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,Cursor=Cursors.Hand,Margin=new Thickness(10,0,0,0)};
        System.Windows.Automation.AutomationProperties.SetName(volumeTrack,"系统音量");
        volumeTrack.ValueChanged+=(s,e)=>{if(!adjusting&&s==volumeTrack&&popup.IsOpen)SetAudio((int)Math.Round(e.NewValue),false);};
        row.Children.Add(muteControl);row.Children.Add(volumeTrack);stack.Children.Add(row);
        stack.PreviewMouseWheel+=RollVolume;body.Children.Add(Tile(stack));ReflectVolume(Status.Audio());
    }
    void NetworkTile(bool combined){
        var card=new StackPanel();var heading=Row();
        var logo=StatusIcon("wifi",19);logo.Source=Status.Glyph("wifi",lastNet);
        heading.Children.Add(new Border{Background=Art.B("FF2084EF"),CornerRadius=new CornerRadius(16),Width=31,Height=31,Child=logo});
        var title=Label("Wi-Fi",14,true);title.Margin=new Thickness(9,0,0,0);heading.Children.Add(title);
        var message=Hint("正在读取…");message.Margin=new Thickness(0,7,0,4);
        var list=new StackPanel();
        var viewer=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=combined?144:252};
        int token=panelSerial;
        var reload=ActionTile(Hint("刷新"),()=>{if(!connecting)LoadWifi(token,message,list,null);});
        card.Children.Add(Pair(heading,reload));card.Children.Add(message);card.Children.Add(viewer);
        var link=Label("查看附近网络…",13,true);link.Foreground=Art.B("FF8BCCFF");
        var more=ActionTile(Pair(link,Hint("›")),()=>{popup.IsOpen=false;Shell.Open("ms-availablenetworks:");});
        more.ToolTip="在 Windows 选网面板中连接新网络";more.Margin=new Thickness(0,4,0,0);
        card.Children.Add(more);body.Children.Add(Tile(card));
        LoadWifi(token,message,list,null);
    }
    async void LoadWifi(int token,TextBlock message,StackPanel list,Status.SavedWifi chosen){
        int serial=++loadNumber;
        if(chosen!=null){
            connecting=true;list.IsEnabled=false;message.Text="正在连接 "+chosen.name+"…";
            bool sent=await Task.Run(()=>Status.Connect(chosen));
            bool linked=false;
            for(int i=0;sent&&i<10;i++){
                await Task.Delay(850);
                if(token!=panelSerial||serial!=loadNumber||closed)return;
                var currentState=await Task.Run(()=>Status.Networks());
                linked=currentState.entries.Exists(a=>a.adapter==chosen.adapter&&a.name==chosen.name&&a.active);
                if(linked)break;
            }
            if(token!=panelSerial||serial!=loadNumber||closed)return;
            connecting=false;list.IsEnabled=true;
            if(!linked){message.Text=sent?"尚未确认连接，请刷新或查看附近网络":"未能连接，请查看附近网络";return;}
        }
        var state=await Task.Run(()=>Status.Networks(true));
        if(closed||token!=panelSerial||serial!=loadNumber)return;
        list.Children.Clear();
        message.Text=!state.hasAdapter?"未检测到无线网卡":state.entries.Count==0?"暂无已保存的网络":
            state.filtered?"可用的已保存网络":"已保存的网络  ·  可能不在范围内";
        foreach(var network in state.entries){
            var n=network;
            string name=n.name.Replace('\r',' ').Replace('\n',' ');
            var nameText=Label(name,13.3,n.active);
            var status=Hint(n.active?"✓  已连接":"连接");status.Margin=new Thickness(8,0,0,0);
            if(n.active)status.Foreground=Art.B("FF83C8FF");
            var label=new DockPanel();
            if(n.signal>=0){
                var bars=StatusIcon("wifi",16);bars.Source=Status.Glyph("wifi",n.signal);bars.Margin=new Thickness(0,0,7,0);label.Children.Add(bars);
            }
            label.Children.Add(nameText);
            var pick=ActionTile(Pair(label,status),()=>{if(!connecting&&!n.active)LoadWifi(token,message,list,n);});
            pick.Height=35;pick.ToolTip=name;pick.Margin=new Thickness(0,1,0,0);
            if(n.active){pick.IsHitTestVisible=false;pick.Background=Art.B("353C98FF");}
            list.Children.Add(pick);
        }
    }
    int loadNumber;
    void QuickPanel(int mode){
        Begin(310,true);
        var glass=(GlassSurface)popup.Child;
        glass.MouseMove+=(s,e)=>glass.Reflect(e.GetPosition(glass));
        glass.MouseLeave+=delegate{glass.Reflect(new Point(-1,-1));};
        if(mode==2){
            var title=Label("控制中心",16,true);title.Margin=new Thickness(10,6,0,9);body.Children.Add(title);DesktopActions();
        }
        if(mode!=1)SoundTile();
        if(mode!=0)NetworkTile(mode==2);
        if(mode==0){
            var hint=Hint("在菜单栏喇叭上滚动调音量，右键静音");
            hint.Margin=new Thickness(11,4,0,6);body.Children.Add(hint);
        }else if(mode==2){
            Link("蓝牙与设备",()=>Settings("bluetooth"));Link("显示与亮度",()=>Settings("display"));
            Link("电源与电池    "+percent.Text,()=>Settings("powersleep"));Rule();Link("系统设置…",()=>Settings(""));
        }
        End();
    }
    void Controls(){QuickPanel(2);}

    void CalendarMenu(){
        ShowMonth(DateTime.Today);
    }
    void ShowMonth(DateTime now){
        Begin(280);
        var header=Row();
        var back=ActionTile(Label("‹",19,true),()=>ShowMonth(now.AddMonths(-1)));
        var forward=ActionTile(Label("›",19,true),()=>ShowMonth(now.AddMonths(1)));
        back.ToolTip="上个月";forward.ToolTip="下个月";
        var today=ActionTile(Label("今天",13,true),()=>ShowMonth(DateTime.Today));
        header.Children.Add(back);header.Children.Add(today);header.Children.Add(forward);
        var first=new DateTime(now.Year,now.Month,1);
        var title=Label(now.ToString("yyyy 年 M 月"),15,true);
        title.Margin=new Thickness(12,9,0,10);body.Children.Add(Pair(title,header));
        var grid=new UniformGrid{Columns=7,Margin=new Thickness(7,0,7,6)};
        foreach(char d in "一二三四五六日"){
            var l=Label(d.ToString(),12);l.HorizontalAlignment=HorizontalAlignment.Center;l.Opacity=.65;grid.Children.Add(l);
        }
        int offset=((int)first.DayOfWeek+6)%7;
        for(int i=0;i<42;i++){
            var day=first.AddDays(i-offset);var l=Label(day.Day.ToString(),13);l.HorizontalAlignment=HorizontalAlignment.Center;
            if(day.Month!=now.Month)l.Opacity=.32;
            grid.Children.Add(new Border{CornerRadius=new CornerRadius(14),Width=28,Height=28,Margin=new Thickness(0,1,0,1),Background=day==DateTime.Today?Art.B("FFFF514B"):Brushes.Transparent,Child=l});
        }
        body.Children.Add(grid);Rule();Link("日期和时间设置…",()=>Settings("dateandtime"));End();
    }
    public void Preview(string path){
        var size=new Size(Width,Height);
        root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
        var image=new RenderTargetBitmap((int)(Width*1.5),(int)(Height*1.5),144,144,PixelFormats.Pbgra32);
        image.Render(root);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using(var f=File.Create(path))png.Save(f);
    }
}
