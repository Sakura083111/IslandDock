using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Automation;

partial class Dock{
    readonly List<Slot> slots=new List<Slot>();
    readonly List<string> order=new List<string>();
    readonly Dictionary<string,Slot> builtins=new Dictionary<string,Slot>();
    static string sortFile=Path.Combine(Shell.root,"dock-order.txt");
    int pressed=-1,aim=-1,leaveTicks,edgeTicks;
    bool dragging,raised,ending;
    Point down;
    DispatcherTimer edgeTimer;
    int split;
    void InitializeSlots(){
        RestoreLayout();
        slots.AddRange(order.Where(builtins.ContainsKey).Select(k=>builtins[k]));
    }
    void WriteOrder(){
        var visible=new HashSet<string>(slots.Select(x=>x.key));
        int index=0;
        for(int i=0;i<order.Count;i++){
            if(visible.Contains(order[i]))order[i]=slots[index++].key;
        }
        SaveLayout();
    }
    void RefreshApps(){
        if(ending||inMenu||pressed>=0||flight!=null)return;
        ApplyWindows(WindowList.Read());
    }
    void ApplyWindows(List<AppWindow> found){
        TrackBounds(found);
        var running=found.GroupBy(x=>x.key).ToDictionary(g=>g.Key,g=>g.ToList());
        var old=slots.ToDictionary(x=>x.key);
        foreach(var group in running){
            if(!order.Contains(group.Key)){
                InsertBeforeUtilities(group.Key);
            }
            if(!old.ContainsKey(group.Key)&&!builtins.ContainsKey(group.Key))
                old.Add(group.Key,new Slot(group.Value[0]));
        }
        var next=new List<Slot>();
        foreach(var key in order){
            if(!builtins.ContainsKey(key)&&!running.ContainsKey(key))continue;
            var s=builtins.ContainsKey(key)?builtins[key]:old[key];
            List<AppWindow> win;s.windows=running.TryGetValue(key,out win)?win:new List<AppWindow>();
            next.Add(s);
        }
        if(!slots.SequenceEqual(next)){
            slots.Clear();slots.AddRange(next);Build();Place();
        }
        UpdateDots();
    }
    void UpdateDots(){
        for(int i=0;i<slots.Count;i++){
            var item=slots[i];var count=item.windows.Count;
            var dot=dots[i];bool minimized=count>0&&item.windows.All(x=>x.minimized);
            dot.Opacity=count==0?0:1;
            dot.Width=minimized?10:4.4;
            Canvas.SetLeft(dot,centers[i]-dot.Width/2);
            string caption=Caption(i);
            if(AutomationProperties.GetName(icons[i])!=caption)AutomationProperties.SetName(icons[i],caption);
            if(i==hover&&tag.Visibility==Visibility.Visible&&name.Text!=caption)PlaceTag(i);
        }
    }
    string Caption(int i){
        var item=slots[i];var count=item.windows.Count;
        string tail=count==1&&item.windows[0].background?"  ·  后台运行":count>1?"  ·  "+count+" 个窗口":count==1&&item.windows[0].minimized?"  ·  已最小化":"";
        return item.label+tail;
    }
    void PlaceTag(int active){
        name.Text=Caption(active);tag.Visibility=Visibility.Visible;
        tag.Measure(new Size(500,60));
        Canvas.SetTop(tag,baseY-icon*1.48-18-tag.DesiredSize.Height);
        PositionLabel(active);
    }
    void PositionLabel(int active){
        double center=centers[active]+motions[active].offset.X;
        Canvas.SetLeft(tag,Math.Max(4,Math.Min(Width-tag.DesiredSize.Width-4,center-tag.DesiredSize.Width/2)));
    }
    void LaunchBounce(Slot item){
        int index=slots.IndexOf(item);
        if(index<0||item.fixedId==0||item.fixedId==1||item.fixedId>=9||!SystemParameters.ClientAreaAnimation)return;
        var motion=new TranslateTransform();
        var transforms=((TransformGroup)icons[index].RenderTransform).Children;
        if(transforms.Count>2)transforms.RemoveAt(2);
        transforms.Add(motion);
        var a=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        double[] heights={0,-.39,0,-.13,0};
        int[] times={0,185,360,465,580};
        for(int j=0;j<times.Length;j++)
            a.KeyFrames.Add(new EasingDoubleKeyFrame(icon*heights[j],KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(times[j])),
                new QuadraticEase{EasingMode=j%2==1?EasingMode.EaseOut:EasingMode.EaseIn}));
        motion.BeginAnimation(TranslateTransform.YProperty,a);
    }
    void ActivateSlot(Slot item){
        var candidates=item.windows.Where(x=>x.Valid()).ToList();
        if(candidates.Count==0){
            Sink();LaunchBounce(item);LaunchPinned(item);
            return;
        }
        AppWindow selected=null;
        if(candidates.Count==1)selected=candidates[0];
        else{
            inMenu=true;
            try{
                int pick=Shell.Choose(h,candidates);
                if(pick>0&&pick<=candidates.Count)selected=candidates[pick-1];
            }finally{inMenu=false;}
        }
        Sink();
        if(selected!=null)selected.Activate();
    }
    void StartInput(){
        AcceptAppDrops();
        canvas.MouseLeftButtonDown+=(s,e)=>{if(settling)return;Press(e.GetPosition(canvas));if(pressed>=0){canvas.CaptureMouse();e.Handled=true;}};
        canvas.MouseMove+=(s,e)=>{Point p=e.GetPosition(canvas);if(pressed<0)Follow(p);else TrackDrag(p);};
        canvas.MouseLeave+=delegate{if(pressed<0)Magnify(-1);};
        canvas.MouseLeftButtonUp+=(s,e)=>{if(pressed>=0){Release(e.GetPosition(canvas));e.Handled=true;}};
        canvas.LostMouseCapture+=delegate{if(pressed>=0&&!settling)CancelDrag();};
        edgeTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(90)};
        edgeTimer.Tick+=delegate{
            if(ending||h==IntPtr.Zero||inMenu||pressed>=0||flight!=null)return;
            if(pinned){UpdatePin(false);return;}
            int state=WindowList.Edge(h);
            edgeTicks=state==2?edgeTicks+1:0;
            if(!raised&&edgeTicks==2){
                raised=true;leaveTicks=0;
                if(plateGlass!=null)plateGlass.Raise();
                Shell.SetWindowPos(h,(IntPtr)(-1),0,0,0,0,0x13);
                if(plateGlass!=null)plateGlass.Order();
            }
            if(raised){if(state==0){if(++leaveTicks>=4)Sink();}else leaveTicks=0;}
        };
    }
    void Press(Point p){
        if(inMenu||pressed>=0)return;
        pressed=Index(p);if(pressed<0)return;
        StopTracking();
        aim=pressed;down=p;
    }
    // Distance from the glass edge in Dock coordinates. Hysteresis prevents flicker.
    internal static bool Away(Point p,Rect bar,bool outside){
        double dx=Math.Max(0,Math.Max(bar.Left-p.X,p.X-bar.Right));
        double dy=Math.Max(0,Math.Max(bar.Top-p.Y,p.Y-bar.Bottom));
        return dx*dx+dy*dy>=(outside?36*36:60*60);
    }
    Window lift;
    Border prompt;
    ScaleTransform zoom;
    Point cursor;
    double lx,ly,vx,vy,factor,vf;
    bool away,settling,removing;
    long dragFrame,dropTime;
    void TrackDrag(Point p){
        if(pressed<=1||settling)return;
        if(!dragging){
            if((p-down).Length<6)return;
            dragging=true;
            BeginLift();
        }
        cursor=p;
        var bar=new Rect(Canvas.GetLeft(plate),Canvas.GetTop(plate),plate.Width,plate.Height);
        away=Away(p,bar,away);
        prompt.Visibility=away&&CanUnpin()?Visibility.Visible:Visibility.Hidden;
        int nearest=pressed;
        if(!away){
            for(int i=2;i<slots.Count;i++)
                if(Math.Abs(p.X-centers[i])<Math.Abs(p.X-centers[nearest]))nearest=i;
        }
        ShiftTo(nearest,false);
    }
    bool CanUnpin(){
        string key=slots[pressed].key;
        return !key.StartsWith("@")&&builtins.ContainsKey(key);
    }
    void ShiftTo(int nearest,bool closeGap){
        if(aim==nearest&&!closeGap)return;
        aim=nearest;
        for(int i=0;i<slots.Count;i++){
            if(i==pressed)continue;
            int dst=i;
            if(aim<pressed&&i>=aim&&i<pressed)dst++;
            if(aim>pressed&&i>pressed&&i<=aim)dst--;
            double shift=closeGap?(i<pressed?step/2:-step/2):centers[dst]-centers[i];
            Move(motions[i].offset,TranslateTransform.XProperty,shift);
        }
    }
    void BeginLift(){
        var m=motions[pressed];
        factor=m.scale.ScaleX;lx=centers[pressed]+m.offset.X;ly=baseY+m.offset.Y-icon*factor/2;
        vx=vy=vf=0;away=removing=false;
        StartDragMotion();
        var face=new Image{Source=icons[pressed].Source,Width=icon,Height=icon,Effect=Shadow(6,3,.38),
            RenderTransformOrigin=new Point(.5,.5),RenderTransform=zoom=new ScaleTransform(factor,factor)};
        RenderOptions.SetBitmapScalingMode(face,BitmapScalingMode.HighQuality);
        prompt=new Border{Background=Art.B("EE22232A"),CornerRadius=new CornerRadius(12),
            Padding=new Thickness(12,5,12,5),HorizontalAlignment=HorizontalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Top,Visibility=Visibility.Hidden,
            Child=new TextBlock{Text="−  松开取消常驻",Foreground=Brushes.White,FontSize=13}};
        var surface=new Grid();
        surface.Children.Add(face);surface.Children.Add(prompt);
        if(dots[pressed].Opacity>0)surface.Children.Add(new Border{Background=Brushes.White,
            Width=dots[pressed].Width,Height=4,CornerRadius=new CornerRadius(2),
            Margin=new Thickness(0,icon*1.22+11,0,0)});
        lift=new Window{Width=168,Height=168,WindowStyle=WindowStyle.None,AllowsTransparency=true,
            Background=Brushes.Transparent,Topmost=true,ShowActivated=false,ShowInTaskbar=false,
            ResizeMode=ResizeMode.NoResize,IsHitTestVisible=false,Content=surface};
        lift.SourceInitialized+=delegate{
            var handle=new System.Windows.Interop.WindowInteropHelper(lift).Handle;
            Shell.SetWindowLong(handle,-20,Shell.GetWindowLong(handle,-20)|0x080000A0);
        };
        PlaceLift();lift.Show();
        icons[pressed].Visibility=dots[pressed].Visibility=Visibility.Hidden;
        dragFrame=System.Diagnostics.Stopwatch.GetTimestamp();
        CompositionTarget.Rendering+=RenderLift;
    }
    void PlaceLift(){
        var origin=canvas.TranslatePoint(new Point(lx,ly),this);
        lift.Left=Left+origin.X-84;lift.Top=Top+origin.Y-84;
    }
    void RenderLift(object sender,EventArgs e){
        if(lift==null)return;
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        double freq=System.Diagnostics.Stopwatch.Frequency;
        double dt=Math.Min(.05,(now-dragFrame)/freq);
        dragFrame=now;
        if(!settling&&(GetAsyncKeyState(27)&0x8000)!=0){CancelDrag();return;}
        double elapsed=(now-dropTime)/freq;
        double rate=settling?42:108;
        if(!removing){
            Ease(ref lx,ref vx,settling?centers[aim]:cursor.X,rate,dt);
            Ease(ref ly,ref vy,settling?baseY-icon/2:cursor.Y-9,rate,dt);
        }
        Ease(ref factor,ref vf,removing?.18:settling?1:away?.96:1.17,32,dt);
        zoom.ScaleX=zoom.ScaleY=factor;
        if(removing)lift.Opacity=Math.Max(0,1-elapsed/.16);
        PlaceLift();
        if(settling&&elapsed>=.19)EndLift();
    }
    void Release(Point p){
        if(pressed<0||settling)return;
        if(dragging){
            TrackDrag(p);
            Settle(false);return;
        }
        int from=pressed;pressed=-1;
        if(canvas.IsMouseCaptured)canvas.ReleaseMouseCapture();
        int index=Index(p);Magnify(-1);
        if(index==from)ActivateSlot(slots[from]);
    }
    void Settle(bool cancel){
        settling=true;
        if(canvas.IsMouseCaptured)canvas.ReleaseMouseCapture();
        prompt.Visibility=Visibility.Hidden;
        var item=slots[pressed];
        if(cancel||away)ShiftTo(pressed,false);
        if(!cancel&&away&&CanUnpin()){
            builtins.Remove(item.key);
            removing=item.windows.Count==0;
            if(removing)ShiftTo(pressed,true);
            SaveLayout();
        }else if(aim!=pressed){
            slots.RemoveAt(pressed);slots.Insert(aim,item);WriteOrder();
        }
        vx=vy=0;dropTime=System.Diagnostics.Stopwatch.GetTimestamp();
    }
    void EndLift(){
        CompositionTarget.Rendering-=RenderLift;
        if(lift!=null){lift.Close();lift=null;}
        if(removing)slots.RemoveAt(pressed);
        pressed=-1;dragging=settling=removing=false;
        if(!ending){Build();Place();}
    }
    void CancelDrag(){
        if(settling)return;
        if(dragging)Settle(true);
        else{pressed=-1;Magnify(-1);}
    }
    void ResetOrder(){
        order.Clear();
        AddDefaultsInOrder();
        foreach(var s in slots)if(!order.Contains(s.key))InsertBeforeUtilities(s.key);
        slots.Sort((a,b)=>order.IndexOf(a.key).CompareTo(order.IndexOf(b.key)));
        WriteOrder();Build();Place();UpdateDots();
    }
}
