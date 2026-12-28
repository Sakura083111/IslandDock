using System;
using System.IO;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Shapes;
using FilePath=System.IO.Path;

class Cards{
    public static string[] names={"时钟","日历","天气","电池"};
    static Tile[] tiles=new Tile[4];
    static readonly string nightPath=FilePath.Combine(Shell.root,"dark-wallpaper");
    internal static bool night=File.Exists(nightPath);
    public static void SwitchContrast(){
        if(night)File.Delete(nightPath);else File.WriteAllText(nightPath,"1");
        night=!night;
        foreach(var t in tiles)if(t!=null)t.Restyle();
    }
    static string FileFor(int n){return FilePath.Combine(Shell.root,"tile-"+n+".txt");}
    public static void Start(){
        for(int i=0;i<4;i++)if(!File.Exists(FileFor(i)+".off"))Show(i);
    }
    static void Show(int i){
        if(tiles[i]!=null)return;
        tiles[i]=new Tile(i,FileFor(i));tiles[i].Show();
    }
    public static void Stop(){for(int i=0;i<4;i++)if(tiles[i]!=null){tiles[i].Finish();tiles[i]=null;}}
    public static bool On(int i){return tiles[i]!=null;}
    public static void Toggle(int i){
        string f=FileFor(i)+".off";
        if(On(i)){File.WriteAllText(f,"1");tiles[i].Finish();tiles[i]=null;}
        else{if(File.Exists(f))File.Delete(f);Show(i);}
    }
    public static void Reset(){
        for(int i=0;i<4;i++){
            string f=FileFor(i);if(File.Exists(f))File.Delete(f);
            if(!On(i))Toggle(i);tiles[i].Place();
        }
    }
}
class Tile : Window{
    int index;string pos;
    const int edge=158;
    IntPtr h;
    bool drag,moved,done,loading;
    Point origin,original;
    Canvas panel=new Canvas{Width=edge,Height=edge};
    DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
    DateTime next;string last="";
    GlassSurface surface;
    Frost backdrop;
    Forecast weather;
    int requestId;
    bool selecting;
    Brush Tint(){
        if(index==0)return Art.G("48FFFFFF","14D0F0FF",65);
        if(Cards.night)return Art.G("17D7F4FF","30061937",65);
        return Art.G("5AFFFFFF","3FDEEEFF",65);
    }
    public void Restyle(){
        if(index==0||done)return;
        last="";surface.Background=Tint();
        if(index==2&&weather!=null)Weather(weather);else Draw();
    }
    internal static string WebPage(int card,WeatherCity city){
        switch(card){
            case 0:return "https://time.now/zh/";
            case 1:return "https://www.haorili.cn/";
            case 2:
                if(city==null||!city.Valid())return null;
                return String.Format(CultureInfo.InvariantCulture,
                    "https://www.windy.com/{0:0.0####}/{1:0.0####}",city.latitude,city.longitude);
            case 3:return "https://support.microsoft.com/zh-cn/windows/experience/power-battery/battery-saving-tips-for-windows";
            default:return null;
        }
    }
    internal static bool IsDrag(Vector delta){
        return Math.Abs(delta.X)>=SystemParameters.MinimumHorizontalDragDistance||
            Math.Abs(delta.Y)>=SystemParameters.MinimumVerticalDragDistance;
    }
    void MoveCard(){
        if(!drag||done)return;
        var fromScreen=PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
        Point current;
        if(!Shell.ScreenPointer(out current)){moved=true;return;}
        var offset=fromScreen.Transform(current-origin);
        moved=moved||IsDrag(offset);
        if(moved)Position(original.X+offset.X,original.Y+offset.Y);
    }
    void Visit(){
        string url=WebPage(index,WeatherCity.Current);
        if(url!=null)Shell.Open(url);
        else if(index==2)ChooseCity();
    }
    public Tile(int id,string file){
        index=id;pos=file;Title="浮岛 · "+Cards.names[id];
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.Manual;
        AllowsTransparency=true;Background=Brushes.Transparent;ShowActivated=false;ShowInTaskbar=false;
        Width=Height=edge;UseLayoutRounding=true;
        var fill=Tint();
        surface=new GlassSurface(25){Background=fill,Child=panel};
        panel.HorizontalAlignment=HorizontalAlignment.Center;panel.VerticalAlignment=VerticalAlignment.Center;
        Content=surface;Place();
        SourceInitialized+=delegate{
            h=Glass.Handle(this);
            backdrop=new Frost(h,Cards.names[index]);
            HwndSource.FromHwnd(h).AddHook(Hook);
        };
        Loaded+=delegate{Glass.Bottom(h);backdrop.Bind(surface);Draw();timer.Start();};
        LocationChanged+=delegate{if(!done&&backdrop!=null)backdrop.Sync();};
        surface.SizeChanged+=delegate{if(!done&&backdrop!=null)backdrop.Sync();};
        timer.Tick+=delegate{
            if(done)return;
            if(Shell.IsIconic(h)||!Shell.IsWindowVisible(h)){Shell.ShowWindow(h,4);Glass.Bottom(h);}
            backdrop.Order();
            Draw();
        };
        surface.Cursor=Cursors.Hand;
        surface.ToolTip=new[]{"单击查看世界时钟 · Time.now","单击查看万年历 · 好日历","单击选择天气城市","单击查看节电技巧 · Microsoft"}[id];
        MouseLeftButtonDown+=(s,e)=>{
            if(e.ClickCount>1)return;
            moved=false;
            // Use the same screen coordinate space before and after WPF takes capture.
            if(!Shell.ScreenPointer(out origin))return;
            original=new Point(Left,Top);
            drag=CaptureMouse();
        };
        MouseMove+=(s,e)=>{
            surface.Reflect(e.GetPosition(surface));
            if(e.LeftButton==MouseButtonState.Pressed)MoveCard();
        };
        MouseLeave+=delegate{surface.Reflect(new Point(-1,-1));};
        MouseLeftButtonUp+=(s,e)=>{
            if(!drag)return;
            MoveCard();
            drag=false;ReleaseMouseCapture();Glass.Bottom(h);backdrop.Order();
            if(!moved){Visit();return;}
            if(original.X!=Left||original.Y!=Top)File.WriteAllText(pos,(int)Left+","+(int)Top);
        };
        LostMouseCapture+=delegate{drag=false;};
        MouseRightButtonUp+=delegate{
            var menu=new ContextMenu();
            if(id==2){
                var city=new MenuItem{Header="选择天气城市…"};
                city.Click+=delegate{Dispatcher.BeginInvoke(new Action(ChooseCity));};
                menu.Items.Add(city);
                if(WeatherCity.Current!=null){
                    var reload=new MenuItem{Header="刷新天气",IsEnabled=!loading};
                    reload.Click+=delegate{Refresh(true);};
                    menu.Items.Add(reload);
                }
            }else{
                var system=new MenuItem{Header=id==0?"打开 Windows 时钟":id==1?"日期和时间设置…":"电源和电池设置…"};
                system.Click+=delegate{Shell.Open(id==0?"ms-clock:":id==1?"ms-settings:dateandtime":"ms-settings:powersleep");};
                menu.Items.Add(system);
            }
            menu.Items.Add(new Separator());
            var style=new MenuItem{Header="深色壁纸模式",IsChecked=Cards.night};
            style.Click+=delegate{Cards.SwitchContrast();};menu.Items.Add(style);
            menu.Items.Add(new Separator());
            var hide=new MenuItem{Header="隐藏"+Cards.names[id]};hide.Click+=delegate{Dispatcher.BeginInvoke(new Action(()=>Cards.Toggle(id)));};menu.Items.Add(hide);
            for(int j=0;j<4;j++)if(!Cards.On(j)){int k=j;var show=new MenuItem{Header="显示"+Cards.names[k]};show.Click+=delegate{Cards.Toggle(k);};menu.Items.Add(show);}
            var reset=new MenuItem{Header="恢复默认布局"};reset.Click+=delegate{Cards.Reset();};menu.Items.Add(reset);
            menu.PlacementTarget=this;menu.Placement=PlacementMode.MousePoint;menu.IsOpen=true;
        };
    }
    IntPtr Hook(IntPtr w,int msg,IntPtr wp,IntPtr lp,ref bool handled){
        if(msg==0x21){handled=true;return (IntPtr)3;}
        if(msg==0x10&&!done){handled=true;Dispatcher.BeginInvoke(new Action(()=>{if(!done)Cards.Toggle(index);}));}
        if(msg==0x7e||msg==0x2e0)Dispatcher.BeginInvoke(new Action(()=>{if(!done){Place();backdrop.Sync();}}));
        return IntPtr.Zero;
    }
    void Position(double x,double y){Left=Math.Max(6,Math.Min(x,SystemParameters.PrimaryScreenWidth-edge-6));Top=Math.Max(38,Math.Min(y,SystemParameters.PrimaryScreenHeight-edge-16));}
    public void Place(){
        int x=24+index%2*(edge+15),y=55+index/2*(edge+15);
        try{var v=File.ReadAllText(pos).Split(',');x=int.Parse(v[0]);y=int.Parse(v[1]);}catch{}
        Position(x,y);
    }
    public void Finish(){done=true;timer.Stop();if(backdrop!=null)backdrop.Close();Close();}
    T Add<T>(T el,double x,double y)where T:FrameworkElement{
        Canvas.SetLeft(el,x);Canvas.SetTop(el,y);panel.Children.Add(el);return el;
    }
    TextBlock Text(string value,double x,double y,double size,bool bold=false,string color="FFFFFF",double centered=0){
        if(index!=0&&!Cards.night){
            if(color=="FFFFFF")color="101D32";
            else if(color=="FF857F")color="D82E44";
            else if(color.EndsWith("FFFFFF"))color="D61A2D45";
        }
        var t=new TextBlock{Text=value,Foreground=Art.B(color),FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal};
        if(index!=0&&color!="FFFEFEFE")t.Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=Cards.night?Colors.Black:Colors.White,ShadowDepth=Cards.night?.7:0,BlurRadius=Cards.night?3:2,Opacity=.68};
        if(centered>0){t.TextAlignment=TextAlignment.Center;t.Width=centered;}
        return Add(t,x,y);
    }
    void Circle(double x,double y,double radius,string color){
        Add(new Ellipse{Width=radius*2,Height=radius*2,Fill=Art.B(color)},x-radius,y-radius);
    }
    void Draw(){
        if(index==0){Clock();return;}
        if(index==1){
            var now=DateTime.Now;
            if(last!=now.ToShortDateString()){last=now.ToShortDateString();Month(now);}return;
        }
        if(index==2){if(!loading&&DateTime.UtcNow>=next)Refresh(false);return;}
        Status.Power p;
        if(!Status.GetSystemPowerStatus(out p))return;
        var key=p.percent+" "+p.AC+" "+p.flags;
        if(key==last)return;last=key;
        Battery(p);
    }
    RotateTransform hour,minute,second;
    void Hand(double from,double to,double width,string c,RotateTransform turn){
        var l=new Line{X1=79,Y1=79+from,X2=79,Y2=79-to,Stroke=Art.B(c),StrokeThickness=width,StrokeEndLineCap=PenLineCap.Round,StrokeStartLineCap=PenLineCap.Round,RenderTransform=turn};
        Add(l,0,0);
    }
    void Clock(){
        if(hour==null){
            Circle(79,80.4,68.6,"25233350");
            Add(new Ellipse{Width=136,Height=136,Fill=Art.G("E9FFFFFF","B7F6FBFF",65),Stroke=Art.G("FAFFFFFF","8DD7E5FD",50),StrokeThickness=1},11,11);
            for(int k=0;k<60;k++){
                Hand(-63,k%5==0?57:60,k%5==0?1.8:1,k%5==0?"232432":"9DA2AE",new RotateTransform(k*6,79,79));
                if(k%5==0){
                    var t=Math.PI*k/30;
                    Text(k==0?"12":(k/5).ToString(),67+46*Math.Sin(t),68-46*Math.Cos(t),15.5,true,"14151C",24);
                }
            }
            hour=new RotateTransform(0,79,79);minute=new RotateTransform(0,79,79);second=new RotateTransform(0,79,79);
            Hand(4,30,5,"23242C",hour);Hand(4,48,3.3,"23242C",minute);Hand(13,58,1.45,"FF7322",second);
            Circle(79,79,4,"FF7322");Circle(79,79,1.6,"FFFFFF");
        }
        var dt=DateTime.Now;hour.Angle=dt.Hour*30+dt.Minute*.5;minute.Angle=dt.Minute*6+dt.Second*.1;second.Angle=dt.Second*6;
    }
    void Month(DateTime d){
        panel.Children.Clear();
        int offset=((int)new DateTime(d.Year,d.Month,1).DayOfWeek+6)%7;
        Text(d.ToString("M 月"),15,10,15,true,"FF857F");Text(d.Year.ToString(),111,13,12,true,"C9FFFFFF");
        for(int j=0;j<7;j++)Text("一二三四五六日"[j].ToString(),12+j*19,35,10.5,true,"B0FFFFFF",19);
        int days=DateTime.DaysInMonth(d.Year,d.Month);
        double row=(offset+days>35)?16:19;
        for(int k=1;k<=days;k++){
            int cell=offset+k-1;
            double x=12+cell%7*19,y=51+cell/7*row;
            if(k==d.Day)Circle(x+9.5,y+8.4,8.6,"FF544F");
            Text(k.ToString(),x,y,11.5,true,k==d.Day?"FFFEFEFE":cell%7<5?"FFFFFF":"A9FFFFFF",19);
        }
    }
    void Battery(Status.Power p){
        panel.Children.Clear();bool ac=p.AC==1;
        string col=ac?(Cards.night?"48F0BA":"00B56A"):p.percent<20?"EA4C45":Cards.night?"F7FCFF":"1276CB";
        var ring=new Ellipse{Width=82,Height=82,Stroke=Art.B("32284063"),StrokeThickness=7};
        Add(ring,38,14);
        if(p.percent>0&&p.percent<=100){
            double frac=Math.Min(.9999,p.percent/100.0),a=frac*Math.PI*2;
            var arc=new PathFigure{StartPoint=new Point(79,17.5)};
            arc.Segments.Add(new ArcSegment(new Point(79+37.5*Math.Sin(a),55-37.5*Math.Cos(a)),new Size(37.5,37.5),0,frac>.5,SweepDirection.Clockwise,true));
            Add(new System.Windows.Shapes.Path{Data=new PathGeometry(new[]{arc}),Stroke=ac?Art.G("23D88C",col,65):Art.B(col),StrokeThickness=7,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round},0,0);
        }
        Add(new Image{Source=Status.Glyph("power",Math.Min((int)p.percent,100),ac),Width=42,Height=34,Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=4,ShadowDepth=1,Opacity=.58}},58,38);
        Text(p.percent>100?"—":p.percent+"%",0,95,22,true,"FFFFFF",158);
        Text(ac?(p.percent==100?"已充满":(p.flags&8)!=0?"正在充电":"已接电源"):"使用电池",0,126,11.5,false,"DDFFFFFF",158);
    }
    void ChooseCity(){
        if(selecting||done)return;
        selecting=true;
        try{
            if(new CityPicker().ShowDialog()!=true||done)return;
            requestId++;
            loading=false;
            panel.Children.Clear();
            Refresh(true);
        }finally{selecting=false;}
    }
    async void Refresh(bool force){
        if(loading||done)return;
        if(WeatherCity.Current==null){
            next=DateTime.MaxValue;
            panel.Children.Clear();
            Text("天气",16,12,16,true);
            Text("＋",0,37,36,false,"FFFFFF",158);
            Text("单击选择城市",0,95,15,true,"FFFFFF",158);
            Text("Open-Meteo",0,126,11,false,"DDFFFFFF",158);
            surface.ToolTip="单击搜索城市";
            return;
        }
        loading=true;
        int token=++requestId;
        var w=new Forecast(WeatherCity.Current);
        if(panel.Children.Count==0)Weather(w);
        bool ok=await Task.Run(()=>w.Fetch(force));
        if(done||token!=requestId)return;
        Weather(w);
        next=DateTime.UtcNow.AddMinutes(ok?15:3);
        loading=false;
    }
    void Weather(Forecast w){
        panel.Children.Clear();
        weather=w;
        surface.Background=Cards.night?Art.G("512970AE","37123562",75):w.day?Art.G("757DCBFF","56CCF3FF",78):Art.G("769BBAFF","61CAD5FF",75);
        var city=Text(w.city.name,16,11,16,true);
        city.MaxWidth=118;city.TextTrimming=TextTrimming.CharacterEllipsis;
        Text(w.temp,14,29,41);
        double x=115,y=51;
        if(w.code>=0&&w.code<=2){
            Circle(x,y,23,"22FFF2BC");Circle(x,y,17,w.day?"FFFFD05B":"F5F9FF");
            if(!w.day)Circle(x+7,y-5,14,"374769");
        }
        if(w.code>=2){
            Circle(105,62,9,"EDF5FF");Circle(116,56,12,"FCFDFF");Circle(128,62,9,"EDF5FF");
            Add(new Border{Width=34,Height=12,CornerRadius=new CornerRadius(6),Background=Art.B("EDF5FF")},100,59);
            if(w.code>=50)for(int i=0;i<3;i++)Circle(106+i*10,76,2,"C8EBFF");
        }
        Text(w.description,16,89,14,true);Text(w.range,16,110,12.5,true);
        Text("Open-Meteo   "+w.stamp,16,132,10,false,"DDFFFFFF");
        surface.ToolTip=w.city+" · Open-Meteo\n单击在 Windy 查看预报，右键刷新或换城市";
    }
}
