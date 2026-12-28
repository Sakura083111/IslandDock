using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Pinned, restored and running apps use the same icon source and optical bounds.
// Built-in Dock controls (desktop, launcher, downloads and trash) remain vectors.
static class AppIcons {
    const string AppsFolder=@"shell:AppsFolder\";
    static readonly Dictionary<string,ImageSource> cache=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
    static readonly Queue<string> history=new Queue<string>();

    internal static ImageSource Load(string key,string path,string appId,IntPtr window){
        int id=Array.IndexOf(WindowList.keys,key);
        if(id>=0&&key.StartsWith("@"))return Art.Icon(id);
        string installed=id<0?null:Dock.actions[id];
        if(path!=null&&path.StartsWith(AppsFolder,StringComparison.Ordinal)){
            appId=path.Substring(AppsFolder.Length);
            path=null;
        }
        // A helper process may have a different icon from the main launcher.
        if(installed!=null&&installed.StartsWith(AppsFolder,StringComparison.Ordinal)){
            if(appId==null&&(String.IsNullOrEmpty(path)||path.IndexOf(@"\WindowsApps\",StringComparison.OrdinalIgnoreCase)>=0))
                appId=installed.Substring(AppsFolder.Length);
        }else if(installed!=null&&(!LocalFile(path)||!File.Exists(path)||IsHelper(path))){
            path=installed;
        }
        if(!Packaged.ValidId(appId))appId=null;
        if(!LocalFile(path)||String.Equals(Path.GetFileName(path),"ApplicationFrameHost.exe",StringComparison.OrdinalIgnoreCase))path=null;
        string token=key+"\n"+(appId??path);
        ImageSource image;
        if(cache.TryGetValue(token,out image))return image;
        try{
            var bitmap=Packaged.Icon(appId)??WindowList.ExecutableIcon(path);
            if(bitmap!=null){
                image=Frame(bitmap);
                if(image!=null){
                    if(history.Count>=64)cache.Remove(history.Dequeue());
                    history.Enqueue(token);cache[token]=image;
                    return image;
                }
            }
            var small=WindowList.WindowIcon(window);
            if(small!=null){
                image=Frame(small);
                if(image!=null)return image;
            }
        }catch{ /* Invalid or disappearing application resources must not break the Dock. */ }
        return id>=0?Art.Icon(id):Fallback(key);
    }
    static bool LocalFile(string path){
        return !String.IsNullOrEmpty(path)&&path.Length>3&&path[1]==':'&&path[2]=='\\'&&
            path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
    }
    static bool IsHelper(string path){
        switch(Path.GetFileNameWithoutExtension(path).ToLowerInvariant()){
            case "steamwebhelper":case "wechatappex":case "qqmusicexternal":return true;
            default:return false;
        }
    }

    // Ignore transparent source padding, keep the original aspect ratio and
    // distinguish an existing squircle from a free-standing logo.
    internal static ImageSource Frame(BitmapSource input){
        int w=input.PixelWidth,h=input.PixelHeight;
        if(w<1||h<1||w>1024||h>1024)return null;
        var pixels=new byte[w*h*4];
        BitmapSource src=input.Format==PixelFormats.Bgra32?input:new FormatConvertedBitmap(input,PixelFormats.Bgra32,null,0);
        src.CopyPixels(pixels,w*4,0);
        int left=w,right=-1,top=h,bottom=-1,solid=0,light=0;
        for(int y=0,p=0;y<h;y++){
            for(int x=0;x<w;x++,p+=4){
                if(pixels[p+3]<32)continue;
                if(x<left)left=x;if(x>right)right=x;
                if(y<top)top=y;if(y>bottom)bottom=y;
                if(pixels[p+3]<160)continue;
                solid++;
                if(pixels[p]>206&&pixels[p+1]>206&&pixels[p+2]>206)light++;
            }
        }
        if(right<left||bottom<top)return null;
        int width=right-left+1,height=bottom-top+1;
        bool tile=solid>.88*width*height&&Math.Abs(width-height)<=.05*Math.Max(width,height);
        bool white=solid>0&&light>.84*solid;
        var crop=new CroppedBitmap(input,new Int32Rect(left,top,width,height));
        crop.Freeze();
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            dc.PushClip(Art.Shape);
            dc.DrawGeometry(white?Art.G("3B3D46","171921"):Art.G("FFFFFF","EFF1F6"),null,Art.Shape);
            // Bleed existing backplates just past the clip to avoid a second rim.
            double scale=tile?65.5/Math.Min(width,height):52.0/Math.Max(width,height);
            double x=width*scale,y=height*scale;
            dc.DrawImage(crop,new Rect((64-x)/2,(64-y)/2,x,y));
            Art.Rim(dc);
            dc.Pop();
        }
        group.Freeze();
        return new DrawingImage(group);
    }
    static ImageSource Fallback(string key){
        bool settings=key=="systemsettings";
        string letter=settings?"\uE713":String.IsNullOrEmpty(key)?"?":key.Substring(0,1).ToUpperInvariant();
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            dc.PushClip(Art.Shape);
            dc.DrawGeometry(Art.G("FAFCFF","DFE7F8"),null,Art.Shape);
            var text=new FormattedText(letter,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                new Typeface(settings?"Segoe Fluent Icons":"Segoe UI Semibold"),settings?43:34,Art.B("2453A8"),1.5);
            dc.DrawText(text,new Point(32-text.Width/2,32-text.Height/2));
            Art.Rim(dc);
            dc.Pop();
        }
        group.Freeze();
        return new DrawingImage(group);
    }
}
