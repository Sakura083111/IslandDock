using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Input;
using System.Threading.Tasks;
using System.IO;

partial class IslandMenu{
    Border pod=new Border(), orb=new Border();
    StackPanel pulse=Row();
    TextBlock sourceLink=Label("",12.5,true);
    TextBlock mini=Label("",12,true),song=Label("",16,true),author=Label("",12.5),key=Label("",20);
    Popup details=new Popup{StaysOpen=true,Placement=PlacementMode.Bottom,AllowsTransparency=true,PopupAnimation=PopupAnimation.Fade,VerticalOffset=3};
    Player player=new Player();
    DispatcherTimer live=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(520)};
    DateTime until,readAgain,notice;
    bool querying,pinned,playingBefore,closingPod;
    string oldTitle="",flash="";double goal;
    Border flashTrack=new Border(),flashValue=new Border();
    Border progress=new Border(),rail=new Border();
    static string noIsland=Path.Combine(Shell.root,"no-island");
    bool ActivePod(){return pod.Visibility==Visibility.Visible&&!closed&&!lowered;}
    void SetPod(){
        bool enabled=!File.Exists(noIsland)&&Width>890;
        pod.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
        if(!enabled){CollapsePod();live.Stop();}else if(IsLoaded)live.Start();
    }
    void MakePod(DockPanel line){
        var overlay=new Grid();
        root.Child=overlay;overlay.Children.Add(line);overlay.Children.Add(pod);
        pod.Background=Art.B("FC030306");pod.HorizontalAlignment=HorizontalAlignment.Center;pod.VerticalAlignment=VerticalAlignment.Center;
        pod.Width=111;pod.Height=26;pod.CornerRadius=new CornerRadius(15);pod.ClipToBounds=true;
        pod.BorderBrush=Art.G("33000000","47FFFFFF");pod.BorderThickness=new Thickness(.65);
        var panel=new Grid{Margin=new Thickness(10,0,10,0)};
        pod.Child=panel;
        orb.Width=14;orb.Height=14;orb.CornerRadius=new CornerRadius(9);
        orb.HorizontalAlignment=HorizontalAlignment.Left;
        orb.Background=new RadialGradientBrush{GradientOrigin=new Point(.3,.2),Center=new Point(.48,.35),RadiusX=.68,RadiusY=.65,GradientStops={
            new GradientStop(Art.Col("B0F9FE"),0),new GradientStop(Art.Col("5476ED"),.28),new GradientStop(Art.Col("13204D"),.58),new GradientStop(Art.Col("040711"),.79),new GradientStop(Art.Col("9162DB"),1)}};
        panel.Children.Add(orb);
        flashTrack.Width=66;flashTrack.Height=4;flashTrack.CornerRadius=new CornerRadius(2);flashTrack.Background=Art.B("43FFFFFF");
        flashTrack.HorizontalAlignment=HorizontalAlignment.Right;flashTrack.Visibility=Visibility.Collapsed;
        flashValue.Background=Brushes.White;flashValue.CornerRadius=new CornerRadius(2);flashValue.HorizontalAlignment=HorizontalAlignment.Left;
        flashTrack.Child=flashValue;panel.Children.Add(flashTrack);
        mini.Margin=new Thickness(23,0,24,0);panel.Children.Add(mini);
        pulse.HorizontalAlignment=HorizontalAlignment.Right;panel.Children.Add(pulse);
        for(int i=0;i<5;i++){
            var b=new Border{Width=2.1,Height=3,Margin=new Thickness(1,0,1,0),CornerRadius=new CornerRadius(1.3),Background=Art.G("64DBFF","B591FF")};
            pulse.Children.Add(b);
        }
        pod.MouseLeftButtonUp+=(s,e)=>{
            e.Handled=true;
            if(details.IsOpen){CollapsePod();return;}
            if(popup.IsOpen)popup.IsOpen=false;
            pinned=true;notice=DateTime.MinValue;Expand();
        };
        pod.MouseEnter+=delegate{if(!pinned&&!details.IsOpen)StretchPod(goal+10);};
        pod.MouseLeave+=delegate{StretchPod(goal);};
        details.PlacementTarget=pod;
        details.Opened+=delegate{
            if(details.Child!=null){
                ((FrameworkElement)details.Child).RenderTransformOrigin=new Point(.5,0);
                var z=new ScaleTransform(1,1);
                details.Child.RenderTransform=z;
                var a=new DoubleAnimation(.88,1,TimeSpan.FromMilliseconds(195)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
                z.BeginAnimation(ScaleTransform.ScaleYProperty,a);z.BeginAnimation(ScaleTransform.ScaleXProperty,a);
            }
        };
        var box=new Border{Width=342,Background=Art.B("FA07080C"),BorderThickness=new Thickness(1),BorderBrush=Art.G("55FFFFFF","20FFFFFF"),CornerRadius=new CornerRadius(24),Padding=new Thickness(20,14,20,13)};
        var stack=new StackPanel();box.Child=stack;details.Child=box;
        var close=Label("×",19);close.HorizontalAlignment=HorizontalAlignment.Right;close.Cursor=Cursors.Hand;
        close.MouseLeftButtonUp+=delegate{CollapsePod();};
        var track=new Grid();track.Children.Add(song);song.Margin=new Thickness(0,0,25,0);track.Children.Add(close);stack.Children.Add(track);
        sourceLink.Foreground=Art.B("96C8FF");
        sourceLink.Margin=new Thickness(0,0,0,10);
        foreach(var link in new[]{song,author,sourceLink}){
            link.Cursor=Cursors.Hand;
            link.MouseLeftButtonUp+=(sender,e)=>{e.Handled=true;OpenMediaSource();};
        }
        author.Foreground=Art.B("ACAEB9");author.Margin=new Thickness(0,3,0,5);stack.Children.Add(author);stack.Children.Add(sourceLink);
        rail.Height=4;rail.Background=Art.B("FF393943");rail.CornerRadius=new CornerRadius(2);
        progress.Background=Art.G("89E7FF","BAA1FF",0);progress.HorizontalAlignment=HorizontalAlignment.Left;progress.CornerRadius=new CornerRadius(2);rail.Child=progress;AddSeekBar(stack);
        var buttons=Row();buttons.HorizontalAlignment=HorizontalAlignment.Center;buttons.Margin=new Thickness(0,8,0,0);
        for(int i=-1;i<=1;i++){
            int action=i;
            var glyph=i==0?key:Label(i<0?"\uE892":"\uE893",17);
            glyph.FontFamily=new FontFamily("Segoe Fluent Icons");glyph.HorizontalAlignment=HorizontalAlignment.Center;
            var b=new Border{Width=62,Height=34,Child=glyph,Background=Brushes.Transparent,CornerRadius=new CornerRadius(15),Cursor=Cursors.Hand,ToolTip=i<0?"上一首":i>0?"下一首":"播放 / 暂停"};
            b.MouseEnter+=delegate{b.Background=Art.B("26FFFFFF");};b.MouseLeave+=delegate{b.Background=Brushes.Transparent;};
            b.MouseLeftButtonUp+=async delegate{
                if(!player.available){OpenMediaSource();return;}
                if(!await player.Control(action))Flash("播放器暂不支持此操作");
                readAgain=DateTime.MinValue;
            };buttons.Children.Add(b);
        }
        stack.Children.Add(buttons);AddCountdown(stack);
        WidthChangedHook();
        live.Tick+=async delegate{
            TickCountdown();
            if(closed||lowered){CollapsePod();return;}
            if(details.IsOpen&&!pinned&&DateTime.UtcNow>until&&!box.IsMouseOver&&!pod.IsMouseOver)CollapsePod();
            if(DateTime.UtcNow>notice&&flash!=""){flash="";UpdatePod();}
            if(querying||DateTime.UtcNow<readAgain)return;
            querying=true;
            try{
                var task=player.Refresh();
                if(await Task.WhenAny(task,Task.Delay(4000))!=task){player=new Player();return;}
                await task;
                if(!ActivePod())return;
                bool changed=player.playing&&(!playingBefore||oldTitle!=player.title);
                if(playingBefore!=player.playing)Wave(player.playing);
                playingBefore=player.playing;oldTitle=player.title;
                if(changed)Expand();else UpdatePod();
            }catch{}finally{querying=false;readAgain=DateTime.UtcNow.AddMilliseconds(850);}
        };
        SetPod();UpdatePod();
        Loaded+=delegate{SetPod();};
        SizeChanged+=delegate{SetPod();};
        Closing+=delegate{closingPod=true;live.Stop();details.IsOpen=false;};
        popup.Opened+=delegate{CollapsePod();};
    }
    void WidthChangedHook(){
        pod.SizeChanged+=delegate{details.HorizontalOffset=(pod.ActualWidth-342)/2;};
    }
    void Wave(bool run){
        int i=0;
        foreach(Border b in pulse.Children){
            var a=new DoubleAnimation(3,9+(i*5)%8,TimeSpan.FromMilliseconds(250+(i*119)%239)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever};
            Timeline.SetDesiredFrameRate(a,12);
            b.BeginAnimation(FrameworkElement.HeightProperty,run?a:null);i++;
        }
    }
    void StretchPod(double to){
        var a=new DoubleAnimation(pod.ActualWidth>0?pod.ActualWidth:111,to,TimeSpan.FromMilliseconds(270)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
        pod.BeginAnimation(FrameworkElement.WidthProperty,a);
    }
    void UpdatePod(){
        if(closingPod)return;
        bool msg=DateTime.UtcNow<notice;
        mini.Text=msg?flash:TimerCaption!=""?TimerCaption:player.playing?(player.title.Length>0?player.title:"正在播放"):"";
        bool level=msg&&(flash.StartsWith("音量")||flash=="已静音");
        pulse.Visibility=level?Visibility.Collapsed:Visibility.Visible;
        flashTrack.Visibility=level?Visibility.Visible:Visibility.Collapsed;
        mini.Margin=new Thickness(23,0,level?72:24,0);
        double target=level?190:msg?Math.Min(306,112+flash.Length*12):details.IsOpen?248:TimerCaption!=""?168:player.playing?197:111;
        if(goal!=target){goal=target;StretchPod(target);}
        if(!details.IsOpen)return;
        song.Text=!player.available?"暂无正在播放的媒体":player.title==""?"系统媒体":player.title;
        sourceLink.Text="打开 "+(player.available?MediaSource.Name(player.source):Dock.actions[4]!=null?"QQ 音乐":"所有应用")+"  ↗";
        song.ToolTip=author.ToolTip=sourceLink.Text;
        author.Text=!player.available?"可从这里启动播放器":(player.artist!=""?player.artist+"  ·  ":"")+(player.playing?"正在播放":"已暂停");
        key.Text=player.playing?"\uE769":"\uE768";
        PaintSeekBar();
    }
    void OpenMediaSource(){
        string id=player.available?player.source:"qqmusic";
        CollapsePod();
        if(!MediaSource.Open(id)){
            if(!player.available)Shell.Open(Dock.actions[1]);else Flash("未找到对应播放窗口");
        }
    }
    void Expand(){
        if(!ActivePod()||closingPod||popup.IsOpen)return;
        until=DateTime.UtcNow.AddSeconds(pinned?14:3.8);
        details.HorizontalOffset=(pod.ActualWidth-342)/2;
        details.IsOpen=true;UpdatePod();
    }
    void CollapsePod(){pinned=false;details.IsOpen=false;UpdatePod();}
    void Flash(string value){
        if(!ActivePod()||closingPod)return;
        flash=value;notice=DateTime.UtcNow.AddSeconds(2.35);UpdatePod();
    }
}
