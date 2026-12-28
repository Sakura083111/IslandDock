using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;

sealed class GlassSurface:Border{
    public readonly double Radius;
    public GlassSurface(double radius){
        Radius=radius;lightTimer.Tick+=AnimateLight;
        SnapsToDevicePixels=false;
        UseLayoutRounding=true;
    }
    static readonly Brush glaze=Light(0,0,1,1,"F5FFFFFF","6DFFFFFF","398AA3BE","94E8FBFF","EEFFFFFF");
    static readonly Brush bevel=Light(.3,0,.7,1,"BCFFFFFF","0EFFFFFF","00FFFFFF","187EAECE","7AB9DEFF");
    static readonly Brush gleam=Light(0,0,1,.15,"A8FFFFFF","18FFFFFF","00FFFFFF","1AE7FAFF","85FFFFFF");
    static readonly Brush lip=Light(0,0,.15,1,"30223559","001D324B","17BEF5FF","69FFFFFF");
    static readonly Brush edge=Light(.38,0,.62,1,"2A245078","18133357","300B2744","29102D50","42274466");
    static Brush Light(double x,double y,double u,double v,params string[] colors){
        var g=new LinearGradientBrush{StartPoint=new Point(x,y),EndPoint=new Point(u,v)};
        for(int i=0;i<colors.Length;i++)g.GradientStops.Add(new GradientStop(Art.Col(colors[i]),(double)i/(colors.Length-1)));
        g.Freeze();return g;
    }
    Point shine=new Point(-1,-1),goal;
    double intensity;
    bool lit,animating;
    readonly System.Windows.Threading.DispatcherTimer lightTimer=new System.Windows.Threading.DispatcherTimer{
        Interval=TimeSpan.FromMilliseconds(16)};
    void AnimateLight(object sender,EventArgs e){
        double end=lit?1:0;
        intensity+=(end-intensity)*.24;
        shine+=.32*(goal-shine);
        if(!IsVisible||Math.Abs(intensity-end)<.012&&(shine-goal).LengthSquared<.35){
            lightTimer.Stop();animating=false;
            intensity=IsVisible?end:0;shine=goal;
        }
        InvalidateVisual();
    }
    public void Reflect(Point p){
        if(p.X<0||p.X>ActualWidth||p.Y< -40||p.Y>ActualHeight+14)p=new Point(-1,-1);
        bool next=p.X>=0;
        if(next==lit&&(!next||(goal-p).LengthSquared<4))return;
        lit=next;
        if(lit){goal=p;if(intensity==0)shine=p;}
        if(!SystemParameters.ClientAreaAnimation){shine=goal;intensity=lit?1:0;InvalidateVisual();return;}
        if(!animating){animating=true;lightTimer.Start();}
    }
    static void Rim(DrawingContext dc,Brush brush,double thickness,double inset,double w,double h,double r){
        var p=new Pen(brush,thickness);
        dc.DrawRoundedRectangle(null,p,new Rect(inset,inset,w-2*inset,h-2*inset),r-inset,r-inset);
    }
    protected override void OnRender(DrawingContext dc){
        var dpi=VisualTreeHelper.GetDpi(this);
        double px=1/dpi.DpiScaleX;
        double width=Math.Round(RenderSize.Width/px)*px,height=Math.Round(RenderSize.Height/px)*px;
        if(width<=10*px||height<=10*px)return;
        double r=Math.Min(Radius,Math.Min(width,height)/2);
        var bounds=new Rect(0,0,width,height);
        dc.DrawRoundedRectangle(Background,null,bounds,r,r);
        if(r<8)return;
        // The gradients meet at opposite corners, leaving the center untinted.
        for(int i=1;i<8;i++){
            dc.PushOpacity(.36*Math.Pow(1-(i-1)/7.0,2));
            Rim(dc,bevel,px*1.15,(i+1.5)*px,width,height,r);dc.Pop();
        }
        Rim(dc,edge,px,px*.5,width,height,r);
        Rim(dc,glaze,px,px*1.5,width,height,r);
        Rim(dc,gleam,px*.85,px*2.4,width,height,r);
                // Thin dark inner lip and complementary reflections give the lens depth.
        Rim(dc,lip,px*1.4,3.6*px,width,height,r);
        if(intensity>.001){
            dc.PushOpacity(intensity);
            var point=new Point(shine.X,Math.Max(0,shine.Y));
            var spec=new RadialGradientBrush{MappingMode=BrushMappingMode.Absolute,Center=point,GradientOrigin=point,
                RadiusX=Math.Min(width*.81,122),RadiusY=Math.Min(126,height*.88)};
            spec.GradientStops.Add(new GradientStop(Art.Col("FCFFFFFF"),0));
            spec.GradientStops.Add(new GradientStop(Art.Col("99E8FDFF"),.46));
            spec.GradientStops.Add(new GradientStop(Art.Col("00FFFFFF"),1));
            dc.PushOpacity(.14);dc.DrawRoundedRectangle(spec,null,bounds,r,r);dc.Pop();
            Rim(dc,spec,2*px,1.75*px,width,height,r);
            var opposite=new Point(width*.25+point.X*.5,point.Y<height*.5?height:0);
            var caustic=new RadialGradientBrush(Art.Col("CDD3FAFF"),Art.Col("00BAECFF")){
                MappingMode=BrushMappingMode.Absolute,Center=opposite,GradientOrigin=opposite,
                RadiusX=Math.Min(152,width*.45),RadiusY=18};
            Rim(dc,caustic,2.1*px,2.2*px,width,height,r);
            dc.PushOpacity(.19);dc.DrawRoundedRectangle(caustic,null,bounds,r,r);dc.Pop();
            dc.Pop();
        }
    }
}

sealed class Frost{
    [DllImport("IslandGlass.dll")] static extern int NewGlass(out IntPtr state,out IntPtr window);
    [DllImport("IslandGlass.dll")] static extern int SizeGlass(IntPtr state,int width,int height,float radius);
    [DllImport("IslandGlass.dll")] static extern void CloseGlass(IntPtr state);
    [DllImport("IslandGlass.dll")] static extern void EndGlass();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetWindowText(IntPtr hwnd,string text);
    static int count;
    IntPtr h,above,backdrop;
    int x0=int.MinValue,y0,w0,h0;
    float lastRadius;
    public double Scale=1;
    GlassSurface plate;
    public Frost(IntPtr top,string title="Dock"){
        above=top;
        try{
            if(NewGlass(out backdrop,out h)>=0&&h!=IntPtr.Zero){
                count++;SetWindowText(h,"浮岛 · "+title+" 玻璃");
            }
        }catch{h=IntPtr.Zero;}
    }
    public void Bind(GlassSurface visual){
        plate=visual;
        if(h==IntPtr.Zero){plate.Background=Art.G("E04E566A","DC242833");return;}
        Sync();
    }
    bool suspended;
    public void Suspend(bool value){
        if(suspended==value)return;
        suspended=value;
        if(h==IntPtr.Zero)return;
        if(value)Shell.ShowWindow(h,0);
        else{x0=int.MinValue;Sync();}
    }
    public void Sync(){
        if(suspended)return;
        if(h==IntPtr.Zero||plate==null||!plate.IsArrangeValid||plate.ActualWidth<1||PresentationSource.FromVisual(plate)==null)return;
        var origin=plate.PointToScreen(new Point(0,0));
        double s=VisualTreeHelper.GetDpi(plate).DpiScaleX*Scale;
        int x=(int)Math.Round(origin.X),y=(int)Math.Round(origin.Y);
        int w=(int)Math.Round(plate.ActualWidth*s),height=(int)Math.Round(plate.ActualHeight*s);
        float r=(float)(plate.Radius*s);
        if(x==x0&&y==y0&&w==w0&&height==h0&&r==lastRadius)return;
        if((w!=w0||height!=h0||r!=lastRadius)&&SizeGlass(backdrop,w,height,r)<0){
            plate.Background=Art.G("E04E566A","DC242833");Close();return;
        }
        x0=x;y0=y;w0=w;h0=height;lastRadius=r;
        Shell.SetWindowPos(h,above,x,y,w,height,0x50);
    }
    public void Order(){
        if(suspended)return;
        if(h==IntPtr.Zero)return;
        Sync();
        if(w0==0)return;
        if(Shell.IsIconic(h)||!Shell.IsWindowVisible(h))Shell.ShowWindow(h,4);
        if(Shell.GetWindow(above,2)!=h)Shell.SetWindowPos(h,above,0,0,0,0,0x13);
    }
    public void Lower(){if(h!=IntPtr.Zero)Shell.SetWindowPos(h,(IntPtr)(-2),0,0,0,0,0x13);}
    public void Raise(){if(h!=IntPtr.Zero)Shell.SetWindowPos(h,(IntPtr)(-1),0,0,0,0,0x13);}
    public void Close(){
        if(backdrop==IntPtr.Zero)return;
        CloseGlass(backdrop);backdrop=IntPtr.Zero;h=IntPtr.Zero;count--;
    }
    public static void Shutdown(){if(count==0)try{EndGlass();}catch{}}
}
