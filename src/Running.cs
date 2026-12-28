using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Linq;

class AppWindow {
    public IntPtr hwnd;
    public int pid;
    public string key,title,path,exe,appId;
    public bool minimized,background;
    public string Caption(){
        string t=title.Replace("&","&&").Replace("\t"," ").Replace("\r"," ").Replace("\n"," ");
        if(background)return "后台运行 · 点击打开";
        return (Shell.IsIconic(hwnd)?"[已最小化]  ":"")+ (t.Length>68?t.Substring(0,65)+"…":t);
    }
    public bool Valid(){
        int p;
        if(background){
            if(hwnd!=IntPtr.Zero){WindowList.GetWindowThreadProcessId(hwnd,out p);if(p!=pid)return false;}
            return path!=null&&String.Equals(path,WindowList.PathFor(pid),StringComparison.OrdinalIgnoreCase);
        }
        WindowList.GetWindowThreadProcessId(hwnd,out p);
        return p==pid&&Shell.IsWindowVisible(hwnd);
    }
    public void Activate(){
        if(!Valid())return;
        Dock.ExpectRestore(this);
        if(background)Residents.Open(this);else Status.Focus(hwnd);
    }
}
static class WindowList{
    [DllImport("user32.dll")] internal static extern int GetWindowThreadProcessId(IntPtr w,out int id);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w,StringBuilder s,int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out RectI r);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Pt p);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int id);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int v);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,int id);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder b,ref int len);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr w,int m,IntPtr wp,IntPtr lp,int flags,uint ms,out IntPtr value);
    [DllImport("user32.dll",EntryPoint="GetClassLongPtrW")] static extern IntPtr ClassData(IntPtr w,int index);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint PrivateExtractIcons(string file,int index,int width,int height, out IntPtr icon,out uint indexOut,uint n,uint flags);
    [StructLayout(LayoutKind.Sequential)]struct Pt{public int x,y;}
    [StructLayout(LayoutKind.Sequential)]struct RectI{public int x,y,r,b;}
    static readonly int own=Process.GetCurrentProcess().Id;
    public static readonly string[] keys={"@desktop","@apps","chrome","weixin","qqmusic","chatgpt","code","jianyingpro","steam","@downloads","@trash"};
    static readonly HashSet<string> ignore=new HashSet<string>{"islanddock","textinputhost","searchhost","startmenuexperiencehost","shellexperiencehost","lockapp","nvidia overlay","wallpaper32","wallpaper64","widgets","gamebarftserver","systemsettingsbroker","sihost","shellhost","applicationframehostdummy"};
    static string Class(IntPtr w){var s=new StringBuilder(180);GetClassName(w,s,s.Capacity);return s.ToString();}
    internal static string PathFor(int pid){
        var h=OpenProcess(0x1000,false,pid);if(h==IntPtr.Zero)return null;
        try{int len=2048;var s=new StringBuilder(len);return QueryFullProcessImageName(h,0,s,ref len)?s.ToString():null;}
        finally{CloseHandle(h);}
    }
    public static string Map(string exe){
        switch(exe){
            case "steamwebhelper":return "steam";
            case "wechat": case "wechatappex":return "weixin";
            case "qqmusicexternal":return "qqmusic";
        }
        return exe;
    }
    public static List<AppWindow> Read(bool includeBackground=true){
        var all=new List<AppWindow>();
        var paths=new Dictionary<int,string>();
        foreach(var x in Status.Windows()){
            try{
                var w=x.Key;int pid;GetWindowThreadProcessId(w,out pid);if(pid==own||pid<1)continue;
                int ex=Shell.GetWindowLong(w,-20);
                if((ex&0x40000)==0&&(Shell.GetWindow(w,4)!=IntPtr.Zero||(ex&0x8000000)!=0))continue;
                var c=Class(w);
                if(c=="Progman"||c=="WorkerW"||c=="Shell_TrayWnd"||c=="Shell_SecondaryTrayWnd"||c=="Windows.UI.Core.CoreWindow"&&Shell.GetWindow(w,4)!=IntPtr.Zero)continue;
                bool mini=Shell.IsIconic(w);RectI r;
                if(!mini&&GetWindowRect(w,out r)&&(r.r-r.x<20||r.b-r.y<16))continue;
                int appPid=pid;
                if(c=="ApplicationFrameWindow"){
                    IntPtr view=Shell.FindWindowEx(w,IntPtr.Zero,"Windows.UI.Core.CoreWindow",null);
                    if(view!=IntPtr.Zero)GetWindowThreadProcessId(view,out appPid);
                }
                string path;
                if(!paths.TryGetValue(appPid,out path)){path=PathFor(appPid);paths[appPid]=path;}
                string exe;
                if(path!=null)exe=Path.GetFileNameWithoutExtension(path);
                else using(var p=Process.GetProcessById(appPid))exe=p.ProcessName;
                string key=Map(exe.ToLowerInvariant()),appId=null;
                if(ignore.Contains(key)||key=="explorer"&&c!="CabinetWClass"&&c!="ExploreWClass"&&c!="ExplorerWClass")continue;
                if(c=="ApplicationFrameWindow"){
                    appId=Packaged.Id(w);
                    if(key=="applicationframehost"){
                        if(x.Value=="设置"||x.Value=="Settings")key="systemsettings";
                        else key=appId!=null?"uwp:"+appId:"frame:"+w.ToInt64();
                    }
                }
                all.Add(new AppWindow{hwnd=w,pid=pid,path=path,key=key,exe=exe,title=x.Value,minimized=mini,appId=appId});
            }catch{}
        }
        if(includeBackground)Residents.Merge(all);
        return all;
    }
    public static string Name(AppWindow app){
        if(app.key.StartsWith("uwp:")||app.key.StartsWith("frame:"))return app.title.Length>28?app.title.Substring(0,27)+"…":app.title;
        switch(app.key){
            case "explorer":return "文件资源管理器";
            case "windowsterminal":return "终端";
            case "msedge":return "Microsoft Edge";
            case "notepad":return "记事本";
            case "douyin":return "抖音";
            case "clash-verge":return "Clash Verge";
            case "systemsettings":return "设置";
            case "wallpaperui":return "Wallpaper Engine";
            case "applicationframehost":return "Windows 应用";
        }
        try{if(app.path!=null){
            var s=FileVersionInfo.GetVersionInfo(app.path).ProductName;
            if(!String.IsNullOrWhiteSpace(s)&&s.Length<=38&&!s.Contains("Windows®")&&!s.Contains("Electron"))return s;
        }}catch{}
        return app.exe;
    }
    static BitmapSource Bitmap(IntPtr icon){
        if(icon==IntPtr.Zero)return null;
        try{var b=Imaging.CreateBitmapSourceFromHIcon(icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());b.Freeze();return b;}
        catch{return null;}
    }
    internal static BitmapSource MusicIcon(string file){
        if(String.IsNullOrEmpty(file)||!File.Exists(file))return null;
        IntPtr icon=IntPtr.Zero;
        try{
            uint index;
            PrivateExtractIcons(file,0,256,256,out icon,out index,1,0);
            return Bitmap(icon);
        }catch{return null;}
        finally{if(icon!=IntPtr.Zero)DestroyIcon(icon);}
    }
    public static ImageSource Picture(AppWindow app){
        if(app.key=="qqmusic")return Art.Icon(4,Dock.actions[4]??app.path);
        BitmapSource b=Packaged.Icon(app.appId);
        try{
            IntPtr h=IntPtr.Zero;
            if(b==null&&app.path!=null&&!app.path.StartsWith(@"\\")&&app.exe!="ApplicationFrameHost"&&app.key!="explorer"){
                try{
                    uint idx;PrivateExtractIcons(app.path,0,96,96,out h,out idx,1,0);
                    b=Bitmap(h);
                }finally{if(h!=IntPtr.Zero)DestroyIcon(h);}
            }
            if(b==null&&app.hwnd!=IntPtr.Zero){
                SendMessageTimeout(app.hwnd,0x7f,(IntPtr)1,IntPtr.Zero,2,60,out h);b=Bitmap(h);
                if(b==null)b=Bitmap(ClassData(app.hwnd,-14));
                if(b==null)b=Bitmap(ClassData(app.hwnd,-34));
            }
        }catch{}
        var g=new DrawingGroup();
        using(var dc=g.Open()){
            dc.DrawRoundedRectangle(Art.G("FFFFFF","E0E5F0"),new Pen(Art.B("88FFFFFF"),.8),new Rect(0,0,64,64),15,15);
            if(b!=null)dc.DrawImage(b,new Rect(4,4,56,56));
            else if(app.key=="systemsettings"){
                var text=new FormattedText("\uE713",System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe Fluent Icons"),43,Art.B("2453A8"),1.5);
                dc.DrawText(text,new Point(32-text.Width/2,32-text.Height/2));
            }
            else if(app.exe=="ApplicationFrameHost"){
                for(int k=0;k<4;k++)dc.DrawRectangle(Art.B("1686E8"),null,new Rect(12+21*(k%2),12+21*(k/2),19,19));
            }else{
                string letter=app.exe.Substring(0,1).ToUpperInvariant();
                var text=new FormattedText(letter,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Semibold"),34,Art.B("2453A8"),1.5);
                dc.DrawText(text,new Point(32-text.Width/2,32-text.Height/2));
            }
        }
        g.Freeze();return new DrawingImage(g);
    }
    public static int Edge(IntPtr dock){
        Pt pos;RectI d,f;
        if(!GetCursorPos(out pos)||!GetWindowRect(dock,out d))return 0;
        if(pos.x<d.x+45||pos.x>d.r-45||pos.y>=d.b)return 0;
        if(pos.y<d.y+25)return 0;
        if(pos.y<d.b-4)return 1;
        if((GetAsyncKeyState(1)&0x8000)!=0)return 1;
        var front=GetForegroundWindow();
        if(front!=IntPtr.Zero&&front!=dock&&front!=Shell.GetShellWindow()&&GetWindowRect(front,out f)&&
           f.x<=0&&f.y<=0&&f.r>=GetSystemMetrics(0)&&f.b>=GetSystemMetrics(1)&&Class(front)!="WorkerW")return 0;
        return 2;
    }
}
class Slot{
    public string key,label;public int fixedId;
    public ImageSource image;
    public string launcher,iconPath;
    public List<AppWindow> windows=new List<AppWindow>();
    public Slot(int n,string path=null){key=WindowList.keys[n];label=Dock.labels[n];fixedId=n;image=Art.Icon(n,path??Dock.actions[n]);}
    public Slot(AppWindow w){key=w.key;label=key=="qqmusic"?Dock.labels[4]:WindowList.Name(w);fixedId=-1;image=WindowList.Picture(w);}
}

static class Residents{
    // Only user-facing launchers count. Helpers and tunnel services can
    // outlive the application, and should not keep its running dot alive.
    static readonly HashSet<string> known=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
        "weixin","wechat","wxwork","chatgpt","clash-verge","clash for windows","clash nyanpasu","flclash",
        "qq","qqmusic","cloudmusic","kugou","steam","telegram","discord","feishu","dingtalk",
        "tim","tencentmeeting","sparkle","v2rayn","obs64","bilibili","spotify","thunder","baidunetdisk","quarkclouddrive"
    };
    static readonly int session=Process.GetCurrentProcess().SessionId;
    static readonly Dictionary<string,AppWindow> seen=new Dictionary<string,AppWindow>();
    static System.Threading.Tasks.Task<List<AppWindow>> scan;
    static List<AppWindow> cached=new List<AppWindow>();
    [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr w,int how);
    internal static List<AppWindow> Read(){
        var result=new List<AppWindow>();
        var procs=Process.GetProcesses();
        foreach(var p in procs)using(p){
            try{
                string name=p.ProcessName;
                if(!known.Contains(name)||p.SessionId!=session)continue;
                string path=WindowList.PathFor(p.Id);
                if(String.IsNullOrEmpty(path)||!String.Equals(Path.GetFileNameWithoutExtension(path),name,StringComparison.OrdinalIgnoreCase))continue;
                string key=WindowList.Map(name.ToLowerInvariant());
                result.Add(new AppWindow{key=key,pid=p.Id,exe=name,path=path,background=true,title=name});
            }catch{}
        }
        return result.OrderBy(a=>a.pid).ToList();
    }
    internal static void Merge(List<AppWindow> list){
        if(scan==null||scan.IsCompleted){
            if(scan!=null){
                if(scan.Status==System.Threading.Tasks.TaskStatus.RanToCompletion)cached=scan.Result;
                else if(scan.IsFaulted)scan.Exception.Handle(e=>true);
            }
            scan=System.Threading.Tasks.Task.Run(()=>Read());
        }
        var active=new HashSet<string>(list.Select(a=>a.key));
        foreach(var a in list){
            if(a.path==null||a.appId!=null||a.key=="explorer"||a.key=="applicationframehost"||a.key=="systemsettings"||
               !String.Equals(a.key,a.exe,StringComparison.OrdinalIgnoreCase))continue;
            seen[a.key]=a;
        }
        foreach(var a in cached){
            if(active.Contains(a.key)||!a.Valid())continue;
            list.Add(a);active.Add(a.key);
        }
        foreach(var kv in seen.ToArray()){
            var a=kv.Value;
            int pid;WindowList.GetWindowThreadProcessId(a.hwnd,out pid);
            if(pid!=a.pid){seen.Remove(kv.Key);continue;}
            if(active.Contains(a.key)||known.Contains(a.exe)||Shell.IsWindowVisible(a.hwnd))continue;
            // For unknown applications require the exact previously visible
            // main window. Do not show arbitrary invisible helper windows.
            var b=new AppWindow{background=true,key=a.key,path=a.path,pid=a.pid,hwnd=a.hwnd,exe=a.exe,title=a.exe};
            if(b.Valid()){list.Add(b);active.Add(a.key);}
        }
    }
    // Weixin may create a fresh sign-in process when its shortcut is run
    // again. Prefer the original main frame, never a tray message window.
    static IntPtr WeixinFrame(AppWindow app){
        if(app.key!="weixin"||!String.Equals(app.exe,"Weixin",StringComparison.OrdinalIgnoreCase))return IntPtr.Zero;
        int steps=0;IntPtr match=IntPtr.Zero;
        var users=new HashSet<int>(cached.Where(p=>p.key=="weixin"&&String.Equals(p.path,app.path,StringComparison.OrdinalIgnoreCase)&&p.Valid()).Select(p=>p.pid));
        users.Add(app.pid);AppWindow previous;seen.TryGetValue(app.key,out previous);
        for(var w=Shell.GetTopWindow(IntPtr.Zero);w!=IntPtr.Zero&&steps++<3000;w=Shell.GetWindow(w,2)){
            int pid;WindowList.GetWindowThreadProcessId(w,out pid);
            if(!users.Contains(pid)||Shell.GetWindow(w,4)!=IntPtr.Zero||Shell.IsWindowVisible(w))continue;
            int style=Shell.GetWindowLong(w,-16);
            if((style&0xc70000)!=0xc70000||(Shell.GetWindowLong(w,-20)&0x8000080)!=0)continue;
            var name=new StringBuilder(100);GetClassNameW(w,name,name.Capacity);
            if(!name.ToString().StartsWith("Qt",StringComparison.Ordinal)||!name.ToString().EndsWith("QWindowIcon",StringComparison.Ordinal))continue;
            if(previous!=null&&previous.pid==pid&&previous.hwnd==w)return w;
            if(match==IntPtr.Zero)match=w;
        }
        return match;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int GetClassNameW(IntPtr w,StringBuilder name,int count);
    internal static void Open(AppWindow app){
        if(!app.Valid())return;
        var current=WindowList.Read(false).FirstOrDefault(a=>a.key==app.key&&a.Valid());
        if(current!=null){current.Activate();return;}
        if(app.hwnd!=IntPtr.Zero){
            ShowWindowAsync(app.hwnd,Shell.IsIconic(app.hwnd)?9:5);
            Shell.SetForegroundWindow(app.hwnd);return;
        }
        var wx=WeixinFrame(app);
        if(wx!=IntPtr.Zero&&ShowWindowAsync(wx,Shell.IsIconic(wx)?9:5)){
            Shell.SetForegroundWindow(wx);return;
        }
        int slot=Array.IndexOf(WindowList.keys,app.key);
        if(slot>=0&&File.Exists(Dock.actions[slot])){Shell.Open(Dock.actions[slot]);return;}
        if(app.key=="chatgpt"&&app.path.IndexOf(@"\WindowsApps\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0){
            Shell.Open(@"shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App");return;
        }
        if(app.key=="clash-verge"){
            string link=Shell.Desktop("Clash Verge",false);
            if(File.Exists(link)){Shell.Open(link);return;}
        }
        if(File.Exists(app.path)&&!app.path.StartsWith(@"\\")&&Path.GetExtension(app.path).Equals(".exe",StringComparison.OrdinalIgnoreCase))
            Shell.Open(app.path);
    }
}
