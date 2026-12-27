using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Text;

partial class IslandMenu : Window {
    [StructLayout(LayoutKind.Sequential)] struct RECT{public int x,y,r,b;}
    [StructLayout(LayoutKind.Sequential)] struct ABD{public int size;public IntPtr hwnd;public uint message,edge;public RECT rect;public IntPtr param;}
    [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint m,ref ABD d);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int n);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint RegisterWindowMessage(string msg);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out RECT r);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr w,StringBuilder s,int max);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr w);
    IntPtr handle;
    ABD data;
    bool registered,updating,lowered,closed,queued;
    uint taskbarNew;
    void PositionBar(){
        if(closed||updating)return;
        updating=true;
        try{
            if(!registered)registered=SHAppBarMessage(0,ref data)!=UIntPtr.Zero;
            int width=GetSystemMetrics(0),height=(int)Math.Round(GetDpiForWindow(handle)*barHeight/96.0);
            if(width<1||height<1)return;
            data.edge=1;
            data.rect=new RECT{r=width,b=height};
            if(registered){
                SHAppBarMessage(2,ref data);
                data.rect.b=data.rect.y+height;
                SHAppBarMessage(3,ref data);
            }
            RECT dst=data.rect;
            if(dst.r>dst.x)Shell.SetWindowPos(handle,IntPtr.Zero,dst.x,dst.y+offset,dst.r-dst.x,height,0x14);
        }finally{updating=false;}
    }
    void QueuePosition(){
        if(queued||updating||closed)return;
        queued=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{queued=false;PositionBar();}));
    }
    IntPtr AppMessage(IntPtr w,int msg,IntPtr a,IntPtr b,ref bool handled){
        if(closed)return IntPtr.Zero;
        if(msg==0x00FF&&watching)HandleMouseInput(b);
        if(msg==taskbarNew){registered=false;QueuePosition();}
        if(msg==data.message && a==(IntPtr)1)QueuePosition();
        if(msg==0x7e||msg==0x2e0)QueuePosition();
        if(msg==0x21){handled=true;return (IntPtr)3;}
        if(msg==0x10&&!ending){handled=true;Dispatcher.BeginInvoke(new Action(disable));}
        return IntPtr.Zero;
    }
    [StructLayout(LayoutKind.Sequential)]struct CursorPoint{public int x,y;}
    [DllImport("user32.dll")]static extern bool GetCursorPos(out CursorPoint point);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    readonly DispatcherTimer barPoll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(65)};
    IntPtr topOwner;
    bool peek,parking,goingUp,animating;
    long touchTime,leaveAfter,lastBar;
    int parkedX,offset;
    double hidden,speed;
    static long Millis(){return (long)(System.Diagnostics.Stopwatch.GetTimestamp()*(1000.0/System.Diagnostics.Stopwatch.Frequency));}
    bool TopEdge(IntPtr owner,bool full){
        CursorPoint p;
        bool valid=GetCursorPos(out p)&&p.x>=0&&p.x<GetSystemMetrics(0)&&p.y>=0;
        bool edge=valid&&p.y<3;
        if(!full)owner=IntPtr.Zero;
        if(owner!=topOwner){
            topOwner=owner;touchTime=leaveAfter=0;peek=false;parking=edge;parkedX=p.x;
            barPoll.Interval=TimeSpan.FromMilliseconds(full?26:65);
            if(full){CollapsePod();popup.IsOpen=false;CloseChoices();}
        }
        if(!full)return true;
        long now=Millis();
        if(!edge||Math.Abs(p.x-parkedX)>12)parking=false;
        if(!peek){
            if(edge&&((GetAsyncKeyState(1)|GetAsyncKeyState(2))&0x8000)!=0){parking=true;parkedX=p.x;}
            if(!edge||parking){touchTime=0;return false;}
            if(touchTime==0)touchTime=now;
            if(now-touchTime<42)return false;
            peek=true;leaveAfter=now+600;
        }
        if((valid&&p.y<data.rect.b+9)||popup.IsOpen||details.IsOpen||choices.IsOpen||IsMouseOver||IsMouseCaptureWithin)
            leaveAfter=Math.Max(leaveAfter,now+330);
        if(now>=leaveAfter){peek=false;touchTime=0;}
        return peek;
    }
    void StopBar(){
        if(animating)System.Windows.Media.CompositionTarget.Rendering-=SlideBar;
        animating=false;
    }
    void SlideBar(object sender,EventArgs args){
        if(closed){StopBar();return;}
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        double dt=(now-lastBar)/(double)System.Diagnostics.Stopwatch.Frequency;lastBar=now;
        bool moving=Dock.Ease(ref hidden,ref speed,goingUp?1:0,goingUp?30:33,Math.Min(.045,dt));
        int next=-(int)Math.Round(hidden*(data.rect.b+1));
        if(next!=offset){
            offset=next;
            Shell.SetWindowPos(handle,IntPtr.Zero,data.rect.x,data.rect.y+offset,0,0,0x15);
        }
        if(moving)return;
        StopBar();
        if(goingUp){
            lowered=true;
            Shell.SetWindowPos(handle,(IntPtr)1,0,0,0,0,0x13);
        }
    }
    bool UnderFront(IntPtr w){
        if((Shell.GetWindowLong(w,-20)&8)==0)return false;
        int n=256;
        for(var a=Shell.GetWindow(handle,3);a!=IntPtr.Zero&&n-->0;a=Shell.GetWindow(a,3))if(a==w)return true;
        return false;
    }
    void CheckLevel(){
        if(closed)return;
        var front=GetForegroundWindow();
        if(front==handle||front==IntPtr.Zero||front==capHwnd||IsOurs(front)){
            if(target!=IntPtr.Zero&&Shell.IsWindowVisible(target))front=target;
            else if(topOwner!=IntPtr.Zero&&Shell.IsWindowVisible(topOwner))front=topOwner;
        }
        bool full=Dock.IsFullscreenApp(front);
        bool show=TopEdge(front,full);
        if(!Shell.IsWindowVisible(handle)||Shell.IsIconic(handle))Shell.ShowWindow(handle,4);
        if(goingUp==show){
            goingUp=!show;
            if(!animating){lastBar=System.Diagnostics.Stopwatch.GetTimestamp();animating=true;System.Windows.Media.CompositionTarget.Rendering+=SlideBar;}
        }
        if(show&&(lowered||(Shell.GetWindowLong(handle,-20)&8)==0||(full&&UnderFront(front)))){
            lowered=false;
            Shell.SetWindowPos(handle,(IntPtr)(-1),0,0,0,0,0x13);
        }
        TrackControls(front,full);
    }

    void Attach(){
        handle=new WindowInteropHelper(this).Handle;
        Shell.SetWindowLong(handle,-20,Shell.GetWindowLong(handle,-20)|0x08000080);
        taskbarNew=RegisterWindowMessage("TaskbarCreated");
        data=new ABD{size=Marshal.SizeOf(typeof(ABD)),hwnd=handle,message=0x8000+425,edge=1};
        HwndSource.FromHwnd(handle).AddHook(AppMessage);
        barPoll.Tick+=delegate{CheckLevel();};barPoll.Start();
        PositionBar();
    }
    void Detach(){
        if(closed)return;
        closed=true;UpdateMouseWatch();timer.Stop();barPoll.Stop();StopBar();popup.IsOpen=false;DisposeControls();
        if(registered){SHAppBarMessage(1,ref data);registered=false;}
    }
    bool ending;
    public void Finish(){ending=true;Detach();Close();}
}


partial class Dock {
    // The bottom appbar owns a small work-area inset. Its actual input surface
    // is still the rounded WPF Dock, centered in that strip.
    [StructLayout(LayoutKind.Sequential)]struct DockBarData{
        public int cb;public IntPtr window;public uint message,edge;
        public GenieFrame.Box rect;public IntPtr value;
    }
    [DllImport("shell32.dll")]static extern UIntPtr SHAppBarMessage(uint msg,ref DockBarData data);
    [DllImport("user32.dll")]static extern uint RegisterWindowMessage(string text);
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr w);
    [DllImport("user32.dll")]static extern bool IsZoomed(IntPtr w);
    [DllImport("user32.dll",EntryPoint="GetForegroundWindow")]static extern IntPtr FrontApp();
    [DllImport("user32.dll",EntryPoint="GetClassNameW",CharSet=CharSet.Unicode)]static extern int FrontClass(IntPtr w,StringBuilder name,int len);
    static readonly string edgeOnly=System.IO.Path.Combine(Shell.root,"edge-only");
    static readonly string cinema=System.IO.Path.Combine(Shell.root,"show-in-fullscreen");
    internal static bool Pinned{get{return !System.IO.File.Exists(edgeOnly);}}
    internal static bool OverFull{get{return System.IO.File.Exists(cinema);}}
    readonly System.Windows.Media.ScaleTransform dockScale=new System.Windows.Media.ScaleTransform();
    DockBarData inset;
    uint shellRestart;
    bool dockReady,reserved,repositioning,queuedInset,pinned,overFull,behindFull,scaling;
    double wanted=1,initialScale;
    long scaleTime;
    int bottomPx;
    void StartPin(){
        dockReady=true;pinned=Pinned;overFull=OverFull;
        canvas.RenderTransformOrigin=new Point(.5,1);
        canvas.RenderTransform=new System.Windows.Media.TransformGroup{Children={dockScale,slide}};
        shellRestart=RegisterWindowMessage("TaskbarCreated");
        inset=new DockBarData{cb=Marshal.SizeOf(typeof(DockBarData)),window=h,message=0x8000+426,edge=3};
        ReserveBottom();UpdatePin(true);
    }
    void ReleaseBottom(){
        if(reserved){reserved=false;SHAppBarMessage(1,ref inset);}
        bottomPx=0;
    }
    void StopPin(){
        dockReady=false;StopSlide();StopResize();ReleaseBottom();
    }
    void ChangePin(bool full){
        var path=full?cinema:edgeOnly;
        if(System.IO.File.Exists(path))System.IO.File.Delete(path);
        else System.IO.File.WriteAllText(path,"1");
        pinned=Pinned;overFull=OverFull;
        ReserveBottom();UpdatePin(false);Place();Sink();
    }
    void ReserveBottom(){
        if(!dockReady||repositioning||ending)return;
        repositioning=true;
        try{
            if(!pinned){ReleaseBottom();return;}
            int sw=GenieFrame.GetSystemMetrics(0),sh=GenieFrame.GetSystemMetrics(1);
            int height=(int)Math.Round((System.IO.File.Exists(compactFile)?74:80)*GetDpiForWindow(h)/96.0);
            if(sw<1||sh<=height||height<1)return;
            bool fresh=!reserved;
            if(fresh)reserved=SHAppBarMessage(0,ref inset)!=UIntPtr.Zero;
            if(!reserved)return;
            var d=inset;
            d.rect=new GenieFrame.Box(0,sh-height,sw,sh);
            SHAppBarMessage(2,ref d);
            d.rect.y=d.rect.b-height;
            var old=inset.rect;
            if(!fresh&&old.x==d.rect.x&&old.r==d.rect.r&&old.b==d.rect.b&&old.y==d.rect.y)return;
            SHAppBarMessage(3,ref d);
            inset=d;bottomPx=d.rect.b;
        }finally{repositioning=false;}
    }
    void PinMessage(int msg,IntPtr arg){
        if(!dockReady||!pinned||ending||repositioning)return;
        if(msg==shellRestart)reserved=false;
        else if(msg!=0x7e&&msg!=0x2e0&&!(msg==inset.message&&arg==(IntPtr)1))return;
        if(queuedInset)return;
        queuedInset=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
            queuedInset=false;if(ending||!dockReady)return;
            ReserveBottom();Place();EnsureLevel(false);
        }));
    }
    void EnsureLevel(bool force){
        if(!pinned||behindFull||ending||h==IntPtr.Zero)return;
        if(force||!raised||(Shell.GetWindowLong(h,-20)&8)==0){
            raised=true;
            if(plateGlass!=null)plateGlass.Raise();
            Shell.SetWindowPos(h,(IntPtr)(-1),0,0,0,0,0x13);
            if(plateGlass!=null)plateGlass.Order();
        }
    }
    bool CoversDock(IntPtr front){
        if((Shell.GetWindowLong(front,-20)&8)==0)return false;
        int remaining=256;
        for(var w=Shell.GetWindow(h,3);w!=IntPtr.Zero&&remaining-->0;w=Shell.GetWindow(w,3))
            if(w==front)return true;
        return false;
    }
    [StructLayout(LayoutKind.Sequential)]struct EdgePoint{public int x,y;}
    [DllImport("user32.dll")]static extern bool GetCursorPos(out EdgePoint p);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    readonly System.Windows.Media.TranslateTransform slide=new System.Windows.Media.TranslateTransform();
    IntPtr fullscreenOwner;
    bool watchingEdge,edgeShown,parked,sliding,tucked;
    int parkedX;
    long enteredEdge,keepUntil,lastSlide;
    double travel,velocity;
    static long NowMs(){return (long)(System.Diagnostics.Stopwatch.GetTimestamp()*(1000.0/System.Diagnostics.Stopwatch.Frequency));}
    bool ReadEdge(IntPtr owner){
        EdgePoint p;
        if(!GetCursorPos(out p))return edgeShown;
        int sw=GenieFrame.GetSystemMetrics(0),sh=GenieFrame.GetSystemMetrics(1);
        bool held=(GetAsyncKeyState(1)&0x8000)!=0||(GetAsyncKeyState(2)&0x8000)!=0;
        return EdgeIntent(owner,p.x,p.y,sw,sh,held,NowMs());
    }
    bool EdgeIntent(IntPtr owner,int x,int y,int sw,int sh,bool held,long now){
        bool inside=x>=0&&x<sw&&y>=0&&y<sh;
        bool atEdge=inside&&y>=sh-3;
        if(fullscreenOwner!=owner){
            fullscreenOwner=owner;edgeShown=false;enteredEdge=keepUntil=0;
            parked=atEdge;parkedX=x;
        }
        if(!atEdge||Math.Abs(x-parkedX)>12)parked=false;
        if(!edgeShown){
            if(held&&atEdge){parked=true;parkedX=x;}
            if(held||parked||!atEdge){enteredEdge=0;return false;}
            if(enteredEdge==0)enteredEdge=now;
            if(now-enteredEdge<42)return false;
            edgeShown=true;keepUntil=now+640;
        }
        // Keep a corridor from the physical edge to the magnified icons.
        double dpi=GetDpiForWindow(h)/96.0;
        bool near=inside&&Math.Abs(x-sw*.5)<=(plate.Width*.5+40)*.74*dpi&&y>=sh-119*dpi;
        if(atEdge||near||canvas.IsMouseOver||pressed>=0||inMenu)keepUntil=Math.Max(keepUntil,now+330);
        if(now>=keepUntil){edgeShown=false;enteredEdge=0;}
        return edgeShown;
    }
    void WatchEdge(bool on){
        if(watchingEdge==on)return;
        watchingEdge=on;
        if(edgeTimer!=null)edgeTimer.Interval=TimeSpan.FromMilliseconds(on?26:90);
        if(!on){fullscreenOwner=IntPtr.Zero;edgeShown=false;enteredEdge=keepUntil=0;}
    }
    void StopSlide(){
        if(sliding)System.Windows.Media.CompositionTarget.Rendering-=SlideFrame;
        sliding=false;
    }
    void ShowSurface(){
        if(!behindFull)return;
        behindFull=false;
        if(plateGlass!=null)plateGlass.Suspend(false);
        EnsureLevel(true);
    }
    void SetTravel(double value){
        slide.Y=100*value;
        if(plateGlass!=null)plateGlass.Sync();
        if(tucked&&value>=1&&!behindFull){
            behindFull=true;
            if(plateGlass!=null)plateGlass.Suspend(true);
            Sink();
        }
    }
    void Tuck(bool hide,bool immediate){
        if(!immediate&&hide==tucked)return;
        tucked=hide;
        if(hide)Magnify(-1);
        else ShowSurface();
        if(immediate){
            StopSlide();travel=hide?1:0;velocity=0;SetTravel(travel);return;
        }
        if(!sliding){
            lastSlide=System.Diagnostics.Stopwatch.GetTimestamp();sliding=true;
            System.Windows.Media.CompositionTarget.Rendering+=SlideFrame;
        }
    }
    void SlideFrame(object sender,EventArgs e){
        if(ending){StopSlide();return;}
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        double dt=(now-lastSlide)/(double)System.Diagnostics.Stopwatch.Frequency;
        lastSlide=now;
        if(pressed>=0||inMenu||flight!=null)return;
        bool moving=Ease(ref travel,ref velocity,tucked?1:0,tucked?31:34,Math.Min(.045,dt));
        SetTravel(Math.Max(0,Math.Min(1,travel)));
        if(!moving)StopSlide();
    }

    enum DockMode{Windowed,Maximized,Fullscreen}
    internal static bool IsFullscreenApp(IntPtr w){
        GenieFrame.Box r;
        if(w==IntPtr.Zero||w==Shell.GetShellWindow()||Shell.IsIconic(w)||!GetWindowRect(w,out r)||
            !FillsScreen(w,r,GenieFrame.GetSystemMetrics(0),GenieFrame.GetSystemMetrics(1)))return false;
        var c=new StringBuilder(80);FrontClass(w,c,c.Capacity);
        switch(c.ToString()){
            case "WorkerW":case "Progman":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":case "SHELLDLL_DefView":return false;
        }
        return true;
    }
    // Tray apps may rebuild their main HWND or resize it again after showing.
    // Track the executable briefly, never reuse a saved window handle as a target.
    static string wakePath;
    static long wakeUntil,retryAfter;
    static IntPtr lastFit;
    static int attempts;
    static long FrameTime(){return (long)(System.Diagnostics.Stopwatch.GetTimestamp()*(1000.0/System.Diagnostics.Stopwatch.Frequency));}
    internal static void ExpectRestore(AppWindow app){
        if(String.IsNullOrEmpty(app.path))return;
        wakePath=app.path;wakeUntil=FrameTime()+4000;
        attempts=0;retryAfter=0;
    }
    [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]static extern bool ReadWorkArea(int action,int size,out GenieFrame.Box area,int flags);
    [DllImport("user32.dll")]static extern bool IsHungAppWindow(IntPtr w);
    static bool FitRestoredZoom(IntPtr w,GenieFrame.Box outer,GenieFrame.Box visible,int sw,int sh){
        // A real fullscreen window has no oversized maximized resize frame.
        if(outer.x>=0||outer.y>=0||outer.r<=sw||outer.b<=sh||
            outer.x< -64||outer.y< -64||outer.r>sw+64||outer.b>sh+64||
            Math.Abs(outer.x+outer.r-sw)>2||Math.Abs(outer.y+outer.b-sh)>2||
            Math.Abs(visible.x)>1||Math.Abs(visible.y)>1||Math.Abs(visible.r-sw)>1||Math.Abs(visible.b-sh)>1||
            !IsZoomed(w)||(Shell.GetWindowLong(w,-16)&0x40000)==0||!Shell.IsWindowVisible(w))return false;
        int pid;WindowList.GetWindowThreadProcessId(w,out pid);
        string path=WindowList.PathFor(pid);
        if(String.IsNullOrEmpty(path))return false;
        long now=FrameTime();
        bool waking=now<=wakeUntil&&String.Equals(wakePath,path,StringComparison.OrdinalIgnoreCase);
        if(!waking){
            if((Shell.GetWindowLong(w,-16)&0xc00000)!=0||!String.Equals(System.IO.Path.GetFileName(path),"ChatGPT.exe",StringComparison.OrdinalIgnoreCase))return false;
            var cls=new StringBuilder(64);FrontClass(w,cls,cls.Capacity);
            if(cls.ToString()!="Chrome_WidgetWin_1")return false;
        }
        GenieFrame.Box area;
        if(!ReadWorkArea(48,0,out area,0)||!area.Good||area.y<=0&&area.b>=sh)return false;
        if(lastFit!=w||now>retryAfter+3000){lastFit=w;attempts=0;retryAfter=0;}
        if(now<retryAfter)return true;
        if(attempts>=3||FrontApp()!=w||IsHungAppWindow(w))return false;
        int x=area.x+outer.x-visible.x,y=area.y+outer.y-visible.y;
        int width=area.r+outer.r-visible.r-x,height=area.b+outer.b-visible.b-y;
        // Preserve the normal placement, focus, maximize state and z-order.
        retryAfter=now+220;attempts++;
        return Shell.SetWindowPos(w,IntPtr.Zero,x,y,width,height,0x4014);
    }

    static bool RestoreMatch(IntPtr w,long now){
        if(now>wakeUntil||String.IsNullOrEmpty(wakePath))return false;
        int id;WindowList.GetWindowThreadProcessId(w,out id);
        return String.Equals(wakePath,WindowList.PathFor(id),StringComparison.OrdinalIgnoreCase);
    }
    // Limit adjustments to a short, user-requested wake. A tall normal window
    // keeps its width, location and size whenever it already fits.
    void FitOnWake(IntPtr w,DockMode mode){
        long now=FrameTime();
        if(mode==DockMode.Fullscreen||now>wakeUntil||w==IntPtr.Zero||w!=FrontApp()||
            Shell.IsIconic(w)||!Shell.IsWindowVisible(w)||w==Shell.GetShellWindow())return;
        if((GetAsyncKeyState(1)&0x8000)!=0){wakeUntil=0;return;}
        if(now<retryAfter||attempts>=3||!RestoreMatch(w,now)||IsHungAppWindow(w))return;
        int style=Shell.GetWindowLong(w,-16);
        if((Shell.GetWindowLong(w,-20)&0x8000080)!=0||(style&0xc40000)==0)return;
        GenieFrame.Box raw,frame,area;
        if(!GetWindowRect(w,out raw)||!GetBounds(w,out frame)||!ReadWorkArea(48,0,out area,0)||!area.Good)return;
        int sw=GenieFrame.GetSystemMetrics(0),sh=GenieFrame.GetSystemMetrics(1);
        if(frame.x< -32||frame.r>sw+32||frame.b<=0||frame.y>=sh||frame.Width<250||frame.Height<140)return;
        if(frame.y>=area.y-1&&frame.b<=area.b+1)return;
        if(!IsZoomed(w)&&frame.x<=1&&frame.y<=1&&frame.b>=sh-1&&frame.r>=sw-1)return;
        int height=frame.Height;
        if((style&0x40000)!=0)height=Math.Min(height,area.Height);
        int y=Math.Max(area.y,Math.Min(frame.y,area.b-height));
        if(IsZoomed(w)){height=area.Height;y=area.y;}
        if(y==frame.y&&height==frame.Height)return;
        retryAfter=now+250;attempts++;
        Shell.SetWindowPos(w,IntPtr.Zero,raw.x,raw.y+y-frame.y,raw.Width,raw.Height+height-frame.Height,0x4014);
    }
    bool NeedsCompactPlate(IntPtr w){
        if(!reserved||w==IntPtr.Zero||w==h||w==Shell.GetShellWindow()||Shell.IsIconic(w))return false;
        GenieFrame.Box frame;
        if(!GetBounds(w,out frame))return false;
        double dpi=GetDpiForWindow(h)/96.0;
        int top=bottomPx-(int)Math.Ceiling((Height-baseY+icon+15)*dpi);
        if(frame.b<=top||frame.y>=inset.rect.y||frame.b>bottomPx+2)return false;
        double center=GenieFrame.GetSystemMetrics(0)*.5,half=plate.Width*dpi*.5;
        if(frame.r<=center-half||frame.x>=center+half)return false;
        var c=new StringBuilder(80);FrontClass(w,c,c.Capacity);
        switch(c.ToString()){
            case "WorkerW":case "Progman":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":case "SHELLDLL_DefView":return false;
        }
        return true;
    }

    static bool FillsScreen(IntPtr front,GenieFrame.Box r,int sw,int sh){
        bool fills=r.x<=0&&r.y<=0&&r.r>=sw&&r.b>=sh;
        if(fills){
            GenieFrame.Box visible;
            if(DwmGetWindowAttribute(front,9,out visible,16)==0&&visible.Good){
                if(FitRestoredZoom(front,r,visible,sw,sh))return false;
                r=visible;
            }
            fills=r.x<=1&&r.y<=1&&r.r>=sw-1&&r.b>=sh-1;
            if(fills&&(Shell.GetWindowLong(front,-16)&0xc00000)!=0&&
               (r.x< -2||r.y< -2||r.r>sw+2||r.b>sh+2))fills=false;
        }
        return fills;
    }
    DockMode ModeFor(IntPtr front){
        if(!pinned||front==IntPtr.Zero||front==h||front==Shell.GetShellWindow()||Shell.IsIconic(front))
            return DockMode.Windowed;
        GenieFrame.Box r;
        if(!GetWindowRect(front,out r))return DockMode.Windowed;
        int sw=GenieFrame.GetSystemMetrics(0),sh=GenieFrame.GetSystemMetrics(1);
        if(r.r<=sw*.5||r.x>=sw*.5||r.b<=sh*.5||r.y>=sh*.5)return DockMode.Windowed;
        // A maximized frame can include invisible resize margins. Only the
        // visible bounds of a fullscreen window cover the entire monitor.
        bool fills=FillsScreen(front,r,sw,sh);
        bool zoom=IsZoomed(front)||(reserved&&r.x<=1&&r.r>=sw-1&&
            r.y<=SystemParameters.WorkArea.Top*GetDpiForWindow(h)/96.0+2&&r.b>=inset.rect.y-2);
        if(!fills&&!zoom)return DockMode.Windowed;
        var c=new StringBuilder(80);FrontClass(front,c,c.Capacity);
        switch(c.ToString()){
            case "WorkerW":case "Progman":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":case "SHELLDLL_DefView":
                return DockMode.Windowed;
        }
        return fills?DockMode.Fullscreen:DockMode.Maximized;
    }
    void UpdatePin(bool immediate){
        var front=FrontApp();
        if(pinned&&(front==h||front==IntPtr.Zero)){
            if(fullscreenOwner!=IntPtr.Zero&&Shell.IsWindowVisible(fullscreenOwner))front=fullscreenOwner;
            else if(!immediate&&!watchingEdge){EnsureLevel(false);return;}
        }
        DockMode mode=ModeFor(front);
        FitOnWake(front,mode);
        bool full=mode==DockMode.Fullscreen;
        WatchEdge(full&&!overFull);
        bool hide=watchingEdge&&!ReadEdge(front);
        Tuck(hide,immediate||!pinned);
        if(pinned&&!behindFull)EnsureLevel(!hide&&full&&CoversDock(front));
        else if(raised)Sink();
        bool compact=mode==DockMode.Maximized||(!full&&pinned&&NeedsCompactPlate(front));
        double target=full ? .74 : compact ? .80 : 1;
        // After a Dock click the cursor may still hover over an icon.
        // Fit the plate inside its reserved space before waiting for mouse leave.
        bool needCompact=compact&&wanted>target;
        if(hide||!pinned||immediate||((needCompact||!canvas.IsMouseOver)&&pressed<0&&flight==null))ResizeDock(target,immediate);
    }

    void ResizeDock(double target,bool immediate){
        if(!immediate&&wanted==target)return;
        initialScale=dockScale.ScaleX;wanted=target;
        if(immediate){StopResize();SetScale(target);return;}
        scaleTime=System.Diagnostics.Stopwatch.GetTimestamp();
        if(!scaling){scaling=true;System.Windows.Media.CompositionTarget.Rendering+=ResizeFrame;}
    }
    void SetScale(double s){
        dockScale.ScaleX=dockScale.ScaleY=s;
        if(plateGlass!=null){plateGlass.Scale=s;plateGlass.Sync();}
    }
    void StopResize(){
        if(scaling)System.Windows.Media.CompositionTarget.Rendering-=ResizeFrame;
        scaling=false;
    }
    void ResizeFrame(object sender,EventArgs e){
        if(ending){StopResize();return;}
        if(pressed>=0||flight!=null){scaleTime=System.Diagnostics.Stopwatch.GetTimestamp();initialScale=dockScale.ScaleX;return;}
        double t=Math.Min(1,(System.Diagnostics.Stopwatch.GetTimestamp()-scaleTime)/(System.Diagnostics.Stopwatch.Frequency*.235));
        SetScale(initialScale+(wanted-initialScale)*t*t*(3-2*t));
        if(t>=1)StopResize();
    }
}
