using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Diagnostics;
using System.Threading;

partial class Dock : Window {
    internal static string[] labels={"访达","启动台","Google Chrome","微信","QQ 音乐","ChatGPT","Visual Studio Code","剪映专业版","Steam","下载","回收站"};
    internal static string[] actions=DiscoverApps();
    static string compactFile=Path.Combine(Shell.root,"compact"), shownFile=Path.Combine(Shell.root,"icons-shown");
    static string preview="";
    IslandMenu menuBar;
    Frost plateGlass;
    internal static string menuOff=Path.Combine(Shell.root,"hide-menu");
    void ToggleBar(){
        if(menuBar==null){
            if(File.Exists(menuOff))File.Delete(menuOff);
            menuBar=new IslandMenu(ToggleBar,false,this);
            menuBar.Show();
        }else{
            File.WriteAllText(menuOff,"1");
            menuBar.Finish();menuBar=null;
        }
    }
    IntPtr h;
    Canvas canvas=new Canvas();
    GlassSurface plate;
    Border tag,rule;
    TextBlock name;
    Image[] icons;
    Border[] dots;
    double[] centers;
    const int radius=26;
    int hover=-1;
    double step,icon,baseY=151;
    bool inMenu=false;
    bool? lastIcons=null;
    static EventWaitHandle stop;
    static string stopEvent="Local\\IslandDock.Desktop.Restore.20261227";
    static void Restore(){
        Shell.SetBar(true);
        if(!Shell.Icons(true)){MessageBox.Show("请在桌面空白处右键，选择“查看 → 显示桌面图标”。","浮岛 Dock");}
        if(File.Exists(Shell.startup))File.Delete(Shell.startup);
        if(File.Exists(shownFile))File.Delete(shownFile);
    }
    [STAThread] public static void Main(string[] args){
        try{
            if(args.Length==2&&args[0]=="/menu-preview"){
                preview=args[1];new Application();
                new IslandMenu(delegate{},true).Preview(preview);
                return;
            }
            if(args.Length==1 && (args[0]=="/showtaskbar"||args[0]=="/hidetaskbar")){
                Shell.SetBar(args[0]=="/showtaskbar");return;
            }
            if(args.Length==1 && args[0]=="/restore"){
                EventWaitHandle ev;
                if(EventWaitHandle.TryOpenExisting(stopEvent,out ev)){ev.Set();ev.Dispose();}
                else Restore();
                return;
            }
            if(args.Length==2 && (args[0]=="/preview" || args[0]=="/hover"))preview=args[1];
            bool fresh;
            using(var mutex=new Mutex(true,"Local\\IslandDock.Desktop.20261227"+(preview==""?"":".preview"),out fresh)){
                if(!fresh)return;
                var app=new Application();
                if(preview=="")stop=new EventWaitHandle(false,EventResetMode.AutoReset,stopEvent);
                var dock=new Dock();
                if(preview==""){
                    try{app.Run(dock);}
                    finally{Frost.Shutdown();if(Shell.HideBar)Shell.Taskbars(true);}
                }
                else{
                    var size=new Size(dock.Width,dock.Height);
                    dock.canvas.Measure(size);dock.canvas.Arrange(new Rect(size));dock.canvas.UpdateLayout();
                    if(args[0]=="/hover"){
                        int focus=dock.slots.FindIndex(s=>s.key=="chatgpt");
                        dock.Magnify(focus>=0?focus:dock.slots.Count/2);
                        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
                        timer.Tick+=delegate{
                            timer.Stop();
                            dock.canvas.UpdateLayout();dock.Save(preview);
                            dock.Magnify(-1);app.Shutdown();
                        };
                        timer.Start();app.Run();
                    }else dock.Save(preview);
                }
            }
        }catch(Exception e){
            File.WriteAllText(Path.Combine(Shell.root,"error.log"),e.ToString());
            if(preview=="")MessageBox.Show(e.Message,"浮岛 Dock");
            Environment.ExitCode=1;
        }
    }
    void Save(string file){
        var image=new RenderTargetBitmap((int)Math.Ceiling(Width*1.5),(int)Math.Ceiling(Height*1.5),144,144,PixelFormats.Pbgra32);
        image.Render(canvas);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using(var f=File.Create(file))png.Save(f);
    }
    void Place(){
        var area=SystemParameters.WorkArea;
        Left=Math.Round(area.Left+(area.Width-Width)/2);Top=(reserved&&bottomPx>0?bottomPx/System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleY:area.Bottom)-Height;
        if(plateGlass!=null){canvas.UpdateLayout();plateGlass.Bind(plate);}
    }
    void Sink(){
        if(pinned&&!behindFull){EnsureLevel(false);return;}
        if(raised){
            raised=false;
            Shell.SetWindowPos(h,(IntPtr)(-2),0,0,0,0,0x13);
            if(plateGlass!=null)plateGlass.Lower();
        }
        if(h!=IntPtr.Zero)Shell.SetWindowPos(h,(IntPtr)1,0,0,0,0,0x13);
        if(plateGlass!=null)plateGlass.Order();
    }
    Dock(){
        Title="浮岛 Dock";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        ShowInTaskbar=false;ShowActivated=false;AllowsTransparency=true;Background=Brushes.Transparent;
        WindowStartupLocation=WindowStartupLocation.Manual;
        UseLayoutRounding=true;Content=canvas;
        canvas.Background=null;InitializeSlots();Build();
        if(preview!="")return;
        StartInput();
        canvas.MouseMove+=(s,e)=>{if(plate!=null&&plate.IsLoaded)plate.Reflect(e.GetPosition(plate));};
        canvas.MouseLeave+=delegate{if(plate!=null)plate.Reflect(new Point(-1,-1));};
        LocationChanged+=delegate{if(!ending&&plateGlass!=null)plateGlass.Sync();};
        Closing+=(s,e)=>{if(Finder.Busy){e.Cancel=true;return;}if(launcher!=null)launcher.Close();Finder.Finish();ending=true;if(lift!=null)EndLift();FinishDesktops();StopUpdates();StopPin();StopGenie();StopTracking();edgeTimer.Stop();Cards.Stop();if(plateGlass!=null){plateGlass.Close();plateGlass=null;}if(menuBar!=null){menuBar.Finish();menuBar=null;}};
        SourceInitialized+=delegate{
            h=new WindowInteropHelper(this).Handle;
            Shell.SetWindowLong(h,-20,Shell.GetWindowLong(h,-20)|0x08000080);
            HwndSource.FromHwnd(h).AddHook(Hook);SetupDesktops();
        };
        Loaded+=delegate{
            if(Shell.HideBar)Shell.Taskbars(false);
            if(!File.Exists(menuOff))ToggleBar();
            plateGlass=new Frost(h);StartPin();
            Place();Sink();
            Cards.Start();
            lastIcons=Shell.Visible();
            if(lastIcons==true&&!File.Exists(shownFile)){Shell.Icons(false);lastIcons=Shell.Visible();}
            StartGenie();RefreshApps();edgeTimer.Start();StartUpdates();
            var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(780)};
            t.Tick+=delegate{
                if(!Finder.Busy&&stop.WaitOne(0)){t.Stop();Restore();Close();return;}
                if(Shell.HideBar)Shell.Taskbars(false);
                if(inMenu)return;
                if(Shell.IsIconic(h)||!Shell.IsWindowVisible(h)){Shell.ShowWindow(h,4);Sink();}
                if(plateGlass!=null)plateGlass.Order();
                bool? current=Shell.Visible();
                if(current!=null && current!=lastIcons){
                    if(lastIcons==null && current==true && !File.Exists(shownFile)){Shell.Icons(false);current=Shell.Visible();}
                    else Remember(current==true);
                    lastIcons=current;
                }
                RefreshApps();
            };t.Start();
        };
        canvas.MouseRightButtonUp+=(s,e)=>{
            if(inMenu||pressed>=0)return;
            int index=Index(e.GetPosition(canvas));Slot item=index>=0?slots[index]:null;
            Magnify(-1);inMenu=true;
            int n=Shell.Menu(h,item,item!=null&&builtins.ContainsKey(item.key),UpdateLabel);inMenu=false;Sink();
            if(n>=100&&item!=null&&n-100<item.windows.Count){item.windows[n-100].Activate();return;}
            switch(n){
                case 1: bool show=Shell.Visible()!=true;if(Shell.Icons(show)){Remember(show);lastIcons=show;}break;
                case 2: Shell.Open(actions[0]);break;
                case 3: OpenLaunchpad();break;
                case 4: if(File.Exists(compactFile))File.Delete(compactFile);else File.WriteAllText(compactFile,"1");ReserveBottom();Build();Place();break;
                case 5: Shell.Icons(true);Close();break;
                case 6: if(MessageBox.Show("恢复 Windows 任务栏和桌面图标、退出浮岛 Dock 并移除它的登录启动项？","还原桌面",MessageBoxButton.OKCancel)==MessageBoxResult.OK){Restore();Close();}break;
                case 7: Shell.SetBar(Shell.HideBar);break;
                case 8: ToggleBar();break;
                case 9: Cards.Reset();break;
                case 10: ResetOrder();break;
                case 11: if(item!=null)LaunchPinned(item);break;
                case 15: if(item!=null)ToggleSlot(item);break;
                case 16: PickApps();break;
                case 17: ResetPins();break;
                case 18: Updates();break;
                case 12: ToggleGenie();break;
                case 13: ChangePin(false);break;
                case 14: ChangePin(true);break;
            }
        };
    }
    static void Remember(bool visible){
        if(visible)File.WriteAllText(shownFile,"1");else if(File.Exists(shownFile))File.Delete(shownFile);
    }
    IntPtr Hook(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(msg==0x312){handled=true;DesktopKey(w);return IntPtr.Zero;}
        PinMessage(msg,w);
        if(msg==0x21){handled=true;return (IntPtr)3;}
        if(msg==0x7e||msg==0x2e0||msg==0x1a)Dispatcher.BeginInvoke(new Action(()=>{if(ending||pressed>=0||inMenu)return;Build();Place();Sink();}));
        return IntPtr.Zero;
    }
    void Build(){
        StopTracking();
        engaged=false;level=levelSpeed=elapsedOnItem=0;
        canvas.Children.Clear();hover=-1;
        int count=slots.Count;
        icons=new Image[count];dots=new Border[count];centers=new double[count];
        split=count;
        while(split>0 && slots[split-1].fixedId>=9)split--;
        step=Math.Min(File.Exists(compactFile)?52:64,Math.Max(8,(SystemParameters.WorkArea.Width-184)/count));
        icon=step*.816;
        double width=step*count+(split==count?38:55);
        Height=180;Width=width+124;
        canvas.Width=Width;canvas.Height=Height;
        var fill=new LinearGradientBrush();
        fill.StartPoint=new Point(.5,0);fill.EndPoint=new Point(.5,1);
        fill.GradientStops.Add(new GradientStop(Art.Col("59FFFFFF"),0));
        fill.GradientStops.Add(new GradientStop(Art.Col("28F4FAFF"),.12));
        fill.GradientStops.Add(new GradientStop(Art.Col("10ECF5FF"),.52));
        fill.GradientStops.Add(new GradientStop(Art.Col("1978A6CF"),.93));
        fill.GradientStops.Add(new GradientStop(Art.Col("46DAF5FF"),1));
        plate=new GlassSurface(radius){Width=width,Height=icon+24,Background=fill};
        plate.SizeChanged+=delegate{if(!ending&&plateGlass!=null)plateGlass.Sync();};
        var shade=new Border{Width=width,Height=icon+24,CornerRadius=new CornerRadius(radius),Background=Brushes.Black,IsHitTestVisible=false,Effect=Shadow(15,4,.26)};
        var outer=new Canvas{Width=width,Height=icon+24,IsHitTestVisible=false};
        outer.Clip=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(new Rect(-20,-20,width+40,icon+64)),new RectangleGeometry(new Rect(-.3,-.3,width+.6,icon+24.6),radius+.3,radius+.3));
        outer.Children.Add(shade);
        Canvas.SetLeft(outer,62);Canvas.SetTop(outer,baseY-icon-10);canvas.Children.Add(outer);
        Canvas.SetLeft(plate,62);Canvas.SetTop(plate,baseY-icon-10);canvas.Children.Add(plate);
        // Bridge small gaps above the plate only while the icons are raised.
        hoverBand=new Border{Width=width,Height=icon*.54+4,Background=Art.B("01000000"),Visibility=Visibility.Hidden};
        Canvas.SetLeft(hoverBand,62);Canvas.SetTop(hoverBand,baseY-icon-10-hoverBand.Height);canvas.Children.Add(hoverBand);
        motions=new Motion[count];
        rule=new Border{Width=1,Height=icon-3,Background=Art.B("52243551"),RenderTransform=new TranslateTransform()};
        Canvas.SetLeft(rule,72+split*step+17);Canvas.SetTop(rule,baseY-icon+3);if(split<count)canvas.Children.Add(rule);
        for(int i=0;i<count;i++){
            centers[i]=72+9+step*(i+.5)+(i>=split?17:0);
            // Share the translation only. Scaling pivots on the bottom center of the icon.
            var offset=new TranslateTransform();
            dots[i]=new Border{Height=4.2,UseLayoutRounding=false,RenderTransform=offset,CornerRadius=new CornerRadius(4),Background=Art.B("F5FFFFFF"),Effect=Shadow(3.4,.7,.96),Opacity=0};
            Canvas.SetTop(dots[i],baseY+4);canvas.Children.Add(dots[i]);
            icons[i]=new Image{Width=icon,Height=icon,UseLayoutRounding=false,Source=slots[i].image,RenderTransformOrigin=new Point(.5,1),RenderTransform=new TransformGroup{Children={new ScaleTransform(),offset}},Cursor=Cursors.Hand,Effect=Shadow(4,2,.33)};
            RenderOptions.SetBitmapScalingMode(icons[i],BitmapScalingMode.HighQuality);
            motions[i]=new Motion{scale=(ScaleTransform)((TransformGroup)icons[i].RenderTransform).Children[0],offset=offset};
            Canvas.SetLeft(icons[i],centers[i]-icon/2);Canvas.SetTop(icons[i],baseY-icon);canvas.Children.Add(icons[i]);
        }
        name=new TextBlock{FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=13,Foreground=Brushes.White};
        tag=new Border{CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(.7),BorderBrush=Art.B("66FFFFFF"),Padding=new Thickness(11,5,11,5),Background=Art.B("EB272836"),Child=name,Visibility=Visibility.Hidden,IsHitTestVisible=false,Effect=Shadow(9,2,.24)};
        canvas.Children.Add(tag);
        UpdateDots();
    }
    static DropShadowEffect Shadow(double blur,double off,double opacity){return new DropShadowEffect{ShadowDepth=off,BlurRadius=blur,Opacity=opacity,Direction=270};}
    int Index(Point p){
        if(p.Y>baseY+13 || p.Y<baseY-icon*1.5-9)return -1;
        double best=step*.21;int result=-1;
        for(int i=0;i<slots.Count;i++){
            var m=motions[i];
            double width=icon*m.scale.ScaleX;
            double delta=Math.Abs(p.X-centers[i]-m.offset.X)-width*.5;
            if(delta<best&&p.Y>=baseY+m.offset.Y-width-10){result=i;best=delta;}
        }
        return result;
    }
    static void Move(Animatable a,DependencyProperty p,double to){
        var anim=new DoubleAnimation((double)a.GetValue(p),to,TimeSpan.FromMilliseconds(150)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
        a.BeginAnimation(p,anim);
    }
    sealed class Motion{
        internal ScaleTransform scale;
        internal TranslateTransform offset;
        internal double size,slide,vs,vx;
    }
    Motion[] motions;
    Border hoverBand;
    bool tracking,engaged;
    double pointerX,pointerY,elapsedOnItem,level,levelSpeed;
    long lastFrame;
    void StopTracking(){
        if(tracking)CompositionTarget.Rendering-=RenderMotion;
        tracking=false;
    }
    void Follow(Point p){
        if(dragging||ending||inMenu)return;
        if(p.X<62||p.X>Width-62||p.Y>baseY+14||p.Y<baseY-icon*1.54-14){Magnify(-1);return;}
        int i=Index(p);
        if(i<0&&p.Y<baseY-icon-10&&!engaged)return;
        pointerY=p.Y;SetPointer(p.X,i,true);
    }
    void Magnify(int active){
        if(active>=0)pointerY=baseY-icon*.5;
        SetPointer(active<0?pointerX:centers[active],active,active>=0);
    }
    void SetPointer(double x,int active,bool on){
        if(engaged==on&&hover==active&&(!on||Math.Abs(x-pointerX)<.04))return;
        if(!engaged&&on&&level==0){
            for(int i=0;i<motions.Length;i++){
                double d=(centers[i]-x)/step;
                motions[i].slide=Spread(d);motions[i].size=Weight(d);
                motions[i].vx=motions[i].vs=0;
            }
        }
        pointerX=x;engaged=on;
        hoverBand.Visibility=on?Visibility.Visible:Visibility.Hidden;
        SelectLabel(active);
        if(!tracking){
            lastFrame=Stopwatch.GetTimestamp();tracking=true;
            CompositionTarget.Rendering+=RenderMotion;
        }
    }
    void SelectLabel(int i){
        if(hover==i)return;
        hover=i;elapsedOnItem=0;tag.Visibility=Visibility.Hidden;
    }
    // Compact cosine falloff: no jumps in size or speed at the edges of the lens.
    static double Weight(double d){
        if(Math.Abs(d)>=2.55)return 0;
        double c=Math.Cos(d*Math.PI/5.1);
        return c*c*c;
    }
    static double Spread(double d){return .435*Math.Tanh(d*1.03);}
    // Exact critically damped response over dt seconds. Preserve velocity on reversals.
    internal static bool Ease(ref double value,ref double velocity,double target,double rate,double dt){
        double diff=value-target;
        if(Math.Abs(diff)<.00018&&Math.Abs(velocity)<.009){value=target;velocity=0;return false;}
        double t=(velocity+rate*diff)*dt,decay=Math.Exp(-rate*dt);
        value=target+(diff+t)*decay;velocity=(velocity-rate*t)*decay;
        return true;
    }
    void RenderMotion(object sender,EventArgs e){
        if(!tracking)return;
        long now=Stopwatch.GetTimestamp();
        double dt=(now-lastFrame)/(double)Stopwatch.Frequency;
        if(dt<.001)return;
        lastFrame=now;
        if(!StepMotion(Math.Min(dt,.05)))StopTracking();
    }
    bool StepMotion(double dt){
        bool moving=Ease(ref level,ref levelSpeed,engaged?1:0,engaged?39:29,dt);
        for(int i=0;i<motions.Length;i++){
            Motion m=motions[i];
            if(engaged){
                double d=(centers[i]-pointerX)/step;
                moving|=Ease(ref m.size,ref m.vs,Weight(d),72,dt);
                moving|=Ease(ref m.slide,ref m.vx,Spread(d),72,dt);
            }
            double lift=level*m.size,scale=1+.48*lift;
            m.scale.ScaleX=m.scale.ScaleY=scale;
            m.offset.X=icon*level*m.slide;
            m.offset.Y=-.115*icon*lift;
        }
        if(split>0&&split<motions.Length){
            var a=motions[split-1];var b=motions[split];
            ((TranslateTransform)rule.RenderTransform).X=(a.offset.X+b.offset.X)/2+icon*(a.scale.ScaleX-b.scale.ScaleX)*.25;
        }
        if(engaged)SelectLabel(Index(new Point(pointerX,pointerY)));
        if(engaged&&hover>=0){
            elapsedOnItem+=dt;
            if(elapsedOnItem>=.08){
                if(tag.Visibility!=Visibility.Visible)PlaceTag(hover);
                tag.Opacity=Math.Min(1,(elapsedOnItem-.08)/.065);
                PositionLabel(hover);
            }
            moving|=elapsedOnItem<.145;
        }
        return moving;
    }
    void StartDragMotion(){
        StopTracking();engaged=false;SelectLabel(-1);hoverBand.Visibility=Visibility.Hidden;
        foreach(var m in motions){
            Move(m.scale,ScaleTransform.ScaleXProperty,1);Move(m.scale,ScaleTransform.ScaleYProperty,1);
            Move(m.offset,TranslateTransform.XProperty,0);Move(m.offset,TranslateTransform.YProperty,0);
        }
        Move((TranslateTransform)rule.RenderTransform,TranslateTransform.XProperty,0);
    }
}
