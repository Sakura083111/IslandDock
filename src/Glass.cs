using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.IO;

static class Glass{
    [StructLayout(LayoutKind.Sequential)]struct Policy{public int state,flags;public uint tint;public int animation;}
    [StructLayout(LayoutKind.Sequential)]struct Data{public int key;public IntPtr ptr;public int size;}
    [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(IntPtr h,ref Data data);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h,IntPtr region,bool redraw);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x,int y,int w,int h,int rx,int ry);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("user32.dll")]static extern int GetDpiForWindow(IntPtr h);
    public static void Round(IntPtr h,double width,double height,double radius){
        double s=GetDpiForWindow(h)/96.0;int r=(int)(2*radius*s);
        var rg=CreateRoundRectRgn(0,0,(int)Math.Round(width*s)+1,(int)Math.Round(height*s)+1,r,r);
        if(SetWindowRgn(h,rg,true)==0)DeleteObject(rg);
    }
    public static bool Apply(IntPtr h,uint tint=0x42201D19){
        try{
            var p=new Policy{state=4,flags=0,tint=tint};
            var d=new Data{key=19,size=Marshal.SizeOf(p)};
            d.ptr=Marshal.AllocHGlobal(d.size);
            try{Marshal.StructureToPtr(p,d.ptr,false);return SetWindowCompositionAttribute(h,ref d);}
            finally{Marshal.FreeHGlobal(d.ptr);}
        }catch{return false;}
    }
    public static IntPtr Handle(Window w){
        var h=new WindowInteropHelper(w).Handle;
        Shell.SetWindowLong(h,-20,Shell.GetWindowLong(h,-20)|0x08000080);return h;
    }
    public static void Bottom(IntPtr h){
        if(h!=IntPtr.Zero)Shell.SetWindowPos(h,(IntPtr)1,0,0,0,0,0x13);
    }
}
