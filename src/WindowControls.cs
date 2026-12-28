using System.Runtime.InteropServices.ComTypes;
using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Runtime.InteropServices;

partial class IslandMenu {
    const int systemMenu=0x80000,captionStyle=0xc00000,frameBits=0xc40000;
    const int miniBox=0x20000,maxBox=0x10000;
    static readonly string noLights=Path.Combine(Shell.root,"no-window-lights");
    static readonly int myId=System.Diagnostics.Process.GetCurrentProcess().Id;
    [StructLayout(LayoutKind.Sequential)]struct Placement{
        public int size,flags,show,minX,minY,maxX,maxY;
        public RECT normal;
    }
    [DllImport("user32.dll")]static extern bool GetWindowPlacement(IntPtr w,ref Placement placement);
    [DllImport("user32.dll")]static extern bool SetWindowPlacement(IntPtr w,ref Placement placement);
    [DllImport("user32.dll")]static extern bool IsWindowEnabled(IntPtr w);
    [DllImport("user32.dll")]static extern bool IsHungAppWindow(IntPtr w);
    [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr w,ref CursorPoint p);
    [DllImport("user32.dll")]static extern bool PostMessageW(IntPtr w,int msg,IntPtr a,IntPtr b);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr w,StringBuilder s,int n);
    [DllImport("user32.dll")]static extern IntPtr SendMessageTimeoutW(IntPtr w,int msg,IntPtr a,IntPtr b,uint flags,int ms,out IntPtr result);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr w,int code,out RECT box,int cb);
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr w);
    static int Id(IntPtr w){int id;WindowList.GetWindowThreadProcessId(w,out id);return id;}
    static bool IsOurs(IntPtr w){return w!=IntPtr.Zero&&Id(w)==myId&&!Finder.Owns(w);}
    static IntPtr Packed(int x,int y){return (IntPtr)unchecked((int)((x&65535)|(y<<16)));}
    static bool FrameChange(IntPtr w){return Shell.SetWindowPos(w,IntPtr.Zero,0,0,0,0,0x37);}
    class BeforeFull{
        public int pid,bits;
        public Placement placement;
    }
    readonly Dictionary<IntPtr,BeforeFull> fullscreen=new Dictionary<IntPtr,BeforeFull>();
    IntPtr target,capHwnd,decorated,downWindow,lastRejected;
    int targetPid,decoratedPid;
    bool lightsOn=!File.Exists(noLights),inAction;
    Window header;
    TextBlock titleText;
    Border titleRoot;
    StackPanel menuLights,capLights;
    Popup choices=new Popup{StaysOpen=true,Placement=PlacementMode.Bottom,AllowsTransparency=true,VerticalOffset=4,PopupAnimation=PopupAnimation.Fade};
    Border greenHover,downDot;
    long greenTime,closeTime,recheck,fullCheck;
    static bool Candidate(IntPtr w){
        if(w==IntPtr.Zero||w==Shell.GetShellWindow()||!Shell.IsWindowVisible(w)||Shell.IsIconic(w)||!IsWindowEnabled(w)||
            IsOurs(w)||IsHungAppWindow(w)||(Shell.GetWindowLong(w,-20)&0x08000080)!=0)return false;
        if(Shell.GetWindow(w,4)!=IntPtr.Zero&&(Shell.GetWindowLong(w,-20)&0x40000)==0)return false;
        var c=new StringBuilder(100);GetClassName(w,c,c.Capacity);
        switch(c.ToString()){
            case "WorkerW":case "Progman":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":
            case "SHELLDLL_DefView":case "Windows.UI.Core.CoreWindow":case "#32770":case "#32768":return false;
        }
        RECT rect;return GetWindowRect(w,out rect)&&rect.r-rect.x>180&&rect.b-rect.y>75;
    }
    bool ValidTarget(IntPtr w){
        if(w==IntPtr.Zero||w!=target||Id(w)!=targetPid||!Candidate(w))return false;
        var active=GetForegroundWindow();
        return active!=IntPtr.Zero&&(active==w||active==handle||active==capHwnd||IsOurs(active));
    }
    void BuildControls(bool preview){
        menuLights=Lights();menuLights.Margin=new Thickness(0,0,8,0);left.Children.Insert(0,menuLights);
        menuLights.Visibility=lightsOn?Visibility.Visible:Visibility.Collapsed;
        if(!preview){menuLights.Opacity=.45;menuLights.IsHitTestVisible=false;}
        popup.Opened+=delegate{CloseChoices();};
    }
    StackPanel Lights(){
        var row=Row();
        string[] colors={"FF5F57","FEBC2E","28C840"};
        string[] gloss={"FF8881","FFD467","5ADC6A"};
        string[] labels={"关闭窗口","最小化","切换全屏，悬停或右键选择平铺或最大化"};
        for(int i=0;i<3;i++){
            int k=i;
            var item=new Border{Width=22,Height=23,Background=Brushes.Transparent,Cursor=Cursors.Hand,CornerRadius=new CornerRadius(5)};
            System.Windows.Automation.AutomationProperties.SetName(item,labels[k]);
            var shape=new System.Windows.Shapes.Path{Data=Geometry.Parse(i==0?"M3,3 L9,9 M3,9 L9,3":i==1?"M2,6 L10,6":"M2,2 L8,2 2,8 Z M10,10 L4,10 10,4 Z"),Width=12,Height=12,Stroke=i==2?null:Art.B("A425160E"),StrokeThickness=1.55,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Fill=i==2?Art.B("B4004412"):null,Opacity=0,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            var disc=new Border{Width=14,Height=14,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(.65),BorderBrush=Art.B("37000000"),Background=Art.G("FF"+gloss[i],"FF"+colors[i]),Child=shape,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            item.Child=disc;row.Children.Add(item);
            row.MouseEnter+=delegate{shape.Opacity=1;};row.MouseLeave+=delegate{shape.Opacity=0;};
            item.MouseLeftButtonDown+=(s,e)=>{
                e.Handled=true;
                if(!ValidTarget(target))return;
                downWindow=target;downDot=item;disc.Opacity=.72;
            };
            item.MouseLeave+=delegate{disc.Opacity=1;if(downDot==item)downDot=null;};
            item.MouseLeftButtonUp+=(s,e)=>{
                e.Handled=true;disc.Opacity=1;
                bool click=downDot==item&&target==downWindow;downDot=null;
                if(click)Command(k==2&&(Keyboard.Modifiers&ModifierKeys.Alt)!=0?3:k);
            };
            if(k==2){
                item.MouseEnter+=delegate{greenHover=item;greenTime=Millis()+365;};
                item.MouseRightButtonUp+=(s,e)=>{e.Handled=true;OpenChoices(item);};
            }else item.ToolTip=labels[k];
        }
        return row;
    }
    void CloseChoices(){choices.IsOpen=false;greenHover=null;greenTime=closeTime=0;}
    bool CanZoom(){return (Shell.GetWindowLong(target,-16)&maxBox)!=0||IsZoomed(target);}
    string ZoomText(){return IsZoomed(target)?"还原窗口":"最大化";}
    string FullText(){return (fullscreen.ContainsKey(target)||IsStudio(target)&&Dock.IsFullscreenApp(target))?"退出全屏":Dock.IsFullscreenApp(target)?"应用已全屏":"进入全屏";}
    void WindowCommands(){
        if(!ValidTarget(target))return;
        AddLayouts(body);
        if(fullscreen.ContainsKey(target)||IsStudio(target)||!Dock.IsFullscreenApp(target))Link(FullText(),()=>Command(2));
        if(CanZoom())Link(ZoomText(),()=>Command(3));
        if((Shell.GetWindowLong(target,-16)&miniBox)!=0)Link("最小化",()=>Command(1));
        Rule();
    }
    void OpenChoices(Border anchor){
        if(!ValidTarget(target)||popup.IsOpen)return;
        CollapsePod();
        var panel=new StackPanel{Width=236};
        AddLayouts(panel);
        for(int i=0;i<2;i++){
            int action=i+2;
            bool enabled=i==0?(fullscreen.ContainsKey(target)||IsStudio(target)||!Dock.IsFullscreenApp(target)):CanZoom();
            var text=Label(i==0?FullText():ZoomText(),13.6);
            var link=new Border{Height=34,Padding=new Thickness(13,0,8,0),Background=Brushes.Transparent,CornerRadius=new CornerRadius(7),Child=text,Opacity=enabled?1:.46};
            if(enabled){
                link.MouseEnter+=delegate{link.Background=Art.B("F12879EB");};
                link.MouseLeave+=delegate{link.Background=Brushes.Transparent;};
                link.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;Command(action);};
            }
            panel.Children.Add(link);
        }
        choices.PlacementTarget=anchor;choices.HorizontalOffset=-44;
        choices.Child=new Border{Child=panel,Padding=new Thickness(5),Background=Art.G("FA31333D","FC1C1D25"),BorderBrush=Art.B("67FFFFFF"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12)};
        choices.IsOpen=true;greenTime=0;greenHover=anchor;closeTime=Millis()+340;
    }
    void ChoiceTick(){
        if(greenHover==null)return;
        long now=Millis();
        if(!greenHover.IsVisible){CloseChoices();return;}
        if(choices.IsOpen){
            if(greenHover.IsMouseOver||choices.IsMouseOver||choices.Child.IsMouseOver)closeTime=now+275;
            else if(now>=closeTime)CloseChoices();
        }else if(!greenHover.IsMouseOver)CloseChoices();
        else if(greenTime!=0&&now>=greenTime)OpenChoices(greenHover);
    }
    void ToggleControls(){
        lightsOn=!lightsOn;
        if(lightsOn)File.Delete(noLights);else{File.WriteAllText(noLights,"1");ResetControls();}
        menuLights.Visibility=lightsOn?Visibility.Visible:Visibility.Collapsed;
    }
    readonly Dictionary<IntPtr,BeforeFull> studioState=new Dictionary<IntPtr,BeforeFull>();
    static bool IsStudio(IntPtr w){
        if(w==IntPtr.Zero)return false;
        var c=new StringBuilder(84);GetClassName(w,c,c.Capacity);
        if(!c.ToString().StartsWith("HwndWrapper[",StringComparison.Ordinal))return false;
        return String.Equals(Path.GetFileName(WindowList.PathFor(Id(w))),"devenv.exe",StringComparison.OrdinalIgnoreCase);
    }
    static bool NativeStudioToggle(IntPtr w,int pid){
        object dte=null;
        try{
            dte=VSLink.Instance(pid);
            if(dte==null||VSLink.MainId(dte)!=w.ToInt64()||Id(w)!=pid||!IsWindowVisibleForStudio(w))return false;
            VSLink.Toggle(dte);
            return true;
        }catch{return false;}
        finally{if(dte!=null&&Marshal.IsComObject(dte))Marshal.ReleaseComObject(dte);}
    }
    static bool IsWindowVisibleForStudio(IntPtr w){
        return Shell.IsWindowVisible(w)&&!Shell.IsIconic(w)&&IsWindowEnabled(w)&&!IsHungAppWindow(w);
    }
    void RestoreStudioPlacement(IntPtr w){
        BeforeFull old;
        if(!studioState.TryGetValue(w,out old))return;
        studioState.Remove(w);
        if(old.pid!=Id(w)||!IsWindowVisibleForStudio(w)||GetForegroundWindow()!=w)return;
        var p=old.placement;
        if(p.show==1||p.show==3)SetWindowPlacement(w,ref p);
    }
    async void StudioToggle(IntPtr w,bool maximize){
        var p=new Placement{size=Marshal.SizeOf(typeof(Placement))};
        if(!GetWindowPlacement(w,ref p))return;
        bool leaving=Dock.IsFullscreenApp(w);
        int pid=Id(w);
        inAction=true;
        try{
            bool sent=await System.Threading.Tasks.Task.Run(()=>NativeStudioToggle(w,pid));
            if(closed||!IsWindow(w)||Id(w)!=pid)return;
            if(!sent){Flash("请在 Visual Studio 按 Shift + Alt + Enter");return;}
            for(int i=0;i<25;i++){
                await System.Threading.Tasks.Task.Delay(80);
                if(closed||!IsWindow(w)||Id(w)!=pid)return;
                if(Dock.IsFullscreenApp(w)!=leaving){
                    if(!leaving)studioState[w]=new BeforeFull{pid=pid,placement=p};
                    else{
                        await System.Threading.Tasks.Task.Delay(220);
                        if(closed||Id(w)!=pid)return;
                        RestoreStudioPlacement(w);
                        if(maximize&&!IsZoomed(w)&&GetForegroundWindow()==w)PostMessageW(w,0x112,(IntPtr)0xf030,IntPtr.Zero);
                    }
                    return;
                }
            }
            Flash("请检查 Visual Studio 的全屏状态");
        }catch{if(!closed)Flash("请在 Visual Studio 按 Shift + Alt + Enter");}
        finally{inAction=false;}
    }

    void Command(int what){
        var w=target;
        CloseChoices();
        if(inAction||!ValidTarget(w))return;
        if((what==2||what==3&&Dock.IsFullscreenApp(w))&&IsStudio(w)){
            ReleaseCaption();StudioToggle(w,what==3);return;
        }
        inAction=true;
        try{
            ReleaseCaption();recheck=Millis()+380;
            bool ours=fullscreen.ContainsKey(w);
            if(what==2){
                if(ours)ExitFull(w);
                else if(!Dock.IsFullscreenApp(w))EnterFull(w);
                else Flash("请用应用原有方式退出全屏");
                return;
            }
            if(ours)ExitFull(w);
            if(what==3&&(!CanZoom()||(ours&&IsZoomed(w))))return;
            if(what==1&&(Shell.GetWindowLong(w,-16)&miniBox)==0)return;
            int action=what==0?0xF060:what==1?0xF020:IsZoomed(w)?0xF120:0xF030;
            if(!PostMessageW(w,0x112,(IntPtr)action,IntPtr.Zero))Flash("此窗口不允许控制");
            else if(action==0xF030)FitZoom(w);
        }finally{inAction=false;}
    }
    [DllImport("user32.dll")]static extern bool SystemParametersInfoW(int action,int size,out RECT area,int flags);
    // Some borderless frameworks maximize to the entire display. Constrain
    // only our own maximize requests, retaining the OS restore rectangle.
    async void FitZoom(IntPtr w){
        int pid=Id(w);
        foreach(int delay in new[]{36,80,155}){
            await System.Threading.Tasks.Task.Delay(delay);
            if(closed||!IsWindow(w)||Id(w)!=pid||Shell.IsIconic(w)||fullscreen.ContainsKey(w))return;
            if(!IsZoomed(w))continue;
            RECT raw,v,area;
            if(!GetWindowRect(w,out raw)||DwmGetWindowAttribute(w,9,out v,16)!=0||
                !SystemParametersInfoW(48,0,out area,0))return;
            if(v.x>1||v.r<GetSystemMetrics(0)-1||v.y>1||v.b<GetSystemMetrics(1)-1)return;
            int left=area.x+raw.x-v.x,top=area.y+raw.y-v.y;
            int width=area.r+raw.r-v.r-left,height=area.b+raw.b-v.b-top;
            if(width>200&&height>100)Shell.SetWindowPos(w,IntPtr.Zero,left,top,width,height,0x14);
        }
    }
    void EnterFull(IntPtr w){
        var p=new Placement{size=Marshal.SizeOf(typeof(Placement))};
        if(!GetWindowPlacement(w,ref p))return;
        int original=Shell.GetWindowLong(w,-16);
        var state=new BeforeFull{pid=Id(w),bits=original&frameBits,placement=p};
        fullscreen[w]=state;
        if(IsZoomed(w))Shell.ShowWindow(w,9);
        int style=Shell.GetWindowLong(w,-16);
        if((style&frameBits)!=0)Shell.SetWindowLong(w,-16,style&~frameBits);
        if(!Shell.SetWindowPos(w,IntPtr.Zero,0,0,GetSystemMetrics(0),GetSystemMetrics(1),0x34)){
            ExitFull(w);Flash("应用不支持此全屏模式");return;
        }
        fullCheck=Millis()+650;
    }
    void ExitFull(IntPtr w){
        BeforeFull info;
        if(!fullscreen.TryGetValue(w,out info))return;
        fullscreen.Remove(w);
        if(!IsWindow(w)||Id(w)!=info.pid)return;
        int style=Shell.GetWindowLong(w,-16);
        int original=(style&~frameBits)|info.bits;
        if(style!=original){Shell.SetWindowLong(w,-16,original);FrameChange(w);}
        var p=info.placement;
        if(Shell.IsIconic(w)){p.show=2;if(info.placement.show==3)p.flags|=2;}
        SetWindowPlacement(w,ref p);
        if(p.show==3)FitZoom(w);
    }

    void MakeHeader(){
        header=new Window{Title="浮岛 · 应用标题栏",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.Manual,ShowActivated=false,ShowInTaskbar=false,AllowsTransparency=true,Background=Brushes.Transparent,Width=420,Height=28,Left=-8000,Top=-8000,UseLayoutRounding=true};
        var line=new Grid();
        titleText=Label("",13,true);titleText.TextAlignment=TextAlignment.Center;titleText.Margin=new Thickness(87,0,87,0);
        line.Children.Add(titleText);capLights=Lights();capLights.HorizontalAlignment=HorizontalAlignment.Left;
        capLights.Margin=new Thickness(8,0,0,0);line.Children.Add(capLights);
        titleRoot=new Border{Child=line,Background=Art.G("FF40424C","FF2B2D36"),BorderThickness=new Thickness(0,0,0,.7),BorderBrush=Art.B("54202531")};
        header.Content=titleRoot;
        header.SourceInitialized+=delegate{capHwnd=Glass.Handle(header);};
        header.MouseLeftButtonDown+=(s,e)=>{
            if(e.Handled||capLights.IsMouseOver||!ValidTarget(decorated))return;
            if(e.ClickCount>=2){Command(3);return;}
            CursorPoint p;
            if(GetCursorPos(out p)){
                var w=decorated;ReleaseCaption();recheck=Millis()+350;
                PostMessageW(w,0xa1,(IntPtr)2,Packed(p.x,p.y));
            }
        };
        header.MouseRightButtonUp+=(s,e)=>{
            if(e.Handled||capLights.IsMouseOver||!ValidTarget(decorated))return;
            CursorPoint p;
            if(GetCursorPos(out p)){
                var w=decorated;ReleaseCaption();recheck=Millis()+900;
                PostMessageW(w,0xa5,(IntPtr)2,Packed(p.x,p.y));
            }
        };
        header.Show();
    }
    bool StandardHeader(IntPtr w,out RECT r){
        r=new RECT();
        int style=Shell.GetWindowLong(w,-16);
        if((style&captionStyle)!=captionStyle||(style&miniBox)==0||
            (style&systemMenu)==0&&w!=decorated)return false;
        if(DwmGetWindowAttribute(w,9,out r,16)!=0)return false;
        CursorPoint client=new CursorPoint();
        if(!ClientToScreen(w,ref client))return false;
        double dpi=GetDpiForWindow(handle)/96.0;
        int height=client.y-r.y;
        if(height<22*dpi||height>42*dpi||r.r-r.x<260*dpi||r.y<data.rect.b||
            r.x<0||r.r>GetSystemMetrics(0)||client.y>GetSystemMetrics(1))return false;
        r.b=client.y;
        if(decorated==w)return true;
        // A real non-client close button is required. Never patch a tab strip,
        // a custom client-side toolbar or an app that does not answer promptly.
        IntPtr hit;
        return SendMessageTimeoutW(w,0x84,IntPtr.Zero,Packed(r.r-(int)(23*dpi),r.y+height/2),2,45,out hit)!=IntPtr.Zero&&hit==(IntPtr)20;
    }
    void ReleaseCaption(){
        var w=decorated;
        if(w==IntPtr.Zero)return;
        decorated=IntPtr.Zero;
        if(header!=null)header.Hide();
        if(IsWindow(w)&&Id(w)==decoratedPid){
            int style=Shell.GetWindowLong(w,-16);
            if((style&systemMenu)==0){
                Shell.SetWindowLong(w,-16,style|systemMenu);
                FrameChange(w);
            }
        }
        if(titleText!=null)titleText.Text="";
    }
    bool DisplayCaption(IntPtr w){
        RECT r;
        if(Finder.Owns(w)||!StandardHeader(w,out r))return false;
        if(w!=decorated){
            if(header==null)MakeHeader();
            decorated=w;decoratedPid=Id(w);
            int style=Shell.GetWindowLong(w,-16);
            if(Shell.SetWindowLong(w,-16,style&~systemMenu)==0||!FrameChange(w)||
                (Shell.GetWindowLong(w,-16)&systemMenu)!=0||!StandardHeader(w,out r)){
                ReleaseCaption();return false;
            }
            if(!header.IsVisible)header.Show();
        }
        var title=new StringBuilder(300);GetWindowText(w,title,title.Capacity);
        string value=title.ToString();if(titleText.Text!=value)titleText.Text=value;
        bool max=IsZoomed(w);
        titleRoot.CornerRadius=max?new CornerRadius(0):new CornerRadius(8,8,0,0);
        RECT old;
        if(!GetWindowRect(capHwnd,out old)||old.x!=r.x||old.y!=r.y||old.r!=r.r||old.b!=r.b||(Shell.GetWindowLong(capHwnd,-20)&8)==0)
            if(!Shell.SetWindowPos(capHwnd,(IntPtr)(-1),r.x,r.y,r.r-r.x,r.b-r.y,0x50))return false;
        return true;
    }
    void TrackControls(IntPtr w,bool full){
        if(inAction||menuLights==null)return;
        if(fullscreen.Count!=0){
            foreach(var id in new List<IntPtr>(fullscreen.Keys))if(!IsWindow(id)||Id(id)!=fullscreen[id].pid)fullscreen.Remove(id);
        }
        if(!Candidate(w))w=IntPtr.Zero;
        if(studioState.Count!=0){
            foreach(var k in new List<IntPtr>(studioState.Keys))if(!IsWindow(k)||Id(k)!=studioState[k].pid)studioState.Remove(k);
            if(!full&&w!=IntPtr.Zero&&studioState.ContainsKey(w)&&GetForegroundWindow()==w)RestoreStudioPlacement(w);
        }
        if(full)lastRejected=IntPtr.Zero;
        if(w!=target||(w!=IntPtr.Zero&&Id(w)!=targetPid)){
            ReleaseCaption();CloseChoices();downDot=null;
            target=w;targetPid=w==IntPtr.Zero?0:Id(w);recheck=0;lastRejected=IntPtr.Zero;
            if(popup.IsOpen&&current!=null&&(current.Child==activeName||current==windowButton))popup.IsOpen=false;
            UpdateName();
            foreach(var id in new List<IntPtr>(untiled.Keys))
                if(!IsWindow(id)||Id(id)!=untiled[id].pid)untiled.Remove(id);
        }
        if(w!=IntPtr.Zero&&!full&&fullscreen.ContainsKey(w)&&Millis()>fullCheck){
            ExitFull(w);Flash("窗口已还原");
        }
        if(!lightsOn)return;
        if(lastRejected==w&&Millis()>=recheck)lastRejected=IntPtr.Zero;
        ChoiceTick();
        bool custom=false;
        if(w!=IntPtr.Zero&&!full&&Millis()>=recheck&&lastRejected!=w&&!popup.IsOpen&&!choices.IsOpen){
            if(decorated!=IntPtr.Zero||(GetAsyncKeyState(1)&0x8000)==0){
                custom=DisplayCaption(w);
                if(!custom){lastRejected=w;recheck=Millis()+1400;}
            }
        }else if(w!=IntPtr.Zero&&!full&&decorated==w)custom=true;
        if(!custom)ReleaseCaption();
        menuLights.Visibility=custom||Finder.Owns(w)?Visibility.Collapsed:Visibility.Visible;
        var row=custom?capLights:menuLights;
        row.Opacity=w==IntPtr.Zero?.42:1;
        row.IsHitTestVisible=w!=IntPtr.Zero;
        int style=w==IntPtr.Zero?0:Shell.GetWindowLong(w,-16);
        row.Children[1].Opacity=w!=IntPtr.Zero&&(style&miniBox)==0?.35:1;
    }
    void ResetControls(){
        CloseChoices();ReleaseCaption();
        foreach(var w in new List<IntPtr>(fullscreen.Keys))ExitFull(w);
        lastRejected=IntPtr.Zero;
    }
    void DisposeControls(){
        ResetControls();
        if(header!=null){header.Close();header=null;}
    }
}

public static class VSLink{
    [DllImport("ole32.dll")]static extern int GetRunningObjectTable(int flags,out IRunningObjectTable table);
    [DllImport("ole32.dll")]static extern int CreateBindCtx(int flags,out IBindCtx ctx);
    public static object Instance(int pid){
        IRunningObjectTable t=null;IBindCtx ctx=null;IEnumMoniker iter=null;
        try{
            if(GetRunningObjectTable(0,out t)!=0||CreateBindCtx(0,out ctx)!=0)return null;
            t.EnumRunning(out iter);
            var m=new IMoniker[1];
            while(iter.Next(1,m,IntPtr.Zero)==0){
                try{
                    string name;m[0].GetDisplayName(ctx,null,out name);
                    if(name.StartsWith("!VisualStudio.DTE.",StringComparison.OrdinalIgnoreCase)&&name.EndsWith(":"+pid,StringComparison.Ordinal)){
                        object dte;t.GetObject(m[0],out dte);return dte;
                    }
                }catch(COMException){}finally{Marshal.ReleaseComObject(m[0]);}
            }
        }finally{
            if(iter!=null)Marshal.ReleaseComObject(iter);if(ctx!=null)Marshal.ReleaseComObject(ctx);if(t!=null)Marshal.ReleaseComObject(t);
        }
        return null;
    }
    static object Property(object obj,string property){
        return obj.GetType().InvokeMember(property,System.Reflection.BindingFlags.GetProperty,null,obj,null);
    }
    public static void Toggle(object dte){
        dte.GetType().InvokeMember("ExecuteCommand",System.Reflection.BindingFlags.InvokeMethod,null,dte,new object[]{"View.FullScreen",""});
    }
    public static long MainId(object dte){
        var win=Property(dte,"MainWindow");
        try{return Convert.ToInt64(Property(win,"HWnd"));}finally{if(Marshal.IsComObject(win))Marshal.ReleaseComObject(win);}
    }
}
