using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

static class Packaged{
    [StructLayout(LayoutKind.Sequential)]struct Key{public Guid id;public uint index;}
    [StructLayout(LayoutKind.Explicit,Size=24)]struct Value{[FieldOffset(0)]public ushort type;[FieldOffset(8)]public IntPtr data;}
    [StructLayout(LayoutKind.Sequential)]struct SizeI{public int x,y;}
    [ComImport,Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Props{void Count();void At();[PreserveSig]int GetValue(ref Key key,out Value value);}
    [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Factory{[PreserveSig]int GetImage(SizeI size,int flags,out IntPtr h);}
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr w,ref Guid id,out Props p);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int SHCreateItemFromParsingName(string name,IntPtr ctx,ref Guid id,out Factory item);
    [DllImport("ole32.dll")]static extern int PropVariantClear(ref Value v);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
    internal static bool ValidId(string id){
        return !String.IsNullOrWhiteSpace(id)&&id.Contains("!")&&id.IndexOfAny(new[]{'\\','/','\n','\r',':','"'})<0;
    }
    public static string Id(IntPtr w,bool allowDesktop=false){
        if(w==IntPtr.Zero)return null;
        Props props=null;
        try{
            var id=typeof(Props).GUID;
            if(SHGetPropertyStoreForWindow(w,ref id,out props)!=0||props==null)return null;
            var key=new Key{id=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),index=5};Value v;
            if(props.GetValue(ref key,out v)!=0)return null;
            try{
                var s=v.type==31?Marshal.PtrToStringUni(v.data):null;
                if(ValidId(s)||(allowDesktop&&!String.IsNullOrWhiteSpace(s)))return s;
            }finally{PropVariantClear(ref v);}
        }catch{}
        finally{if(props!=null)Marshal.ReleaseComObject(props);}
        return null;
    }
    internal const string ChatGPT="OpenAI.Codex_2p2nqsd0c76g0!App";
    internal static bool Exists(string appId){
        if(!ValidId(appId))return false;
        Factory item=null;
        try{
            Guid id=typeof(Factory).GUID;
            return SHCreateItemFromParsingName(@"shell:AppsFolder\"+appId,IntPtr.Zero,ref id,out item)==0&&item!=null;
        }catch{return false;}
        finally{if(item!=null)Marshal.ReleaseComObject(item);}
    }
    // ChatGPT ships a dark glyph for light surfaces. Shell's default white
    // variant would disappear on the Dock's light background.
    static BitmapSource LightSurfaceLogo(string appId){
        try{
            var app=Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(appId);
            string root=app.Package.InstalledLocation.Path;
            var path=System.IO.Path.Combine(root,@"assets\Square44x44Logo.targetsize-256_altform-lightunplated.png");
            using(var stream=System.IO.File.OpenRead(path)){
                var image=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                image.Freeze();
                return image;
            }
        }catch{return null;}
    }
    public static BitmapSource Icon(string appId){
        if(!ValidId(appId))return null;
        if(String.Equals(appId,ChatGPT,StringComparison.OrdinalIgnoreCase)){
            var logo=LightSurfaceLogo(appId);
            if(logo!=null)return logo;
        }
        Factory item=null;IntPtr h=IntPtr.Zero;
        try{
            Guid id=typeof(Factory).GUID;
            if(SHCreateItemFromParsingName(@"shell:AppsFolder\"+appId,IntPtr.Zero,ref id,out item)!=0||item==null)return null;
            if(item.GetImage(new SizeI{x=256,y=256},4,out h)!=0||h==IntPtr.Zero)return null;
            var b=Imaging.CreateBitmapSourceFromHBitmap(h,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());b.Freeze();return b;
        }catch{return null;}
        finally{if(h!=IntPtr.Zero)DeleteObject(h);if(item!=null)Marshal.ReleaseComObject(item);}
    }
}
