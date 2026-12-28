using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

partial class IslandMenu {
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo {
        public int size;
        public RECT screen,work;
        public int flags;
    }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr w,int flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr monitor,ref MonitorInfo info);
    readonly Dictionary<IntPtr,BeforeFull> untiled=new Dictionary<IntPtr,BeforeFull>();
    static readonly string[] layouts={"左半屏","右半屏","上半屏","下半屏","左上角","右上角","左下角","右下角"};

    // Keep fractional edges shared, including on odd-sized monitors to the left of primary.
    static RECT Region(RECT a,int n){
        int x=a.x+(a.r-a.x)/2,y=a.y+(a.b-a.y)/2;
        if(n==0||n==4||n==6)a.r=x;
        if(n==1||n==5||n==7)a.x=x;
        if(n==2||n==4||n==5)a.b=y;
        if(n==3||n==6||n==7)a.y=y;
        return a;
    }
    bool Resizable(IntPtr w){
        return ValidTarget(w)&&(Shell.GetWindowLong(w,-16)&0x40000)!=0&&
            !fullscreen.ContainsKey(w)&&!Dock.IsFullscreenApp(w);
    }
    void ArrangeTarget(IntPtr w,int pid,int n){
        CloseChoices();popup.IsOpen=false;
        if(pid!=targetPid||!Resizable(w))return;
        ReleaseCaption();recheck=Millis()+380;
        BeforeFull previous;
        if(n<0){
            if(untiled.TryGetValue(w,out previous)&&previous.pid==pid&&SetWindowPlacement(w,ref previous.placement))
                untiled.Remove(w);
            else Flash("无法恢复窗口");
            return;
        }
        var info=new MonitorInfo{size=Marshal.SizeOf(typeof(MonitorInfo))};
        var initial=new Placement{size=Marshal.SizeOf(typeof(Placement))};
        if(!GetMonitorInfoW(MonitorFromWindow(w,2),ref info)||!GetWindowPlacement(w,ref initial))return;
        var box=Region(info.work,n);
        if(box.r-box.x<200||box.b-box.y<110){Flash("可用空间不足");return;}
        if(IsZoomed(w))Shell.ShowWindow(w,9);
        RECT raw,frame;
        if(GetWindowRect(w,out raw)){
            if(DwmGetWindowAttribute(w,9,out frame,16)!=0)frame=raw;
            int x=box.x+raw.x-frame.x,y=box.y+raw.y-frame.y;
            if(Shell.SetWindowPos(w,IntPtr.Zero,x,y,box.r+raw.r-frame.r-x,box.b+raw.b-frame.b-y,0x14)){
                if(!untiled.TryGetValue(w,out previous)||previous.pid!=pid)
                    untiled[w]=new BeforeFull{pid=pid,placement=initial};
                return;
            }
        }
        SetWindowPlacement(w,ref initial);Flash("此窗口不支持平铺");
    }
    void AddLayouts(StackPanel panel){
        IntPtr w=target;int pid=targetPid;
        if(!Resizable(w))return;
        var heading=Label("移动与调整大小",12,true);
        heading.Margin=new Thickness(10,6,0,5);heading.Opacity=.72;
        panel.Children.Add(heading);
        var grid=new UniformGrid{Columns=4,Margin=new Thickness(2,0,2,3)};
        for(int i=0;i<layouts.Length;i++){
            int n=i;
            var box=Region(new RECT{r=28,b=20},i);
            var face=new Canvas{Width=28,Height=20};
            var fill=new Border{Width=box.r-box.x,Height=box.b-box.y,Background=Art.B("FF68B9FF"),CornerRadius=new CornerRadius(2)};
            Canvas.SetLeft(fill,box.x);Canvas.SetTop(fill,box.y);face.Children.Add(fill);
            var button=ActionTile(new Border{Child=face,Padding=new Thickness(2),CornerRadius=new CornerRadius(5),
                Background=Art.B("24FFFFFF"),BorderBrush=Art.B("92FFFFFF"),BorderThickness=new Thickness(1),
                HorizontalAlignment=HorizontalAlignment.Center},()=>ArrangeTarget(w,pid,n));
            button.ToolTip=layouts[i];ToolTipService.SetInitialShowDelay(button,160);
            System.Windows.Automation.AutomationProperties.SetName(button,layouts[i]);
            grid.Children.Add(button);
        }
        panel.Children.Add(grid);
        BeforeFull saved;
        if(untiled.TryGetValue(w,out saved)&&saved.pid==pid)
            panel.Children.Add(ActionTile(Label("恢复平铺前的位置",13),()=>ArrangeTarget(w,pid,-1)));
        panel.Children.Add(new Border{Height=1,Margin=new Thickness(8,3,8,4),Background=Art.B("30FFFFFF")});
    }
    readonly TextBlock activeName=Label("桌面",14,true);
    void UpdateName(){
        string value=dock==null||target==IntPtr.Zero?null:dock.AppLabel(target,targetPid);
        if(value==null&&target!=IntPtr.Zero){
            try{using(var p=System.Diagnostics.Process.GetProcessById(targetPid))value=p.ProcessName;}
            catch(NotSupportedException){}catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        activeName.Text=String.IsNullOrWhiteSpace(value)?"桌面":value;
        activeName.ToolTip=activeName.Text;
    }
    void ActiveMenu(){
        if(!ValidTarget(target)){Go();return;}
        var w=target;int pid=targetPid;
        Begin(236);WindowCommands();
        Link("关闭当前窗口",()=>{if(targetPid==pid&&ValidTarget(w))Command(0);});
        End();
    }
}
partial class Dock {
    internal string AppLabel(IntPtr handle,int pid){
        foreach(var slot in slots)foreach(var win in slot.windows)
            if(win.hwnd==handle&&win.pid==pid)return slot.key=="explorer"?"文件资源管理器":slot.label;
        return null;
    }
}