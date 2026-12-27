using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
        for(int i=0;i<WindowList.keys.Length;i++){
            var s=new Slot(i);builtins.Add(s.key,s);slots.Add(s);
        }
        try{
            if(File.Exists(sortFile))foreach(string key in File.ReadLines(sortFile).Take(512))
                if(key.Length>0&&key.Length<200&&!order.Contains(key))order.Add(key);
        }catch{}
        foreach(var s in slots)if(!order.Contains(s.key))order.Add(s.key);
        slots.Sort((a,b)=>order.IndexOf(a.key).CompareTo(order.IndexOf(b.key)));
    }
    void WriteOrder(){
        string tmp=sortFile+".new";
        try{
            var keep=new HashSet<string>(slots.Select(x=>x.key));
            int index=0;
            for(int i=0;i<order.Count;i++)if(keep.Contains(order[i]))order[i]=slots[index++].key;
            File.WriteAllLines(tmp,order);
            if(File.Exists(sortFile))File.Replace(tmp,sortFile,null);else File.Move(tmp,sortFile);
        }catch{MessageBox.Show("图标位置已调整，但本次未能保存排列。","浮岛 Dock");}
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
                int i=order.IndexOf("@downloads");
                order.Insert(i<0?order.Count:i,group.Key);
            }
            if(!old.ContainsKey(group.Key))old.Add(group.Key,new Slot(group.Value[0]));
        }
        var next=new List<Slot>();
        foreach(var key in order){
            if(!builtins.ContainsKey(key)&&!running.ContainsKey(key))continue;
            var s=old[key];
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
    void ActivateSlot(Slot item){
        var candidates=item.windows.Where(x=>x.Valid()).ToList();
        if(candidates.Count==0){
            Sink();if(item.fixedId>=0)Shell.Open(actions[item.fixedId]);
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
        canvas.MouseLeftButtonDown+=(s,e)=>{Press(e.GetPosition(canvas));if(pressed>=0){canvas.CaptureMouse();e.Handled=true;}};
        canvas.MouseMove+=(s,e)=>{Point p=e.GetPosition(canvas);if(pressed<0)Follow(p);else TrackDrag(p);};
        canvas.MouseLeave+=delegate{if(pressed<0)Magnify(-1);};
        canvas.MouseLeftButtonUp+=(s,e)=>{if(pressed>=0){Release(e.GetPosition(canvas));e.Handled=true;}};
        canvas.LostMouseCapture+=delegate{if(pressed>=0)CancelDrag();};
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
    void TrackDrag(Point p){
        if(pressed<0)return;
        if(!dragging){
            if(Math.Abs(p.X-down.X)<6&&Math.Abs(p.Y-down.Y)<6)return;
            dragging=true;StartDragMotion();
            Panel.SetZIndex(icons[pressed],50);icons[pressed].Cursor=Cursors.SizeAll;
            Panel.SetZIndex(dots[pressed],51);
        }
        int nearest=0;
        for(int i=1;i<slots.Count;i++)if(Math.Abs(p.X-centers[i])<Math.Abs(p.X-centers[nearest]))nearest=i;
        if(nearest!=aim){
            aim=nearest;
            for(int i=0;i<slots.Count;i++){
                if(i==pressed)continue;
                int dst=i;
                if(aim<pressed&&i>=aim&&i<pressed)dst++;
                if(aim>pressed&&i>pressed&&i<=aim)dst--;
                var tr=(TranslateTransform)((TransformGroup)icons[i].RenderTransform).Children[1];
                Move(tr,TranslateTransform.XProperty,centers[dst]-centers[i]);
            }
        }
        var gr=(TransformGroup)icons[pressed].RenderTransform;
        var pos=(TranslateTransform)gr.Children[1];var size=(ScaleTransform)gr.Children[0];
        pos.BeginAnimation(TranslateTransform.XProperty,null);pos.BeginAnimation(TranslateTransform.YProperty,null);
        pos.X=Math.Max(icon*.65,Math.Min(Width-icon*.65,p.X))-centers[pressed];
        pos.Y=Math.Max(-55,Math.Min(5,p.Y-down.Y-11));
        size.BeginAnimation(ScaleTransform.ScaleXProperty,null);size.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        size.ScaleX=size.ScaleY=1.17;
    }
    void Release(Point p){
        int from=pressed,to=aim;if(from<0)return;
        bool changed=dragging;pressed=-1;dragging=false;
        if(canvas.IsMouseCaptured)canvas.ReleaseMouseCapture();
        if(changed){
            if(from!=to){
                var item=slots[from];slots.RemoveAt(from);slots.Insert(to,item);WriteOrder();
            }
            Build();Place();UpdateDots();return;
        }
        int index=Index(p);Magnify(-1);
        if(index==from)ActivateSlot(slots[from]);
    }
    void CancelDrag(){pressed=-1;dragging=false;Build();Place();UpdateDots();}
    void ResetOrder(){
        order.Clear();order.AddRange(WindowList.keys);
        foreach(var s in slots)if(!order.Contains(s.key))order.Insert(order.IndexOf("@downloads"),s.key);
        slots.Sort((a,b)=>order.IndexOf(a.key).CompareTo(order.IndexOf(b.key)));
        WriteOrder();Build();Place();UpdateDots();
    }
}
