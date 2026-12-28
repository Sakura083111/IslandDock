using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;

static class Shell {
    [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] public static extern IntPtr FindWindowEx(IntPtr w, IntPtr after, string c, string t);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr w,int i);
    [DllImport("user32.dll")] public static extern IntPtr GetTopWindow(IntPtr w);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr w,int n);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int width,int height,int flags);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr w,int i);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr w,int i,int value);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr w,int msg,IntPtr wp,IntPtr lp,int flags,uint timeout,out IntPtr result);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool AppendMenu(IntPtr menu,int type,int id,string label);
    [DllImport("user32.dll")] static extern int TrackPopupMenu(IntPtr menu,int flags,int x,int y,int reserved,IntPtr w,IntPtr rect);
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    struct POINT{public int x,y;}
    internal static bool ScreenPointer(out Point position){
        POINT p;
        bool ok=GetCursorPos(out p);
        position=new Point(p.x,p.y);
        return ok;
    }
    static IntPtr View(){
        IntPtr view=FindWindowEx(GetShellWindow(),IntPtr.Zero,"SHELLDLL_DefView",null);
        for(IntPtr w=GetTopWindow(IntPtr.Zero);view==IntPtr.Zero && w!=IntPtr.Zero;w=GetWindow(w,2))
            view=FindWindowEx(w,IntPtr.Zero,"SHELLDLL_DefView",null);
        return view;
    }
    public static bool? Visible(){
        IntPtr view=View();
        if(view==IntPtr.Zero)return null;
        IntPtr lv=FindWindowEx(view,IntPtr.Zero,"SysListView32",null);
        if(lv==IntPtr.Zero)return null;
        return IsWindowVisible(lv);
    }
    public static bool Icons(bool show){
        bool? before=Visible();
        if(before==null)return false;
        if(before==show)return true;
        IntPtr result;
        SendMessageTimeout(View(),0x111,(IntPtr)0x7402,IntPtr.Zero,2,2000,out result);
        for(int i=0;i<16;i++){if(Visible()==show)return true;System.Threading.Thread.Sleep(40);}
        return false;
    }
    public static string root=AppDomain.CurrentDomain.BaseDirectory;
    static string hideBarFile=Path.Combine(root,"hide-taskbar");
    public static bool HideBar {get{return File.Exists(hideBarFile);}}
    public static void Taskbars(bool visible){
        foreach(string name in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
            IntPtr bar=IntPtr.Zero;
            while((bar=FindWindowEx(IntPtr.Zero,bar,name,null))!=IntPtr.Zero){
                if(IsWindowVisible(bar)!=visible)ShowWindow(bar,visible?4:0);
            }
        }
    }
    public static void SetBar(bool visible){
        if(visible){if(HideBar)File.Delete(hideBarFile);}
        else File.WriteAllText(hideBarFile,"1");
        Taskbars(visible);
    }
    public static string startup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"浮岛 Dock.lnk");
    public static string programs=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"浮岛 Dock");
    public static string Desktop(string item,bool shared){
        return Path.Combine(Environment.GetFolderPath(shared?Environment.SpecialFolder.CommonDesktopDirectory:Environment.SpecialFolder.DesktopDirectory),item+".lnk");
    }
    public static void Open(string target){
        try{
            if(target.StartsWith("shell:"))Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),target);
            else Process.Start(new ProcessStartInfo(target){UseShellExecute=true});
        }catch(Exception ex){MessageBox.Show("无法打开 "+target+"\n"+ex.Message,"浮岛 Dock");}
    }
    public static int Choose(IntPtr w,System.Collections.Generic.List<AppWindow> wins){
        POINT p;GetCursorPos(out p);
        IntPtr m=CreatePopupMenu();
        try{
            for(int i=0;i<wins.Count;i++)AppendMenu(m,0,i+1,wins[i].Caption());
            SetForegroundWindow(w);
            return TrackPopupMenu(m,0x100|0x20|4|2,p.x,p.y,0,w,IntPtr.Zero);
        }finally{DestroyMenu(m);}
    }
    public static int Menu(IntPtr w,Slot item,bool pinned,string updateLabel){
        POINT pt;GetCursorPos(out pt);
        IntPtr m=CreatePopupMenu();
        try{
            if(item!=null&&item.windows.Count>0){
                for(int i=0;i<item.windows.Count;i++)AppendMenu(m,0,100+i,item.windows[i].Caption());
                if(pinned&&item.key!="@desktop")AppendMenu(m,0,11,"打开快捷方式");
                AppendMenu(m,0x800,0,null);
            }
            if(item!=null&&item.key!="@apps"&&item.key!="@desktop")
                AppendMenu(m,0,15,pinned?"从常驻区移除":"固定到 Dock");
            AppendMenu(m,0,16,"添加常驻应用…");
            AppendMenu(m,0,17,"恢复默认常驻应用");
            AppendMenu(m,0x800,0,null);
            AppendMenu(m,0,1,Visible()==true?"隐藏桌面图标":"显示桌面图标");
            AppendMenu(m,0,7,HideBar?"恢复 Windows 任务栏":"隐藏 Windows 任务栏");
            AppendMenu(m,0,8,File.Exists(Dock.menuOff)?"显示顶部菜单栏":"隐藏顶部菜单栏");
            AppendMenu(m,0,9,"恢复小组件布局");
            AppendMenu(m,0,10,"恢复 Dock 默认排列");
            AppendMenu(m,Dock.Pinned?8:0,13,"常驻屏幕底部（最大化时缩小）");
            if(Dock.Pinned)AppendMenu(m,Dock.OverFull?0:8,14,"全屏自动隐藏（移到底边唤出）");
            AppendMenu(m,Dock.EffectsEnabled?8:0,12,"神奇效果（最小化与恢复）");
            AppendMenu(m,0,2,"打开桌面文件夹");
            AppendMenu(m,0,3,"所有应用");
            AppendMenu(m,0x800,0,null);
            AppendMenu(m,0,4,"小号图标"+(File.Exists(Path.Combine(root,"compact"))?"   ✓":""));
            AppendMenu(m,0,18,updateLabel);
            AppendMenu(m,0,5,"本次退出 Dock");
            AppendMenu(m,0,6,"还原桌面并关闭自启动…");
            SetForegroundWindow(w);
            return TrackPopupMenu(m,0x100|0x20|4|2,pt.x,pt.y,0,w,IntPtr.Zero);
        }finally{DestroyMenu(m);}
    }
}
