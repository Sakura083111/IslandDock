using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

static class MediaSource {
    internal static string Key(string id){
        if(String.IsNullOrWhiteSpace(id))return "";
        string key=id.ToLowerInvariant();
        try{key=Path.GetFileName(key);}catch(ArgumentException){return "";}
        if(key.EndsWith(".exe"))key=key.Substring(0,key.Length-4);
        if(key.Contains("qqmusic")||key.Contains("qq音乐"))return "qqmusic";
        if(key.Contains("neteasecloudmusic")||key.Contains("cloudmusic"))return "cloudmusic";
        if(key.Contains("spotify"))return "spotify";
        if(key=="microsoft.microsoftedge"||key.StartsWith("microsoft.microsoftedge_")||key.StartsWith("msedge."))return "msedge";
        if(key.StartsWith("chrome."))return "chrome";
        if(key.Contains("zunemusic"))return "microsoft.media.player";
        return WindowList.Map(key);
    }
    internal static string Name(string id){
        switch(Key(id)){
            case "qqmusic":return "QQ 音乐";
            case "cloudmusic":return "网易云音乐";
            case "spotify":return "Spotify";
            case "chrome":return "Chrome";
            case "msedge":return "Microsoft Edge";
            case "microsoft.media.player":return "媒体播放器";
            default:return "播放应用";
        }
    }
    internal static bool OpenQQ(){
        var path=Dock.actions[4];
        if(!File.Exists(path))return false;
        Shell.Open(path);
        return true;
    }
    internal static AppWindow Find(string id,List<AppWindow> apps){
        if(String.IsNullOrWhiteSpace(id))return null;
        string key=Key(id);
        AppWindow match=null;
        foreach(var app in apps){
            if(!app.Valid())continue;
            string identity=app.appId??Packaged.Id(app.hwnd,true);
            if(String.Equals(identity,id,StringComparison.OrdinalIgnoreCase))return app;
            if(match==null&&(app.key==key||String.Equals(app.path,id,StringComparison.OrdinalIgnoreCase)))match=app;
        }
        return match;
    }
    internal static bool Open(string id){
        if(String.IsNullOrWhiteSpace(id))return false;
        var match=Find(id,WindowList.Read());
        if(match!=null){match.Activate();return true;}
        if(Packaged.ValidId(id)&&Packaged.Icon(id)!=null){
            Shell.Open(@"shell:AppsFolder\"+id);
            return true;
        }
        return Key(id)=="qqmusic"&&OpenQQ();
    }
}
