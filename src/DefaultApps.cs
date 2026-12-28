using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

partial class Dock {
    [DllImport("shlwapi.dll",CharSet=CharSet.Unicode)]
    static extern int AssocQueryString(uint flags,uint kind,string association,string verb,StringBuilder output,ref uint length);

    static string RegisteredApp(string exe){
        foreach(string hive in new[]{"HKEY_CURRENT_USER","HKEY_LOCAL_MACHINE"}){
            try{
                string path=Registry.GetValue(hive+@"\Software\Microsoft\Windows\CurrentVersion\App Paths\"+exe,"",null) as string;
                if(path!=null){
                    path=Environment.ExpandEnvironmentVariables(path.Trim('"'));
                    if(LocalApp(path)&&File.Exists(path)&&String.Equals(Path.GetFileName(path),exe,StringComparison.OrdinalIgnoreCase))
                        return path;
                }
            }catch{}
        }
        return null;
    }
    static string Browser(){
        try{
            uint n=2048;
            var exe=new StringBuilder((int)n);
            if(AssocQueryString(0x1000,2,"https","open",exe,ref n)==0){
                string path=exe.ToString();
                string name=Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                // With no browser association Windows can return OpenWith.exe.
                if(LocalApp(path)&&File.Exists(path)&&name!="explorer"&&name!="islanddock"&&
                    !String.Equals(Path.GetDirectoryName(path),Environment.SystemDirectory,StringComparison.OrdinalIgnoreCase))return path;
            }
        }catch{}
        return null;
    }

    // Probe only known local launcher names. Desktop links may be absent or stale.
    internal static string FindProgram(string key,string[] links,params string[] executables){
        foreach(string link in links){
            if(!LocalApp(link)||!File.Exists(link))continue;
            try{
                var path=ResolveShortcut(link);
                if(LocalApp(path)&&File.Exists(path)&&WindowList.Map(Path.GetFileNameWithoutExtension(path).ToLowerInvariant())==key)
                    return path;
            }catch{}
        }
        foreach(string exe in executables){
            var path=RegisteredApp(exe);
            if(path!=null)return path;
        }
        return null;
    }
    static string FindDefault(int id,string[] names,params string[] files){
        var candidates=new System.Collections.Generic.List<string>();
        foreach(string name in names){
            string stem=Path.GetFileName(name);
            candidates.Add(Shell.Desktop(stem,true));
            candidates.Add(Shell.Desktop(stem,false));
            foreach(var folder in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms}){
                string root=Environment.GetFolderPath(folder);
                if(!String.IsNullOrEmpty(root)){
                    candidates.Add(Path.Combine(root,name+".lnk"));
                    candidates.Add(Path.Combine(root,stem+".lnk"));
                }
            }
        }
        return FindProgram(WindowList.keys[id],candidates.ToArray(),files);
    }
    static string[] DiscoverApps(){
        const string chat=Packaged.ChatGPT;
        var chatPath=FindDefault(5,new[]{"ChatGPT"},"ChatGPT.exe");
        if(chatPath==null&&Packaged.Exists(chat))chatPath=appsFolder+chat;
        return new[]{
            "shell:Desktop","shell:AppsFolder",
            FindDefault(2,new[]{"Google Chrome"},"chrome.exe"),
            FindDefault(3,new[]{@"微信\微信",@"WeChat\WeChat",@"Weixin\Weixin"},"Weixin.exe","WeChat.exe"),
            FindDefault(4,new[]{@"腾讯软件\QQ音乐\QQ音乐",@"QQ音乐\QQ音乐",@"QQMusic\QQMusic"},"QQMusic.exe"),
            chatPath,
            FindDefault(6,new[]{@"Visual Studio Code\Visual Studio Code"},"Code.exe"),
            FindDefault(7,new[]{@"剪映专业版\剪映专业版"},"JianyingPro.exe"),
            FindDefault(8,new[]{@"Steam\Steam"},"Steam.exe"),
            "shell:Downloads","shell:RecycleBinFolder"
        };
    }
    static Slot BrowserSlot(string path){
        if(!LocalApp(path)||!File.Exists(path))return null;
        var file=Path.GetFileNameWithoutExtension(path);
        var key=WindowList.Map(file.ToLowerInvariant());
        int id=Array.IndexOf(WindowList.keys,key);
        var slot=id>=0?new Slot(id,path):new Slot(new AppWindow{key=key,exe=file,title=file,path=path});
        slot.iconPath=slot.launcher=path;
        return slot;
    }
    void DefaultPins(){
        SetDefaults(BrowserSlot(Browser()??actions[2]??RegisteredApp("msedge.exe")));
    }
    string browserKey;
    void SetDefaults(Slot browser){
        builtins.Clear();
        browserKey=browser==null?null:browser.key;
        for(int i=0;i<WindowList.keys.Length;i++){
            if(i==2){
                if(browser!=null)builtins[browser.key]=browser;
                continue;
            }
            if(!String.IsNullOrEmpty(actions[i])&&!builtins.ContainsKey(WindowList.keys[i])){
                var slot=new Slot(i);
                builtins.Add(slot.key,slot);
            }
        }
    }
    void AddDefaultsInOrder(){
        builtins["@desktop"]=new Slot(0);
        order.Remove("@desktop");order.Insert(0,"@desktop");
        order.Remove("@apps");order.Insert(1,"@apps");
        foreach(string key in WindowList.keys){
            if(builtins.ContainsKey(key)&&!order.Contains(key))order.Add(key);
        }
        foreach(string key in builtins.Keys){
            if(order.Contains(key))continue;
            int index=order.IndexOf("@apps");
            if(key==browserKey&&index>=0)order.Insert(index+1,key);else InsertBeforeUtilities(key);
        }
    }
}
