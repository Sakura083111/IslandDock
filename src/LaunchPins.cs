using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

sealed partial class Launchpad {
    internal Dock dock;
    readonly Border addButton=new Border();
    bool picking;
    static readonly string manualPath=Path.Combine(Shell.root,"portable-apps.json");
    readonly List<string> manual=new List<string>();
    void SetupPicker(){
        try{
            if(File.Exists(manualPath)){
                var paths=new JavaScriptSerializer().Deserialize<string[]>(File.ReadAllText(manualPath));
                manual.AddRange(paths.Where(Dock.LocalApp).Distinct(StringComparer.OrdinalIgnoreCase));
            }
        }catch{note.Text="无法读取手动添加的应用";}
        addButton.Child=Label("＋ 添加应用",14);
        addButton.Width=102;addButton.Height=35;addButton.CornerRadius=new CornerRadius(12);
        addButton.BorderBrush=Art.B("66FFFFFF");addButton.BorderThickness=new Thickness(1);
        addButton.Background=Art.B("28FFFFFF");addButton.Cursor=Cursors.Hand;
        addButton.ToolTip="选择本机程序或快捷方式，可多选";
        addButton.MouseEnter+=delegate{addButton.Background=Art.B("48FFFFFF");};
        addButton.MouseLeave+=delegate{addButton.Background=Art.B("28FFFFFF");};
        addButton.MouseLeftButtonUp+=(s,e)=>{
            if(pressed!=null||layout==null||e.ChangedButton!=MouseButton.Left)return;
            e.Handled=true;
            var picker=new OpenFileDialog{Title="添加应用到启动台",Multiselect=true,DereferenceLinks=false,
                Filter="应用程序与快捷方式|*.exe;*.lnk"};
            picking=true;
            try{if(picker.ShowDialog(this)==true)AddManual(picker.FileNames);}
            finally{picking=false;search.Focus();}
        };
        scene.Children.Add(addButton);
        At(addButton,Math.Min(Width-110,Width/2+142),Math.Max(10,Height*.045));
    }
    static string Portable(string file){
        try{
            if(!Dock.LocalApp(file)||!File.Exists(file))return null;
            string target=Dock.ResolveShortcut(file);
            if(Dock.LocalApp(target)&&target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&File.Exists(target))return target;
        }catch{}
        return null;
    }
    IEnumerable<LaunchApp> ManualApps(){
        foreach(var file in manual){
            var target=Portable(file);
            var id="manual:"+file;
            cache[id]=AppIcons.Load(id,target,null,IntPtr.Zero);
            yield return new LaunchApp{id=id,name=Path.GetFileNameWithoutExtension(file),local=file,target=target};
        }
    }
    bool WriteManual(List<string> paths){
        try{LocalSettings.Write(manualPath,paths);manual.Clear();manual.AddRange(paths);return true;}
        catch(Exception e){note.Text="保存应用列表失败："+e.Message;return false;}
    }
    void AddManual(string[] files){
        var next=new List<string>(manual);
        int skipped=0;
        foreach(var file in files){
            if(Portable(file)==null||next.Contains(file,StringComparer.OrdinalIgnoreCase)){skipped++;continue;}
            next.Add(file);
        }
        int count=next.Count-manual.Count;
        if(count==0){note.Text="未添加。请检查是否重复，或选择有效的本机程序和快捷方式";return;}
        if(!WriteManual(next))return;
        search.Clear();
        int first=layout.root.Count;
        foreach(var app in ManualApps()){
            if(layout.apps.ContainsKey(app.id))continue;
            layout.apps.Add(app.id,app);layout.root.Add(new LaunchSlot{id=app.id});
        }
        page=first/capacity;Draw(false);
        note.Text="已添加 "+count+" 个应用"+(skipped>0?"，跳过 "+skipped+" 个重复或无效项目":"")+"    ·    拖到 Dock 即可常驻";
        Save();
    }
    void RemoveManual(LaunchApp app){
        if(!WriteManual(manual.Where(x=>x!=app.local).ToList()))return;
        foreach(var f in layout.root.Where(x=>x.Folder))f.children.RemoveAll(x=>x.id==app.id);
        layout.root.RemoveAll(x=>x.Folder?x.children.Count==0:x.id==app.id);
        if(folder!=null&&folder.children.Count==0){folder=null;page=homePage;}
        layout.apps.Remove(app.id);cache.Remove(app.id);Changed();
    }
    void Pin(LaunchApp app,int? position){
        Draw(false);
        if(app.local!=null&&Portable(app.local)==null){note.Text="无法固定，请检查原文件是否存在";return;}
        note.Text=dock.PinApp(app,position)?"已常驻 Dock  ·  "+app.name:"无法固定此应用";
    }
}

partial class Dock {
    readonly Border pinMarker=new Border{Width=4,Background=Art.B("E9F8FF"),CornerRadius=new CornerRadius(2),IsHitTestVisible=false};
    internal int PinPosition(Point screen){
        if(plate==null||!plate.IsLoaded)return -1;
        var p=plate.PointFromScreen(screen);
        if(p.X<0||p.X>plate.ActualWidth||p.Y< -9||p.Y>plate.ActualHeight+8)return -1;
        var x=canvas.PointFromScreen(screen).X;
        int i=2;
        while(i<split&&x>centers[i])i++;
        return i;
    }
    internal void ClearPreview(){canvas.Children.Remove(pinMarker);}
    internal bool PreviewPin(Point screen){
        int i=PinPosition(screen);
        if(i<0){ClearPreview();return false;}
        if(!canvas.Children.Contains(pinMarker))canvas.Children.Add(pinMarker);
        pinMarker.Height=icon;
        Canvas.SetLeft(pinMarker,centers[i-1]+step/2-2);Canvas.SetTop(pinMarker,baseY-icon);
        return true;
    }
    internal bool PinApp(LaunchApp app,int? position){
        bool store=Packaged.ValidId(app.id);
        string target=LocalApp(app.target)?app.target:LocalApp(app.id)?app.id:null;
        string key=target==null?null:WindowList.Map(Path.GetFileNameWithoutExtension(target).ToLowerInvariant());
        if(store){
            key=app.id==Packaged.ChatGPT?"chatgpt":app.id.StartsWith("Microsoft.WindowsNotepad_")?"notepad":
                app.id.StartsWith("Microsoft.WindowsCalculator_")?"calculatorapp":"uwp:"+app.id;
        }
        if(String.IsNullOrEmpty(key)||key.StartsWith("@")||key=="explorer"||key=="rundll32"||key=="cmd")key="catalog:"+app.id;
        var existing=builtins.Values.FirstOrDefault(s=>s.catalog==app.id||s.launcher==(app.local??appsFolder+app.id));
        if(existing!=null)key=existing.key;
        Slot old;
        if(builtins.TryGetValue(key,out old)&&existing==null){
            string prior=old.iconPath??old.launcher??(old.fixedId>=0?actions[old.fixedId]:null);
            if(target!=null&&LocalApp(prior)&&!String.Equals(prior,target,StringComparison.OrdinalIgnoreCase))
                key="catalog:"+app.id;
        }
        var slot=FromPin(new PinEntry{key=key,label=app.name,iconPath=target,
            launcher=app.local??(store?appsFolder+app.id:null),catalog=app.local==null&&!store?app.id:null});
        if(slot==null)return false;
        builtins[key]=slot;
        if(position.HasValue){
            int at=position.Value;
            string before=at<slots.Count?slots[at].key:null;
            if(before!=key){
                order.Remove(key);
                if(before!=null&&order.Contains(before))order.Insert(order.IndexOf(before),key);
                else order.Add(key);
            }
        }else if(!order.Contains(key))InsertBeforeUtilities(key);
        SaveLayout();RefreshApps();return true;
    }
}
