using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;

// Keep shell objects on their STA. Only frozen icons and plain strings reach WPF.
sealed class LaunchApp {
    public string id,name,target,local;
    public ImageSource image;
}
static class LaunchCatalog {
    [DllImport("shell32.dll")]static extern int SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)]object item,out IntPtr pidl);
    [DllImport("shell32.dll")]static extern int SHCreateItemFromIDList(IntPtr pidl,ref Guid iid,out ImageFactory factory);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr b);
    [StructLayout(LayoutKind.Sequential)]struct Pixels{public int w,h;}
    [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ImageFactory{[PreserveSig]int GetImage(Pixels size,int flags,out IntPtr h);}
    static ImageSource Icon(object entry,string id){
        IntPtr pidl=IntPtr.Zero,bitmap=IntPtr.Zero;ImageFactory factory=null;
        try{
            Guid iid=typeof(ImageFactory).GUID;
            if(id==Packaged.ChatGPT){var logo=Packaged.Icon(id);if(logo!=null){var art=AppIcons.Frame(logo);if(art!=null){art.Freeze();return art;}}}
            if(SHGetIDListFromObject(entry,out pidl)==0&&pidl!=IntPtr.Zero&&
                SHCreateItemFromIDList(pidl,ref iid,out factory)==0&&factory!=null&&
                factory.GetImage(new Pixels{w=128,h=128},4,out bitmap)==0&&bitmap!=IntPtr.Zero){
                var raw=Imaging.CreateBitmapSourceFromHBitmap(bitmap,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                raw.Freeze();var framed=AppIcons.Frame(raw);if(framed!=null){framed.Freeze();return framed;}
            }
        }catch{}finally{
            if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
            if(factory!=null)Marshal.ReleaseComObject(factory);
            if(pidl!=IntPtr.Zero)Marshal.FreeCoTaskMem(pidl);
        }
        return null;
    }
    static object Call(object obj,string member,params object[] args){
        return obj.GetType().InvokeMember(member,BindingFlags.InvokeMethod|BindingFlags.GetProperty,null,obj,args);
    }
    static void Free(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
    // Re-resolve a selection against the live application list. Layout files never supply launch commands.
    internal static bool Visit(string launch,Action<List<LaunchApp>> ready,Action<LaunchApp> icon,Func<bool> canceled,HashSet<string> cached){
        object shell=null,folder=null,items=null;
        var entries=new List<object>();
        var apps=new List<LaunchApp>();
        var known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            folder=Call(shell,"NameSpace","shell:AppsFolder");
            items=Call(folder,"Items");
            int count=(int)Call(items,"Count");
            for(int i=0;i<count;i++){
                if(canceled())return false;
                object entry=null;
                try{
                    entry=Call(items,"Item",i);
                    var id=(string)Call(entry,"Path");
                    if(String.IsNullOrWhiteSpace(id)||!known.Add(id))continue;
                    if(launch!=null){
                        if(!String.Equals(launch,id,StringComparison.OrdinalIgnoreCase))continue;
                        Call(entry,"InvokeVerb");return true;
                    }
                    var name=(string)Call(entry,"Name");
                    if(String.IsNullOrWhiteSpace(name))continue;
                    string target=null;
                    try{target=Call(entry,"ExtendedProperty","System.Link.TargetParsingPath") as string;}catch{}
                    apps.Add(new LaunchApp{id=id,name=name,target=target});entries.Add(entry);entry=null;
                }catch{if(launch!=null&&known.Contains(launch))throw;}
                finally{Free(entry);}
            }
            if(launch!=null)return false;
            ready(apps);
            for(int i=0;i<apps.Count&&!canceled();i++){
                var app=apps[i];if(cached!=null&&cached.Contains(app.id))continue;
                var source=Icon(entries[i],app.id);
                if(source!=null)icon(new LaunchApp{id=app.id,name=app.name,image=source});
            }
            return true;
        }finally{
            foreach(var entry in entries)Free(entry);
            Free(items);Free(folder);Free(shell);
        }
    }
    internal static void Worker(Action action){
        var t=new Thread(new ThreadStart(action)){IsBackground=true,Name="IslandDock AppsFolder"};
        t.SetApartmentState(ApartmentState.STA);t.Start();
    }
}

sealed class LaunchSlot {
    public string id;
    public string title;
    public List<LaunchSlot> children;
    internal bool Folder{get{return children!=null;}}
    internal string Label(Dictionary<string,LaunchApp> apps){return Folder?title:apps[id].name;}
}
sealed class LaunchLayout {
    internal readonly List<LaunchSlot> root=new List<LaunchSlot>();
    internal readonly Dictionary<string,LaunchApp> apps=new Dictionary<string,LaunchApp>(StringComparer.OrdinalIgnoreCase);
    internal LaunchLayout(IEnumerable<LaunchApp> found,string json){
        foreach(var a in found)apps[a.id]=a;
        var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<LaunchSlot> saved=null;
        try{if(!String.IsNullOrEmpty(json))saved=new JavaScriptSerializer().Deserialize<List<LaunchSlot>>(json);}catch{}
        if(saved!=null)foreach(var item in saved){
            if(item==null)continue;
            if(!item.Folder){if(Available(item,used))root.Add(item);continue;}
            var members=item.children.Where(x=>Available(x,used)).ToList();
            if(members.Count>0)root.Add(new LaunchSlot{title=String.IsNullOrWhiteSpace(item.title)?"文件夹":item.title,children=members});
        }
        foreach(var a in found)if(used.Add(a.id))root.Add(new LaunchSlot{id=a.id});
    }
    bool Available(LaunchSlot item,HashSet<string> used){
        return item!=null&&!item.Folder&&item.id!=null&&apps.ContainsKey(item.id)&&used.Add(item.id);
    }
    internal List<LaunchSlot> Search(string text){
        var query=text.Trim();
        return root.SelectMany(x=>x.Folder?x.children:new List<LaunchSlot>{x})
            .Where(x=>apps[x.id].name.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0)
            .OrderBy(x=>apps[x.id].name.StartsWith(query,StringComparison.CurrentCultureIgnoreCase)?0:1)
            .ThenBy(x=>apps[x.id].name.Length).ToList();
    }
    internal void Move(List<LaunchSlot> from,LaunchSlot item,int index){
        int old=from.IndexOf(item);if(old<0)return;
        from.RemoveAt(old);
        if(old<index)index--;
        from.Insert(Math.Max(0,Math.Min(index,from.Count)),item);
    }
    internal LaunchSlot Join(LaunchSlot item,LaunchSlot target){
        if(item==target||item.Folder||!root.Contains(target)||!root.Remove(item))return null;
        if(target.Folder){target.children.Add(item);return target;}
        var folder=new LaunchSlot{title="新建文件夹",children=new List<LaunchSlot>{target,item}};
        root[root.IndexOf(target)]=folder;return folder;
    }
    internal void Extract(LaunchSlot folder,LaunchSlot item){
        int pos=root.IndexOf(folder);if(pos<0||!folder.children.Remove(item))return;
        root.Insert(pos+1,item);
        if(folder.children.Count==0)root.Remove(folder);
    }
    internal void Ungroup(LaunchSlot folder){
        int pos=root.IndexOf(folder);if(pos<0||!folder.Folder)return;
        root.RemoveAt(pos);root.InsertRange(pos,folder.children);
    }
}