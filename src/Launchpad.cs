using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

partial class Dock {
    Launchpad launcher;
    internal void OpenLaunchpad(){
        if(launcher!=null){launcher.Close();return;}
        if(overview!=null)overview.Close();
        var pad=new Launchpad(slots.Select(s=>s.label).ToArray());
        pad.dock=this;launcher=pad;
        pad.Closed+=delegate{launcher=null;};
        pad.Show();pad.Activate();Shell.SetForegroundWindow(new WindowInteropHelper(pad).Handle);
    }
}

sealed partial class Launchpad:Window {
    static readonly string path=Path.Combine(Shell.root,"launchpad.json");
    static readonly Dictionary<string,ImageSource> cache=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
    static List<LaunchApp> previous;
    readonly string[] pins;
    static DateTime refreshed;
    readonly Canvas scene=new Canvas{Background=Brushes.Transparent};
    readonly Canvas cells=new Canvas{Background=Brushes.Transparent};
    readonly Canvas overlay=new Canvas{IsHitTestVisible=false};
    readonly TextBox search=Input(15),folderName=Input(25);
    readonly TextBlock hint=Label("搜索应用",15),note=Label("正在读取应用…",13);
    readonly StackPanel pages=new StackPanel{Orientation=Orientation.Horizontal};
    readonly Border searchFrame=new Border(),folderFrame=new Border();
    readonly List<Border> tiles=new List<Border>();
    readonly Dictionary<string,List<Image>> visible=new Dictionary<string,List<Image>>(StringComparer.OrdinalIgnoreCase);
    readonly DispatcherTimer edge=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(575)};
    LaunchLayout layout;
    LaunchSlot folder,pressed,over;
    List<LaunchSlot> current;
    int page,homePage,columns,rows,capacity,selected,turn,insert;
    double cellWidth,cellHeight,iconSize;
    bool dragging,combine,outside,closing,ready,writing,renaming;
    volatile bool stopped;
    Point down;
    Border ghost;
    readonly Border marker=new Border{Background=Art.B("C1EBFF"),CornerRadius=new CornerRadius(2),Width=3,Visibility=Visibility.Collapsed};
    static TextBlock Label(string text,double size){
        return new TextBlock{Text=text,Foreground=Brushes.White,FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),
            FontSize=size,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis,Effect=new DropShadowEffect{ShadowDepth=1,BlurRadius=5,Opacity=.65}};
    }
    static TextBox Input(double size){
        return new TextBox{FontSize=size,Background=Brushes.Transparent,Foreground=Brushes.White,
            BorderThickness=new Thickness(0),CaretBrush=Brushes.White,VerticalContentAlignment=VerticalAlignment.Center,
            HorizontalContentAlignment=HorizontalAlignment.Center,Padding=new Thickness(0),MaxLength=80};
    }
    static void At(UIElement element,double x,double y){Canvas.SetLeft(element,x);Canvas.SetTop(element,y);}
    internal Launchpad(string[] order){
        pins=order;
        var a=SystemParameters.WorkArea;
        Width=a.Width;Height=a.Height;Left=a.Left;Top=a.Top;
        Title="浮岛 · 启动台";WindowStartupLocation=WindowStartupLocation.Manual;
        ResizeMode=ResizeMode.NoResize;WindowStyle=WindowStyle.None;Topmost=true;ShowInTaskbar=false;
        UseLayoutRounding=true;Background=Art.G("FF2E4361","FF171D30",65);Content=scene;
        SourceInitialized+=delegate{
            var hwnd=new WindowInteropHelper(this).Handle;
            if(!SystemParameters.HighContrast&&Glass.Apply(hwnd,0x65342A22)){
                HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor=Colors.Transparent;
                Background=Art.G("69344156","9B111929",67);
            }
        };
        scene.Children.Add(folderFrame);scene.Children.Add(cells);scene.Children.Add(searchFrame);
        scene.Children.Add(folderName);scene.Children.Add(pages);scene.Children.Add(note);scene.Children.Add(overlay);
        SetupPicker();
        overlay.Children.Add(marker);
        searchFrame.Width=260;searchFrame.Height=35;searchFrame.Background=Art.B("22000000");
        searchFrame.CornerRadius=new CornerRadius(12);searchFrame.BorderThickness=new Thickness(1);searchFrame.BorderBrush=Art.B("66FFFFFF");
        var field=new Grid();searchFrame.Child=field;
        var magnify=Label("\uE721",15);magnify.FontFamily=new FontFamily("Segoe MDL2 Assets");
        magnify.HorizontalAlignment=HorizontalAlignment.Left;magnify.Margin=new Thickness(12,0,0,0);
        hint.Opacity=.76;hint.IsHitTestVisible=false;
        field.Children.Add(magnify);field.Children.Add(hint);field.Children.Add(search);
        search.Margin=new Thickness(34,0,34,0);
        System.Windows.Automation.AutomationProperties.SetName(search,"搜索应用");
        search.TextChanged+=delegate{
            hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            if(layout==null||folder!=null||dragging)return;
            page=String.IsNullOrWhiteSpace(search.Text)?homePage:0;Draw(true);
        };
        folderName.Width=Math.Min(450,Width*.64);folderName.Height=42;folderName.MaxLength=36;
        folderName.ToolTip="单击修改文件夹名称，回车保存";
        folderName.Background=Art.B("16000000");
        folderName.LostKeyboardFocus+=delegate{Rename();};
        folderFrame.Background=Art.G("6846536B","88212B40",82);
        folderFrame.CornerRadius=new CornerRadius(34);folderFrame.BorderThickness=new Thickness(1);
        folderFrame.BorderBrush=Art.B("58FFFFFF");
        folderFrame.IsHitTestVisible=false;
        note.Width=Width;note.Opacity=.84;note.IsHitTestVisible=false;
        At(note,0,Height-31);At(searchFrame,(Width-260)*.5,Math.Max(10,Height*.045));
        At(folderName,(Width-folderName.Width)*.5,Math.Max(12,Height*.052));
        folderName.Visibility=folderFrame.Visibility=Visibility.Collapsed;
        edge.Tick+=delegate{if(dragging&&turn!=0){Flip(turn);Track(Mouse.GetPosition(scene));}};
        PreviewKeyDown+=KeyPress;
        PreviewMouseWheel+=(s,e)=>{if(!dragging){Flip(e.Delta>0?-1:1);e.Handled=true;}};
        scene.MouseMove+=(s,e)=>{if(pressed!=null&&e.LeftButton==MouseButtonState.Pressed)Track(e.GetPosition(scene));};
        scene.MouseLeftButtonUp+=(s,e)=>{if(pressed!=null){Finish(e.GetPosition(scene));e.Handled=true;}};
        scene.LostMouseCapture+=delegate{if(pressed!=null)ResetDrag();};
        scene.MouseLeftButtonDown+=(s,e)=>{
            if(e.OriginalSource!=scene&&e.OriginalSource!=cells)return;
            if(folder!=null&&e.OriginalSource==cells){Keyboard.Focus(cells);Rename();return;}
            Back();
        };
        cells.Focusable=true;
        Loaded+=delegate{
            ready=true;search.Focus();
            if(previous!=null)Install(previous);
            Scan();
        };
        Deactivated+=delegate{if(ready&&!closing&&!picking)Close();};
        Closing+=delegate{closing=true;ready=false;stopped=true;ResetDrag();Rename();};
    }
    void Scan(){
        var cached=DateTime.UtcNow-refreshed<TimeSpan.FromMinutes(8)
            ?new HashSet<string>(cache.Keys,StringComparer.OrdinalIgnoreCase):null;
        if(cached==null)refreshed=DateTime.UtcNow;
        LaunchCatalog.Worker(delegate{
            try{
                LaunchCatalog.Visit(null,apps=>Dispatcher.BeginInvoke(new Action(()=>{
                    if(stopped||apps.Count==0){if(!stopped)note.Text="未找到应用，请重新打开启动台";return;}
                    bool same=previous!=null&&previous.Count==apps.Count&&
                        previous.Zip(apps,(a,b)=>a.id==b.id&&a.name==b.name).All(v=>v);
                    previous=apps;
                    if(!same&&pressed==null&&folder==null)Install(apps);
                    var live=new HashSet<string>(apps.Select(a=>a.id),StringComparer.OrdinalIgnoreCase);
                    foreach(string key in cache.Keys.Where(k=>!live.Contains(k)&&!k.StartsWith("manual:")).ToArray())cache.Remove(key);
                })),item=>Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                    if(stopped)return;
                    cache[item.id]=item.image;
                    List<Image> images;
                    if(visible.TryGetValue(item.id,out images))foreach(var img in images){
                        img.Source=item.image;
                        var surface=img.Parent as Grid;
                        if(surface!=null&&surface.Children.Count==2)surface.Children.RemoveAt(0);
                    }
                })),()=>stopped,cached);
            }catch{Dispatcher.BeginInvoke(new Action(()=>{if(!stopped)note.Text="读取应用失败，请重新打开启动台";}));}
        });
    }
    void Install(List<LaunchApp> apps){
        string saved=null;
        try{if(File.Exists(path))saved=File.ReadAllText(path);}catch{note.Text="无法读取启动台布局";}
        var sorted=apps.Concat(ManualApps()).OrderBy(a=>{int n=Array.FindIndex(pins,p=>String.Equals(p,a.name,StringComparison.CurrentCultureIgnoreCase));return n<0?int.MaxValue:n;})
            .ThenBy(a=>a.name,StringComparer.CurrentCultureIgnoreCase);
        layout=new LaunchLayout(sorted.ToList(),saved);
        Draw(true);
    }
    void Save(){
        if(layout==null||writing)return;
        writing=true;
        try{LocalSettings.Write(path,layout.root);}
        catch(Exception e){note.Text="布局保存失败："+e.Message;}
        finally{writing=false;}
    }
    void Rename(){
        if(folder==null||renaming)return;
        renaming=true;
        string title=folderName.Text.Trim();
        if(title.Length>0&&title!=folder.title){folder.title=title;Save();}
        folderName.Text=folder.title;
        renaming=false;
    }
    bool Searching{get{return !String.IsNullOrWhiteSpace(search.Text);}}
    void Back(){
        if(folder!=null){Rename();folder=null;page=homePage;Draw(true);search.Focus();}
        else if(Searching)search.Clear();
        else Close();
    }
    void Enter(LaunchSlot slot,bool edit){
        if(slot.Folder){
            folder=slot;folderName.Text=slot.title;page=0;Draw(true);
            if(edit){folderName.Focus();folderName.SelectAll();}else cells.Focus();
            return;
        }
        var app=layout.apps[slot.id];
        if(app.local!=null){
            if(Portable(app.local)==null){note.Text="文件已移动或不可用，请右键移除后重新添加";return;}
            Close();Shell.Open(app.local);return;
        }
        Close();StartRegistered(app.id,Dispatcher);
    }
    internal static void StartRegistered(string id,Dispatcher dispatcher){
        LaunchCatalog.Worker(delegate{
            try{if(LaunchCatalog.Visit(id,null,null,()=>false,null))return;}catch{}
            dispatcher.BeginInvoke(new Action(()=>MessageBox.Show("无法启动该应用。请确认它仍已安装，或从 Windows 开始菜单打开。","启动台")));
        });
    }
    void Flip(int by){
        if(current==null||page+by<0||(page+by)*capacity>=current.Count)return;
        page+=by;Draw(!dragging);
    }
    void Draw(bool animate){
        if(layout==null||closing)return;
        bool inside=folder!=null;
        current=inside?folder.children:Searching?layout.Search(search.Text):layout.root;
        addButton.Visibility=searchFrame.Visibility=inside?Visibility.Collapsed:Visibility.Visible;
        folderName.Visibility=folderFrame.Visibility=inside?Visibility.Visible:Visibility.Collapsed;
        var available=Math.Max(120,Height-165);
        columns=Math.Max(2,Math.Min(inside?5:7,(int)(Width/124)));
        rows=Math.Max(1,Math.Min(inside?3:5,(int)(available/111)));
        if(inside)rows=Math.Min(rows,Math.Max(1,(current.Count+columns-1)/columns));
        capacity=rows*columns;
        int n=Math.Max(1,(current.Count+capacity-1)/capacity);
        page=Math.Max(0,Math.Min(n-1,page));
        if(!inside&&!Searching)homePage=page;
        cellWidth=Math.Min(inside?143:178,(Width-88)/columns);
        cellHeight=Math.Min(148,available/rows);
        iconSize=Math.Max(34,Math.Min(88,Math.Min(cellHeight-42,cellWidth*.64)));
        cells.Width=columns*cellWidth;cells.Height=rows*cellHeight;
        double x=(Width-cells.Width)*.5,y=87+(available-cells.Height)*.5;
        At(cells,x,y);
        folderFrame.Width=cells.Width+36;folderFrame.Height=cells.Height+34;
        At(folderFrame,x-18,y-17);At(folderName,(Width-folderName.Width)*.5,Math.Max(1,y-70));
        cells.Children.Clear();pages.Children.Clear();tiles.Clear();visible.Clear();selected=Searching?0:-1;
        for(int i=0,start=page*capacity;i<capacity&&start+i<current.Count;i++){
            var slot=current[start+i];var b=MakeTile(slot,i);
            tiles.Add(b);cells.Children.Add(b);At(b,(i%columns)*cellWidth,(i/columns)*cellHeight);
        }
        if(tiles.Count==0){
            var empty=Label("没有找到匹配的应用",18);empty.Width=cells.Width;
            cells.Children.Add(empty);At(empty,0,cells.Height*.4);selected=-1;
        }
        Highlight();
        double step=Math.Min(22,(Width-80)/n);
        for(int i=0;i<n;i++){
            int target=i;
            var area=new Border{Width=step,Height=26,Background=Brushes.Transparent,Cursor=Cursors.Hand,ToolTip="第 "+(i+1)+" 页"};
            area.Child=new Border{Width=8,Height=8,Background=Brushes.White,Opacity=i==page?1:.32,CornerRadius=new CornerRadius(5)};
            area.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;page=target;Draw(true);};
            pages.Children.Add(area);
        }
        At(pages,(Width-step*n)/2,Height-64);
        note.Text=inside?"单击名称重命名    ·    拖出应用移回启动台    ·    Esc 返回":
            Searching?current.Count+" 个结果    ·    回车打开    ·    Esc 清除搜索":
            layout.apps.Count+" 个应用    ·    滚轮翻页    ·    拖到 Dock 常驻    ·    拖到图标中央编组";
        if(animate&&SystemParameters.ClientAreaAnimation)
            cells.BeginAnimation(OpacityProperty,new DoubleAnimation(.4,1,TimeSpan.FromMilliseconds(155)));
    }
    FrameworkElement Glyph(LaunchSlot slot){
        if(slot.Folder){
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Rows=3,Columns=3,Margin=new Thickness(iconSize*.085)};
            foreach(var app in slot.children.Take(9)){
                var small=Glyph(app);small.Margin=new Thickness(iconSize*.018);grid.Children.Add(small);
            }
            return new Border{Background=Art.G("83D4E5F8","69556B86"),BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(iconSize*.23),BorderBrush=Art.B("66FFFFFF"),Child=grid};
        }
        ImageSource img;cache.TryGetValue(slot.id,out img);
        var image=new Image{Source=img,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        List<Image> group;if(!visible.TryGetValue(slot.id,out group))visible[slot.id]=group=new List<Image>();
        group.Add(image);
        var surface=new Grid();
        var fallback=Label(layout.apps[slot.id].name.Substring(0,1),16);
        surface.Children.Add(new Border{Background=Art.G("FF5379AB","FF293C5E"),CornerRadius=new CornerRadius(14),Child=fallback});
        surface.Children.Add(image);
        if(img!=null)surface.Children.RemoveAt(0);
        return surface;
    }
    Border MakeTile(LaunchSlot item,int i){
        var face=Glyph(item);face.Width=face.Height=iconSize;
        face.Effect=new DropShadowEffect{BlurRadius=8,ShadowDepth=3,Opacity=.26};
        var label=Label(item.Label(layout.apps),13.6);label.Width=cellWidth-12;label.Margin=new Thickness(0,7,0,0);
        var panel=new StackPanel{VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
        panel.Children.Add(face);panel.Children.Add(label);
        var b=new Border{Width=cellWidth,Height=cellHeight,Child=panel,Background=Brushes.Transparent,
            CornerRadius=new CornerRadius(19),Cursor=Cursors.Hand,ToolTip=label.Text,Tag=item};
        System.Windows.Automation.AutomationProperties.SetName(b,label.Text);
        ToolTipService.SetInitialShowDelay(b,1000);
        b.MouseEnter+=delegate{if(!dragging&&!Searching){selected=i;Highlight();}};
        b.MouseLeftButtonDown+=(s,e)=>{
            if(e.ChangedButton!=MouseButton.Left)return;
            e.Handled=true;Rename();pressed=item;down=e.GetPosition(scene);b.Opacity=.7;scene.CaptureMouse();
        };
        b.MouseRightButtonUp+=(s,e)=>{
            if(pressed!=null)return;
            var m=new ContextMenu();
            if(!item.Folder){
                var app=layout.apps[item.id];
                if(dock!=null)Choice(m,"添加到 Dock",()=>Pin(app,null));
                if(app.local!=null)Choice(m,"从启动台移除",()=>RemoveManual(app));
            }
            if(!Searching){
                if(item.Folder){
                    Choice(m,"重命名",()=>Enter(item,true));
                    Choice(m,"解散文件夹",()=>{layout.Ungroup(item);Changed();});
                }else if(folder!=null)Choice(m,"移出文件夹",()=>Extract(item));
                else{
                    foreach(var f in layout.root.Where(x=>x.Folder)){
                        var dest=f;Choice(m,"移入「"+dest.title+"」",()=>{layout.Join(item,dest);Changed();});
                    }
                    Choice(m,"新建文件夹",()=>{
                        var group=new LaunchSlot{title="新建文件夹",children=new List<LaunchSlot>{item}};
                        layout.root[layout.root.IndexOf(item)]=group;Changed();Enter(group,true);
                    });
                }
            }
            if(m.Items.Count==0)return;
            m.PlacementTarget=b;m.IsOpen=true;e.Handled=true;
        };
        return b;
    }
    static void Choice(ContextMenu m,string text,Action run){
        var b=new MenuItem{Header=text};b.Click+=delegate{run();};m.Items.Add(b);
    }
    void Highlight(){
        for(int i=0;i<tiles.Count;i++){
            var b=tiles[i];
            b.Background=(dragging?combine&&b.Tag==over:i==selected)?Art.B("35FFFFFF"):Brushes.Transparent;
            b.Opacity=dragging&&b.Tag==pressed?.32:1;
        }
    }
    void KeyPress(object sender,KeyEventArgs e){
        if(e.Key==Key.Escape){
            e.Handled=true;
            if(pressed!=null){ResetDrag();Draw(false);}
            else if(folderName.IsKeyboardFocused){folderName.Text=folder.title;cells.Focus();}
            else Back();
            return;
        }
        if(layout==null||dragging)return;
        if(folderName.IsKeyboardFocused){
            if(e.Key==Key.Enter){Rename();cells.Focus();e.Handled=true;}
            return;
        }
        if(e.Key==Key.Enter&&selected>=0&&selected<tiles.Count){
            e.Handled=true;Enter((LaunchSlot)tiles[selected].Tag,false);return;
        }
        bool ctrl=(Keyboard.Modifiers&ModifierKeys.Control)!=0;
        if(e.Key==Key.PageDown||e.Key==Key.Right&&ctrl){Flip(1);e.Handled=true;return;}
        if(e.Key==Key.PageUp||e.Key==Key.Left&&ctrl){Flip(-1);e.Handled=true;return;}
        if(tiles.Count==0)return;
        int step=e.Key==Key.Left?-1:e.Key==Key.Right?1:e.Key==Key.Up?-columns:e.Key==Key.Down?columns:0;
        if(step==0||Searching&&(e.Key==Key.Left||e.Key==Key.Right))return;
        e.Handled=true;selected=selected<0?0:Math.Max(0,Math.Min(tiles.Count-1,selected+step));Highlight();
    }
    void Track(Point p){
        if(pressed==null)return;
        if(!dragging){
            if((p-down).Length<7)return;
            dragging=true;
            ghost=new Border{Width=iconSize,Height=iconSize,Child=Glyph(pressed),Opacity=.9,
                Effect=new DropShadowEffect{BlurRadius=15,ShadowDepth=6,Opacity=.45}};
            overlay.Children.Add(ghost);
        }
        At(ghost,p.X-iconSize/2,p.Y-iconSize/2);
        bool onDock=!pressed.Folder&&dock!=null&&dock.PreviewPin(PointToScreen(p));
        if(onDock||Searching||p.Y>=Height){
            turn=0;edge.Stop();marker.Visibility=Visibility.Hidden;combine=false;over=null;Highlight();
            note.Text=onDock?"松开即可常驻 Dock":pressed.Folder?"文件夹无法固定到 Dock":"拖到下方 Dock 常驻    ·    Esc 取消";
            return;
        }
        double x=p.X-Canvas.GetLeft(cells),y=p.Y-Canvas.GetTop(cells);
        int n=x<0||y<0||x>=cells.Width||y>=cells.Height?-1:(int)(y/cellHeight)*columns+(int)(x/cellWidth);
        outside=folder!=null&&(x< -18||y< -17||x>cells.Width+18||y>cells.Height+17);
        over=n<0||n>=tiles.Count?null:(LaunchSlot)tiles[n].Tag;
        double dx=x%cellWidth-cellWidth/2,dy=y%cellHeight-cellHeight/2+12;
        combine=folder==null&&!pressed.Folder&&over!=null&&over!=pressed&&
            Math.Abs(dx)<iconSize*.42&&Math.Abs(dy)<iconSize*.5;
        insert=over!=null?page*capacity+n+(dx>0?1:0):Math.Min(current.Count,(page+1)*capacity);
        if(n<0&&x<0)insert=page*capacity;
        marker.Visibility=!combine&&!outside&&over!=null&&over!=pressed?Visibility.Visible:Visibility.Hidden;
        marker.Height=iconSize;
        if(n>=0)At(marker,Canvas.GetLeft(cells)+(n%columns+(dx>0?1:0))*cellWidth-2,
            Canvas.GetTop(cells)+(n/columns+.5)*cellHeight-iconSize*.5-10);
        note.Text=outside?"松开移回启动台":combine?(over.Folder?"松开加入「"+over.title+"」":"松开新建文件夹"):"拖到屏幕左右边缘翻页    ·    Esc 取消";
        int direction=p.X<44?-1:p.X>Width-44?1:0;
        if(turn!=direction){turn=direction;edge.Stop();if(turn!=0)edge.Start();}
        Highlight();
    }
    void ResetDrag(){
        if(dock!=null)dock.ClearPreview();
        edge.Stop();turn=0;dragging=false;pressed=null;
        if(scene.IsMouseCaptured)scene.ReleaseMouseCapture();
        if(ghost!=null)overlay.Children.Remove(ghost);
        ghost=null;marker.Visibility=Visibility.Collapsed;Highlight();
    }
    void Changed(){Draw(false);Save();}
    void Extract(LaunchSlot app){
        Rename();layout.Extract(folder,app);folder=null;
        page=homePage;Changed();search.Focus();
    }
    void Finish(Point p){
        var item=pressed;
        if(!dragging){
            ResetDrag();
            if((p-down).Length<8)Enter(item,false);
            return;
        }
        Track(p);
        int position=!item.Folder&&dock!=null?dock.PinPosition(PointToScreen(p)):-1;
        ResetDrag();
        if(position>=0){Pin(layout.apps[item.id],position);return;}
        if(Searching||p.Y>=Height){Draw(false);return;}
        if(outside){Extract(item);return;}
        if(combine){
            bool create=!over.Folder;
            var target=layout.Join(item,over);Changed();
            if(create&&target!=null)Enter(target,true);
            return;
        }
        if(over!=item)layout.Move(current,item,insert);
        Changed();
    }
}