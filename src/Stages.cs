using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

partial class Dock {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int command);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,int fallback);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);

    const int overviewKey=0x711,stageKey=0x712;
    internal string overviewShortcut,stageShortcut;
    WindowDeck overview,strip;
    readonly DispatcherTimer stageTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(155)};
    internal bool Staging{get{return stageTimer.IsEnabled;}}
    void SetupDesktops(){
        if(RegisterHotKey(h,overviewKey,0x4003,0x26))overviewShortcut="Ctrl + Alt + ↑";
        else if(RegisterHotKey(h,overviewKey,0x4003,0x4D))overviewShortcut="Ctrl + Alt + M";
        else if(RegisterHotKey(h,overviewKey,0x4007,0x4D))overviewShortcut="Ctrl + Alt + Shift + M";
        if(RegisterHotKey(h,stageKey,0x4003,0x53))stageShortcut="Ctrl + Alt + S";
        else if(RegisterHotKey(h,stageKey,0x4007,0x53))stageShortcut="Ctrl + Alt + Shift + S";
        stageTimer.Tick+=delegate{StageTick();};
    }
    void DesktopKey(IntPtr key){
        if(ending||inMenu||pressed>=0||Finder.Busy)return;
        if(key==(IntPtr)overviewKey)Overview();
        if(key==(IntPtr)stageKey)ToggleStage();
    }
    void FinishDesktops(){
        if(overviewShortcut!=null)UnregisterHotKey(h,overviewKey);
        if(stageShortcut!=null)UnregisterHotKey(h,stageKey);
        if(overview!=null)overview.Close();
        StopStage();
    }
    ImageSource DeckIcon(AppWindow a){
        Slot slot=slots.FirstOrDefault(x=>x.key==a.key);
        return slot==null?AppIcons.Load(a.key,a.path,a.appId,a.hwnd):slot.image;
    }
    internal void Overview(){
        if(overview!=null){overview.Close();return;}
        if(strip!=null)strip.Hide();
        var view=new WindowDeck(false,(app,join)=>app.Activate(),DeckIcon);
        overview=view;
        view.Closed+=delegate{overview=null;};
        view.Present(WindowList.Read(false));
        view.Show();view.Activate();Shell.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(view).Handle);
    }
    // Track only minimizations initiated here. A window minimized by its user
    // is never added and will not be restored when this mode ends.
    readonly Dictionary<IntPtr,AppWindow> stageParked=new Dictionary<IntPtr,AppWindow>();
    readonly Dictionary<string,string> groups=new Dictionary<string,string>();
    readonly List<string> recent=new List<string>();
    string currentGroup,stripKey;
    IntPtr stageFront;
    long stageNext,stagePeek;
    string Group(string key){string g;return groups.TryGetValue(key,out g)?g:key;}
    internal bool HasGroup{get{return groups.Count>0;}}
    internal void Separate(){groups.Clear();stageFront=IntPtr.Zero;stripKey=null;}
    internal void ToggleStage(){
        if(Staging){StopStage();return;}
        if(overview!=null)overview.Close();
        strip=new WindowDeck(true,SelectStage,DeckIcon);
        stageTimer.Start();stageNext=0;StageTick();
    }
    static void RestoreParked(AppWindow a){
        // SW_SHOWNOACTIVATE preserves the previous zoom state without stealing focus.
        if(a.Valid()&&Shell.IsIconic(a.hwnd))ShowWindowAsync(a.hwnd,4);
    }
    void StopStage(){
        stageTimer.Stop();
        if(strip!=null){strip.Close();strip=null;}

        foreach(var item in stageParked.Values)RestoreParked(item);
        stageParked.Clear();recent.Clear();groups.Clear();
        stageFront=IntPtr.Zero;stripKey=currentGroup=null;stagePeek=0;
    }
    void SelectStage(AppWindow app,bool join){
        if(!Staging||!app.Valid())return;
        if(join&&currentGroup!=null){
            string old=Group(app.key);
            foreach(var key in groups.Keys.ToArray())if(groups[key]==old)groups[key]=currentGroup;
            groups[old]=currentGroup;groups[app.key]=currentGroup;
        }
        stageFront=IntPtr.Zero;stripKey=null;stagePeek=0;
        stageNext=DateTime.UtcNow.Ticks+TimeSpan.TicksPerMillisecond*260;
        strip.Hide();
        Dock.ExpectRestore(app);
        Status.FocusNow(app.hwnd);
    }
    bool StageCandidate(AppWindow app){
        var w=app.hwnd;
        return !app.background&&app.Valid()&&MonitorFromWindow(w,2)==MonitorFromWindow(h,2)&&
            (Shell.GetWindowLong(w,-20)&0x88)==0&&Shell.GetWindow(w,4)==IntPtr.Zero&&
            (Shell.GetWindowLong(w,-16)&0x20000)!=0&&IsWindowEnabled(w)&&!IsHungAppWindow(w);
    }
    void SwitchGroup(AppWindow active,List<AppWindow> apps){
        currentGroup=Group(active.key);
        recent.Remove(active.key);recent.Insert(0,active.key);
        foreach(var a in apps){
            var w=a.hwnd;
            AppWindow state;
            if(Group(a.key)==currentGroup){
                if(stageParked.TryGetValue(w,out state)){
                    stageParked.Remove(w);RestoreParked(state);
                }
                continue;
            }
            if(Shell.IsIconic(w)||w==FrontApp()||IsFullscreenApp(w)||!a.Valid())continue;
            if(ShowWindowAsync(w,7))stageParked[w]=a;
        }
    }
    void StageTick(){
        if(!Staging||strip==null)return;
        var front=FrontApp();
        if(overview!=null||launcher!=null||IsFullscreenApp(front)||ending){if(strip.IsVisible)strip.Hide();return;}
        long now=DateTime.UtcNow.Ticks;
        if((GetAsyncKeyState(1)&0x8000)!=0)return;
        if(now>=stageNext||stageFront!=front&&stageFront!=IntPtr.Zero){
            stageNext=now+TimeSpan.TicksPerMillisecond*780;
            var apps=WindowList.Read(false).Where(StageCandidate).ToList();
            foreach(var w in stageParked.Keys.ToArray())if(!stageParked[w].Valid()||!Shell.IsIconic(w))stageParked.Remove(w);
            recent.RemoveAll(k=>!apps.Any(a=>a.key==k));
            var active=apps.FirstOrDefault(a=>a.hwnd==front&&!a.minimized);
            if(active!=null&&front==FrontApp()){
                if(front!=stageFront||currentGroup!=Group(active.key)||apps.Any(a=>!a.minimized&&Group(a.key)!=currentGroup&&!stageParked.ContainsKey(a.hwnd)))
                    SwitchGroup(active,apps);
                stageFront=front;
            }else if(front!=stageFront)stageFront=front;
            var others=apps.Where(a=>active==null||Group(a.key)!=currentGroup)
                .OrderBy(a=>recent.Contains(a.key)?recent.IndexOf(a.key):int.MaxValue)
                .GroupBy(a=>Group(a.key)).Select(g=>g.First()).ToList();
            string key=String.Join("|",others.Select(a=>a.hwnd+":"+a.pid));
            if(key!=stripKey){
                stripKey=key;
                if(others.Count>0)strip.Present(others);
            }
        }
        EdgePoint pt;
        if(GetCursorPos(out pt)&&pt.x>=0&&pt.x<5&&pt.y>=0&&pt.y<GenieFrame.GetSystemMetrics(1))
            stagePeek=now+TimeSpan.TicksPerMillisecond*1150;
        GenieFrame.Box r;
        bool covers=GetWindowRect(front,out r)&&r.x<165*VisualTreeHelper.GetDpi(this).DpiScaleX&&r.r>0;
        bool show=!String.IsNullOrEmpty(stripKey)&&(!covers||strip.IsMouseOver||now<stagePeek);
        if(show&&!strip.IsVisible)strip.Show();
        else if(!show&&strip.IsVisible)strip.Hide();
    }
}
partial class IslandMenu {
    void DesktopActions(){
        if(dock==null)return;
        Link("调度中心"+"     "+dock.overviewShortcut,dock.Overview);
        Link((dock.Staging?"关闭":"开启")+"台前调度"+"     "+dock.stageShortcut,dock.ToggleStage);
        if(dock.HasGroup)Link("解散台前调度编组",dock.Separate);
        Rule();
    }
}