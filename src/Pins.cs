using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

static class LocalSettings {
    internal static void Write(string path,object value){
        string temp=path+".new";
        File.WriteAllText(temp,new JavaScriptSerializer().Serialize(value));
        if(File.Exists(path))File.Replace(temp,path,null);
        else File.Move(temp,path);
    }
}

partial class Dock {
    class PinEntry {
        public string key,label,launcher,iconPath,catalog;
    }
    class Layout {
        public List<PinEntry> pins=new List<PinEntry>();
        public List<string> order=new List<string>();
    }
    static readonly string layoutPath=Path.Combine(Shell.root,"dock-layout.json");

    void InsertBeforeUtilities(string key){
        int index=order.FindIndex(k=>k=="@downloads"||k=="@trash");
        order.Insert(index<0?order.Count:index,key);
    }
    internal static bool LocalApp(string path){
        if(String.IsNullOrWhiteSpace(path)||path.Length<4||path[1]!=':'||path[2]!='\\')return false;
        string ext=Path.GetExtension(path);
        return ext.Equals(".exe",StringComparison.OrdinalIgnoreCase)||ext.Equals(".lnk",StringComparison.OrdinalIgnoreCase);
    }
    const string appsFolder=@"shell:AppsFolder\";
    static bool StoreApp(string path){
        return path!=null&&path.StartsWith(appsFolder,StringComparison.Ordinal)
            &&Packaged.ValidId(path.Substring(appsFolder.Length));
    }
    static Slot FromPin(PinEntry pin){
        int id=Array.IndexOf(WindowList.keys,pin.key);
        bool catalog=!String.IsNullOrWhiteSpace(pin.catalog);
        if(!catalog&&String.IsNullOrEmpty(pin.launcher))return id<0||actions[id]==null?null:new Slot(id);
        bool store=StoreApp(pin.launcher);
        if(!catalog&&!store&&!LocalApp(pin.launcher)&&pin.launcher!="ms-settings:")return null;
        string iconPath=LocalApp(pin.iconPath)?pin.iconPath:null;
        if(!store&&LocalApp(pin.launcher)&&!File.Exists(iconPath)){
            try{iconPath=ResolveShortcut(pin.launcher);}catch{iconPath=null;}
        }
        var app=new AppWindow{key=pin.key,exe=pin.key,title=pin.label??pin.key,path=iconPath,
            appId=store?pin.launcher.Substring(appsFolder.Length):null};
        var slot=id>=0?new Slot(id,iconPath,app.appId):new Slot(app);
        slot.catalog=pin.catalog;
        slot.launcher=pin.launcher;
        slot.iconPath=iconPath;
        if(!String.IsNullOrWhiteSpace(pin.label))slot.label=pin.label;
        return slot;
    }
    void RestoreLayout(){
        try{
            if(File.Exists(layoutPath)){
                var layout=new JavaScriptSerializer().Deserialize<Layout>(File.ReadAllText(layoutPath));
                var browser=Browser();
                browserKey=browser==null?null:WindowList.Map(Path.GetFileNameWithoutExtension(browser).ToLowerInvariant());
                builtins.Clear();
                foreach(var pin in layout.pins){
                    if(pin==null||String.IsNullOrEmpty(pin.key)||pin.key=="@apps")continue;
                    var slot=FromPin(pin);
                    if(slot!=null)builtins[slot.key]=slot;
                }
                builtins["@apps"]=new Slot(1);
                order.AddRange(layout.order.Where(k=>!String.IsNullOrEmpty(k)).Distinct());
            }else{
                DefaultPins();
                if(File.Exists(sortFile))order.AddRange(File.ReadLines(sortFile).Where(k=>k.Length>0).Distinct());
            }
        }catch{
            DefaultPins();
            order.Clear();
        }
        AddDefaultsInOrder();
    }
    void SaveLayout(){
        var layout=new Layout{order=order};
        foreach(var s in builtins.Values)
            layout.pins.Add(new PinEntry{key=s.key,label=s.label,launcher=s.launcher,iconPath=s.iconPath,catalog=s.catalog});
        try{LocalSettings.Write(layoutPath,layout);}
        catch(Exception e){MessageBox.Show("无法保存 Dock 设置。\n"+e.Message,"浮岛 Dock");}
    }
    void ResetPins(){
        if(MessageBox.Show("恢复默认常驻应用和图标顺序？","浮岛 Dock",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
        actions=DiscoverApps();
        DefaultPins();
        order.Clear();
        AddDefaultsInOrder();
        RefreshApps();
        SaveLayout();
    }
    internal void AddPinnedLinks(Action<string,Action> add){
        foreach(var item in slots.Where(s=>builtins.ContainsKey(s.key)&&!s.key.StartsWith("@"))){
            var slot=item;
            add(slot.label,()=>ActivateSlot(slot));
        }
    }
    internal void LaunchPinned(Slot item){
        if(item.key=="@desktop"){OpenFinder();return;}
        if(item.key=="@apps"){OpenLaunchpad();return;}
        if(item.catalog!=null){Launchpad.StartRegistered(item.catalog,Dispatcher);return;}
        string path=item.launcher;
        if(path==null&&item.fixedId>=0)path=actions[item.fixedId];
        if(!String.IsNullOrEmpty(path)&&(path.StartsWith("shell:")||path=="ms-settings:"||File.Exists(path))){
            Shell.Open(path);
            return;
        }
        if(item.key=="qqmusic"&&MediaSource.OpenQQ())return;
        if(MessageBox.Show("找不到 "+item.label+"，要重新选择它的程序或快捷方式吗？","浮岛 Dock",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
            PickApps();
    }
    void ToggleSlot(Slot item){
        if(item.key=="@apps"||item.key=="@desktop")return;
        if(!builtins.Remove(item.key)){
            var w=item.windows.FirstOrDefault(a=>a.Valid());
            if(w==null)return;
            string id=w.appId??Packaged.Id(w.hwnd);
            string path=w.key=="systemsettings"?"ms-settings:":id!=null?appsFolder+id:w.path;
            if(item.fixedId>=0&&File.Exists(actions[item.fixedId]))path=actions[item.fixedId];
            if(path==null||(!StoreApp(path)&&path!="ms-settings:"&&!LocalApp(path))||item.key.StartsWith("frame:")){
                PickApps();
                return;
            }
            builtins[item.key]=FromPin(new PinEntry{key=item.key,label=item.label,launcher=path,iconPath=w.path});
        }
        SaveLayout();
        RefreshApps();
    }
    internal static string ResolveShortcut(string path){
        if(!path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))return path;
        object shell=null,link=null;
        try{
            var type=Type.GetTypeFromProgID("WScript.Shell");
            shell=Activator.CreateInstance(type);
            link=type.InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{path});
            return (string)link.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.GetProperty,null,link,null);
        }finally{
            if(link!=null)Marshal.ReleaseComObject(link);
            if(shell!=null)Marshal.ReleaseComObject(shell);
        }
    }
    void AddApps(string[] paths){
        bool failed=false;
        foreach(string path in paths){
            try{
                if(!LocalApp(path)||!File.Exists(path)){failed=true;continue;}
                string target=ResolveShortcut(path);
                if(!LocalApp(target)||!File.Exists(target)){failed=true;continue;}
                string key=WindowList.Map(Path.GetFileNameWithoutExtension(target).ToLowerInvariant());
                if(String.IsNullOrEmpty(key)||key.StartsWith("@")||key=="islanddock"){failed=true;continue;}
                int id=Array.IndexOf(WindowList.keys,key);
                string label=path==target&&id>=0?labels[id]:Path.GetFileNameWithoutExtension(path);
                var slot=FromPin(new PinEntry{key=key,label=label,launcher=path,iconPath=target});
                builtins[key]=slot;
                if(!order.Contains(key))InsertBeforeUtilities(key);
            }catch{failed=true;}
        }
        SaveLayout();
        RefreshApps();
        if(failed)MessageBox.Show("部分项目无法添加。请选择本机应用程序或指向程序的快捷方式。商店应用可以打开后右键固定。","浮岛 Dock");
    }
    internal void PickApps(){
        var select=new OpenFileDialog{Title="添加常驻应用",Multiselect=true,DereferenceLinks=false,
            Filter="应用程序与快捷方式|*.exe;*.lnk"};
        if(select.ShowDialog()==true)AddApps(select.FileNames);
    }
    void AcceptAppDrops(){
        canvas.AllowDrop=true;
        canvas.DragOver+=(sender,e)=>{
            e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;
        };
        canvas.Drop+=(sender,e)=>{
            var files=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(files==null)return;
            e.Handled=true;
            AddApps(files);
        };
    }
}
