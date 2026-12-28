using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;

// DWM supplies the original window's live preview. Only its bounds and handles
// live in this process. No polling of screen pixels or saved window images.
sealed class GenieFrame : IDisposable{
    [StructLayout(LayoutKind.Sequential)]internal struct Box{
        public int x,y,r,b;
        public int Width{get{return r-x;}} public int Height{get{return b-y;}}
        public Box(int l,int t,int right,int bottom){x=l;y=t;r=right;b=bottom;}
        public bool Good{get{return x> -16000&&y> -16000&&Width>=90&&Height>=55&&Width<20000&&Height<14000;}}
    }
    [StructLayout(LayoutKind.Sequential)]struct Pair{public int x,y;}
    [StructLayout(LayoutKind.Sequential,Pack=1)]struct Thumb{public int flags;public Box dest,src;public byte alpha;public int show,client;}
    [DllImport("dwmapi.dll")]static extern int DwmRegisterThumbnail(IntPtr dst,IntPtr src,out IntPtr thumb);
    [DllImport("dwmapi.dll")]static extern int DwmUpdateThumbnailProperties(IntPtr thumb,ref Thumb p);
    [DllImport("dwmapi.dll")]static extern int DwmQueryThumbnailSourceSize(IntPtr thumb,out Pair size);
    [DllImport("dwmapi.dll")]static extern int DwmUnregisterThumbnail(IntPtr thumb);
    [DllImport("dwmapi.dll")]static extern int DwmFlush();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowExW(uint ext,string cls,string name,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr module,IntPtr data);
    [DllImport("user32.dll")]static extern bool DestroyWindow(IntPtr w);
    [DllImport("user32.dll")]internal static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")]static extern bool GetWindowDisplayAffinity(IntPtr w,out uint affinity);
    internal readonly IntPtr source;
    internal readonly int pid;
    readonly bool fromDock;
    internal volatile bool reverse;
    internal readonly Box start;
    internal readonly Point end;
    internal bool revealed;
    internal readonly Stopwatch clock=new Stopwatch();
    internal int frames;
    internal double ms;
    IntPtr overlay;
    IntPtr[] handles;
    Thumb[] props;
    int ox,oy;
    Pair pixels;
    double size;
    internal GenieFrame(AppWindow app,Box bounds,Point target,double extent,bool restore){
        source=app.hwnd;pid=app.pid;start=bounds;end=target;fromDock=reverse=restore;
        size=Math.Max(8,extent*.33);
    }
    internal bool Prepare(){
        uint affinity;
        if(GetWindowDisplayAffinity(source,out affinity)&&affinity!=0)return false;
        int screenW=GetSystemMetrics(0),screenH=GetSystemMetrics(1);
        if(start.r<=0||start.x>=screenW||start.b<=0||start.y>=screenH||!start.Good)return false;
        ox=Math.Min(start.x,(int)(end.X-size))-2;oy=Math.Min(start.y,(int)(end.Y-size))-2;
        int w=Math.Max(start.r,(int)(end.X+size))-ox+3,h=Math.Max(start.b,(int)(end.Y+size))-oy+3;
        // Nonactivating, click-through, no redirection bitmap. DWM draws only the strips.
        overlay=CreateWindowExW(0x082000A0,"STATIC","",0x80000000,ox,oy,w,h,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(overlay==IntPtr.Zero)return false;
        IntPtr first;
        if(DwmRegisterThumbnail(overlay,source,out first)!=0)return false;
        handles=new[]{first};
        if(DwmQueryThumbnailSourceSize(first,out pixels)!=0||pixels.x<70||pixels.y<48)return false;
        // At rest one thumbnail covers the whole window. Split it only as
        // the wave travels up the image, then merge the narrow tail again.
        int n=Math.Min((int)(pixels.y*.68),Math.Min(232,Math.Max(96,182+start.Height/16)));
        Array.Resize(ref handles,n);props=new Thumb[n];pending=new Thumb[n];
        rows=new int[n+1];lag=new double[n];
        for(int j=0;j<n;j++){
            double a=2.0*(j+1)/n-1;
            rows[j+1]=Round(pixels.y*(.5+(a+.27*a*a*a)/2.54));
            double u=(rows[j]+rows[j+1])*.5/pixels.y;
            lag[j]=.395*(1-(u*.48+Smooth(u)*.52));
        }
        if(!Paint(reverse?1:0))return false;
        if(!Shell.SetWindowPos(overlay,(IntPtr)(-1),0,0,0,0,0x53))return false;
        clock.Start();return true;
    }
    int[] rows;
    double[] lag;
    int used;
    static double Smooth(double x){return x<=0?0:x>=1?1:x*x*(3-2*x);}
    static int Round(double x){return (int)Math.Round(x);}
    Thumb[] pending;
    void Stage(int j,int first,int last,int l,int r,int top,int bottom,byte alpha){
        var old=props[j];
        bool same=old.show!=0&&old.alpha==alpha&&old.src.y==first&&old.src.b==last&&
           old.dest.x==l&&old.dest.r==r&&old.dest.y==top&&old.dest.b==bottom;
        pending[j]=new Thumb{flags=same?0:31,show=1,alpha=alpha,src=new Box(0,first,pixels.x,last),dest=new Box(l,top,r,bottom)};
    }
    bool Submit(int j){
        if(handles[j]==IntPtr.Zero&&DwmRegisterThumbnail(overlay,source,out handles[j])!=0)return false;
        props[j]=pending[j];pending[j].flags=0;
        return DwmUpdateThumbnailProperties(handles[j],ref props[j])==0;
    }
    internal bool Paint(double t){
        double lead=Smooth(t);
        double trail=.14*lead+.86*Smooth((t-.16)/.84);
        double top=start.y+(end.Y-size*.42-start.y)*trail;
        double bottom=start.b+(end.Y+size*.42-start.b)*Smooth(t/.68);
        double height=Math.Max(1,bottom-top);
        byte alpha=(byte)Round(255*(1-Smooth((t-.83)/.17)));
        int count=0,first=0,l=0,r=0,y0=Round(top)-oy,y1=y0;
        if(alpha!=0){
            for(int j=0;j<lag.Length;j++){
                int next=Round(top+height*rows[j+1]/pixels.y)-oy;
                if(next<=y1)continue;
                double pull=Smooth((t-lag[j])/.605);
                int x=Round(start.x+(end.X-size*.5-start.x)*pull)-ox;
                int right=Round(start.r+(end.X+size*.5-start.r)*pull)-ox;
                if(y1>y0&&(l!=x||r!=right)){
                    Stage(count++,first,rows[j],l,r,y0,y1,alpha);
                    first=rows[j];y0=y1;
                }
                l=x;r=right;y1=next;
            }
            if(y1>y0)Stage(count++,first,pixels.y,l,r,y0,y1,alpha);
            // Cover the next row before exposing it, even if the compositor
            // presents midway through the updates. Reverse the order on ascent.
            for(int j=0;j<count;j++)
                if(pending[j].flags!=0&&pending[j].dest.b>=props[j].dest.b&&!Submit(j))return false;
            for(int j=count-1;j>=0;j--)
                if(pending[j].flags!=0&&!Submit(j))return false;
        }
        for(int j=count;j<used;j++){
            props[j].flags=8;props[j].show=0;
            if(DwmUpdateThumbnailProperties(handles[j],ref props[j])!=0)return false;
        }
        used=count;
        frames++;return true;
    }
    [DllImport("kernel32.dll")]static extern IntPtr CreateWaitableTimerExW(IntPtr attr,IntPtr name,uint flags,uint access);
    [DllImport("kernel32.dll")]static extern bool SetWaitableTimer(IntPtr timer,ref long due,int period,IntPtr cb,IntPtr arg,bool resume);
    [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr handle,uint ms);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
    [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr w,IntPtr dc);
    [DllImport("gdi32.dll")]static extern int GetDeviceCaps(IntPtr dc,int index);
    static double FramePeriod(){
        IntPtr dc=GetDC(IntPtr.Zero);
        int hz=dc==IntPtr.Zero?0:GetDeviceCaps(dc,116);
        if(dc!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,dc);
        if(hz<48||hz>600)hz=120;
        return 1000.0*Math.Ceiling(hz/160.0)/hz;
    }
    readonly object gate=new object();
    volatile bool cancelled;
    bool finished;
    internal bool TurnAround(){
        lock(gate){
            if(cancelled||finished)return false;
            reverse=true;
            return true;
        }
    }
    internal bool Play(Action reveal){
        // Keep pacing local to this effect. No global timer resolution change,
        // spinning during idle, or round trips to the UI thread between frames.
        IntPtr timer=CreateWaitableTimerExW(IntPtr.Zero,IntPtr.Zero,2,0x100002);
        try{
            double step=FramePeriod(),prev=0,due=step;
            double travel=Math.Min(44,Math.Max(0,end.Y-start.y-580)*.05);
            double position=fromDock?1:0;
            bool sent=false;
            while(!cancelled){
                double wait=due-clock.Elapsed.TotalMilliseconds;
                if(wait>.12){
                    long ticks=-(long)(wait*10000);
                    if(timer!=IntPtr.Zero&&SetWaitableTimer(timer,ref ticks,0,IntPtr.Zero,IntPtr.Zero,false))
                        WaitForSingleObject(timer,25);
                    else DwmFlush();
                }
                if(cancelled)return false;
                double now=clock.Elapsed.TotalMilliseconds;
                if(now+0.15<due)continue;
                int id;WindowList.GetWindowThreadProcessId(source,out id);
                if(id!=pid||!Shell.IsWindowVisible(source)||(!reverse&&now>90&&!Shell.IsIconic(source)))return false;
                // Keep a delayed frame from teleporting the window. Rebase
                // missed deadlines instead of sending several catch-up frames.
                double dt=Math.Min(now-prev,Math.Max(14,step*1.45));prev=now;ms+=dt;
                bool returning=reverse;
                position=returning?Math.Max(0,position-dt/(393+travel)):Math.Min(1,position+dt/(445+travel));
                if(returning&&!sent&&position<=.19){sent=true;reveal();}
                lock(gate){
                    if(cancelled)return false;
                    if(!Paint(position))return false;
                    if(returning==reverse&&(returning?position<=0:position>=1)){finished=true;return true;}
                }
                due=Math.Max(due+step,now+step*.85);
            }
            return false;
        }finally{if(timer!=IntPtr.Zero)CloseHandle(timer);}
    }
    public void Dispose(){cancelled=true;lock(gate){
        if(overlay!=IntPtr.Zero)Shell.ShowWindow(overlay,0);
        if(handles!=null)foreach(var h in handles)if(h!=IntPtr.Zero)DwmUnregisterThumbnail(h);
        handles=null;
        if(overlay!=IntPtr.Zero)DestroyWindow(overlay);
        overlay=IntPtr.Zero;
    }}
}

partial class Dock{
    [StructLayout(LayoutKind.Sequential)]struct Placement{
        public int size,flags,show,minX,minY,maxX,maxY;public GenieFrame.Box normal;
    }
    [DllImport("user32.dll")]static extern bool GetWindowPlacement(IntPtr w,ref Placement placement);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr w,out GenieFrame.Box r);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr w,int index,out GenieFrame.Box r,int bytes);
    [DllImport("user32.dll")]static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr mod,GenieHandler cb,uint pid,uint tid,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(IntPtr hook);
    delegate void GenieHandler(IntPtr hook,uint type,IntPtr w,int obj,int child,uint tid,uint when);
    GenieHandler handler;
    IntPtr minimizeHook;
    GenieFrame flight;
    bool liftForFlight;
    static readonly string noGenie=Path.Combine(Shell.root,"no-genie");
    internal static bool EffectsEnabled{get{return !File.Exists(noGenie);}}
    class LastFrame{public int pid;public GenieFrame.Box rect;}
    readonly Dictionary<IntPtr,LastFrame> remembered=new Dictionary<IntPtr,LastFrame>();
    static bool GetBounds(IntPtr w,out GenieFrame.Box box){
        if(DwmGetWindowAttribute(w,9,out box,16)==0&&box.Good)return true;
        return GetWindowRect(w,out box)&&box.Good;
    }
    void TrackBounds(List<AppWindow> list){
        if(minimizeHook==IntPtr.Zero)return;
        var live=new HashSet<IntPtr>();
        foreach(var item in list){
            if(item.background)continue;
            live.Add(item.hwnd);
            GenieFrame.Box r;
            if(!item.minimized&&GetBounds(item.hwnd,out r))remembered[item.hwnd]=new LastFrame{pid=item.pid,rect=r};
        }
        foreach(var old in remembered.Keys.Where(w=>!live.Contains(w)).ToArray())remembered.Remove(old);
    }
    GenieFrame.Box GeometryFor(AppWindow app){
        IntPtr w=app.hwnd;GenieFrame.Box r;
        if(!Shell.IsIconic(w)&&GetBounds(w,out r))return r;
        LastFrame prev;
        if(remembered.TryGetValue(w,out prev)&&prev.pid==app.pid)return prev.rect;
        Placement p=new Placement{size=Marshal.SizeOf(typeof(Placement))};
        if(!GetWindowPlacement(w,ref p))return new GenieFrame.Box();
        var area=SystemParameters.WorkArea;
        var matrix=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;
        var tl=matrix.Transform(area.TopLeft);var br=matrix.Transform(area.BottomRight);
        if((p.flags&2)!=0)return new GenieFrame.Box((int)tl.X,(int)tl.Y,(int)br.X,(int)br.Y);
        r=p.normal;r.x+=(int)tl.X;r.r+=(int)tl.X;r.y+=(int)tl.Y;r.b+=(int)tl.Y;return r;
    }
    void StartGenie(){
        if(!EffectsEnabled||minimizeHook!=IntPtr.Zero)return;
        handler=OnMinimize;
        minimizeHook=SetWinEventHook(22,23,IntPtr.Zero,handler,0,0,2);
        Status.RestorePreview=RestoreFromDock;
    }
    void StopGenie(){
        if(minimizeHook!=IntPtr.Zero){UnhookWinEvent(minimizeHook);minimizeHook=IntPtr.Zero;}
        Status.RestorePreview=null;
        EndFlight(!ending);remembered.Clear();
    }
    void ToggleGenie(){
        if(EffectsEnabled){File.WriteAllText(noGenie,"1");StopGenie();}
        else{File.Delete(noGenie);StartGenie();RefreshApps();}
    }
    void OnMinimize(IntPtr hook,uint type,IntPtr w,int obj,int child,uint tid,uint when){
        if(ending||stageParked.ContainsKey(w)||hook!=minimizeHook||obj!=0||child!=0||w==IntPtr.Zero)return;
        try{
            if(type==23){
                if(flight!=null&&flight.source==w&&!flight.reverse)EndFlight(false);
                return;
            }
            if(pressed>=0||inMenu||flight!=null||unchecked((uint)Environment.TickCount-when)>250)return;
            // Run after returning from the accessibility callback.
            Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{
                if(ending||minimizeHook==IntPtr.Zero||flight!=null||inMenu||pressed>=0)return;
                BeginFlight(w,false);
            }));
        }catch{}
    }
    bool RestoreFromDock(IntPtr w){
        if(ending||minimizeHook==IntPtr.Zero)return false;
        if(flight!=null&&flight.source==w&&!flight.reverse&&flight.TurnAround())return true;
        if(flight!=null)EndFlight(false);
        return BeginFlight(w,true);
    }
    bool BeginFlight(IntPtr w,bool restoring){
        GenieFrame next=null;
        try{
            int index=slots.FindIndex(s=>s.windows.Any(a=>a.hwnd==w));
            if(index<0){RefreshApps();index=slots.FindIndex(s=>s.windows.Any(a=>a.hwnd==w));}
            if(index<0)return false;
            if(!icons[index].IsLoaded)canvas.UpdateLayout();
            if(PresentationSource.FromVisual(icons[index])==null)return false;
            var app=slots[index].windows.First(a=>a.hwnd==w);
            if(!app.Valid())return false;
            var box=GeometryFor(app);
            if(!box.Good)return false;
            var image=icons[index];
            var center=restoring?image.PointToScreen(new Point(image.ActualWidth/2,image.ActualHeight/2)):canvas.PointToScreen(new Point(centers[index],baseY-icon/2));
            var px=VisualTreeHelper.GetDpi(this).DpiScaleX;
            center.Y-=slide.Y*px;
            if(center.Y<=box.y+12||center.Y>GenieFrame.GetSystemMetrics(1)+10)return false;
            next=new GenieFrame(app,box,center,px*icon*dockScale.ScaleX,restoring);
            if(!next.Prepare())return false;
            remembered[w]=new LastFrame{pid=app.pid,rect=box};
            flight=next;next=null;
            if(!raised){
                liftForFlight=true;
                if(plateGlass!=null)plateGlass.Raise();
                Shell.SetWindowPos(h,(IntPtr)(-1),0,0,0,0,0x13);
                if(plateGlass!=null)plateGlass.Order();
            }
            AnimateFlight(flight);
            return true;
        }catch{if(flight!=null)EndFlight(false);return false;}
        finally{if(next!=null)next.Dispose();}
    }
    async void AnimateFlight(GenieFrame f){
        try{
            Action reveal=()=>Dispatcher.BeginInvoke(DispatcherPriority.Send,new Action(()=>{
                if(flight!=f||ending)return;
                int pid;WindowList.GetWindowThreadProcessId(f.source,out pid);
                if(pid==f.pid&&Shell.IsIconic(f.source))Status.FocusNow(f.source);
                f.revealed=true;
            }));
            bool ok=await Task.Factory.StartNew(()=>f.Play(reveal),System.Threading.CancellationToken.None,
                TaskCreationOptions.LongRunning,TaskScheduler.Default);
            if(ok&&flight==f&&f.reverse)await Task.Delay(105);
        }catch{}finally{if(flight==f)EndFlight(true);}
    }
    void EndFlight(bool complete){
        var f=flight;if(f==null)return;
        flight=null;
        f.Dispose();
        if(liftForFlight){
            liftForFlight=false;
            if(!raised){
                Shell.SetWindowPos(h,(IntPtr)(-2),0,0,0,0,0x13);
                if(plateGlass!=null)plateGlass.Lower();
                Sink();
            }
        }
        if(complete&&f.reverse&&!f.revealed){
            int pid;WindowList.GetWindowThreadProcessId(f.source,out pid);
            if(pid==f.pid&&Shell.IsIconic(f.source))Status.FocusNow(f.source);
        }
    }
}
