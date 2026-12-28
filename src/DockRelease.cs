using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

sealed class DockRelease {
    internal const string Repo="https://github.com/Sakura083111/IslandDock";
    const string Latest="https://api.github.com/repos/Sakura083111/IslandDock/releases/latest";
    internal static readonly Version Current=new Version(typeof(DockRelease).Assembly.GetName().Version.ToString(3));
    internal readonly Version Version;
    readonly string url,hash;
    readonly long size;
    class Asset {
        public string name{get;set;}
        public string digest{get;set;}
        public string browser_download_url{get;set;}
        public long size{get;set;}
        public string state{get;set;}
    }
    class Release {
        public string tag_name{get;set;}
        public bool prerelease{get;set;}
        public bool draft{get;set;}
        public Asset[] assets{get;set;}
    }
    DockRelease(Version version,Asset asset){
        Version=version;url=asset.browser_download_url;size=asset.size;hash=asset.digest.Substring(7);
    }
    internal static DockRelease Parse(string json,Version installed){
        var data=new JavaScriptSerializer().Deserialize<Release>(json);
        if(data==null||String.IsNullOrEmpty(data.tag_name))throw new InvalidDataException();
        if(data.draft||data.prerelease)return null;
        Version v;
        if(!Regex.IsMatch(data.tag_name,@"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z")
            ||!System.Version.TryParse(data.tag_name.Substring(1),out v)||"v"+v!=data.tag_name
            ||v.Major>65534||v.Minor>65534||v.Build>65534)throw new InvalidDataException();
        if(v<=installed)return null;
        string name="IslandDock-Setup-"+v+"-x64.exe";
        string expected=Repo+"/releases/download/v"+v+"/"+name;
        foreach(var a in data.assets??new Asset[0]){
            if(a!=null&&a.name==name&&a.browser_download_url==expected&&a.state=="uploaded"
                &&a.size>0&&a.size<=128*1024*1024&&Regex.IsMatch(a.digest??"",@"\Asha256:[A-Fa-f0-9]{64}\z"))
                return new DockRelease(v,a);
        }
        throw new InvalidDataException();
    }
    static void Fetch(string address,Stream output,long limit,Action<int> progress){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var elapsed=Stopwatch.StartNew();
        for(int hop=0;hop<4;hop++){
            var req=(HttpWebRequest)WebRequest.Create(address);
            req.UserAgent="IslandDock-Updater";
            req.AllowAutoRedirect=false;
            req.Timeout=15000;req.ReadWriteTimeout=15000;
            using(var res=(HttpWebResponse)req.GetResponse()){
                int status=(int)res.StatusCode;
                if(status==301||status==302||status==303||status==307||status==308){
                    var next=new Uri(req.RequestUri,res.Headers["Location"]);
                    if(progress==null||next.Scheme!="https"||!next.IsDefaultPort||next.UserInfo!=""||
                       (next.Host!="release-assets.githubusercontent.com"&&next.Host!="objects.githubusercontent.com"))
                        throw new InvalidDataException();
                    address=next.AbsoluteUri;
                    continue;
                }
                if(status!=200||res.ContentLength>limit)throw new InvalidDataException();
                using(var input=res.GetResponseStream()){
                    byte[] buffer=new byte[32768];
                    int count,last=-1;
                    while((count=input.Read(buffer,0,buffer.Length))>0){
                        if(output.Length+count>limit||elapsed.Elapsed.TotalSeconds>120)throw new InvalidDataException();
                        output.Write(buffer,0,count);
                        int percent=(int)(output.Length*100/limit);
                        if(progress!=null&&percent!=last){progress(percent);last=percent;}
                    }
                }
                return;
            }
        }
        throw new InvalidDataException();
    }
    internal static DockRelease Check(Version installed){
        using(var data=new MemoryStream()){
            Fetch(Latest,data,2*1024*1024,null);
            return Parse(Encoding.UTF8.GetString(data.ToArray()),installed);
        }
    }
    internal void Download(string file,Action<int> progress){
        using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            Fetch(url,output,size,progress);
    }
    internal void Verify(FileStream stream){
        if(stream.Length!=size)throw new InvalidDataException();
        using(var algo=SHA256.Create()){
            string actual=BitConverter.ToString(algo.ComputeHash(stream)).Replace("-","");
            if(!actual.Equals(hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        }
        var info=FileVersionInfo.GetVersionInfo(stream.Name);
        if(info.ProductName!="IslandDock"||info.ProductVersion!=Version+".0")throw new InvalidDataException();
    }
    // Keep the verified installer read-locked until NSIS has staged both payloads.
    internal void Prepare(string directory,Action<int> progress){
        string file=Path.Combine(directory,".island-update-"+Guid.NewGuid().ToString("N")+".exe");
        try{
            // An offer can remain open while a release is withdrawn or replaced.
            var latest=Check(Current);
            if(latest==null||latest.Version!=Version||latest.hash!=hash)throw new InvalidDataException();
            Download(file,progress);
            progress(101);
            using(var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                Verify(stream);
                Handoff(file,directory);
            }
        }catch{
            try{File.Delete(file);}catch{}
            throw;
        }
    }
    internal static void Handoff(string file,string directory){
        string id=Process.GetCurrentProcess().Id.ToString();
        using(var ready=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\IslandDock.Update."+id)){
            var start=new ProcessStartInfo(file,"/S /ISLANDUPDATE="+id+" /D="+directory.TrimEnd('\\')){
                WorkingDirectory=directory,UseShellExecute=false};
            using(var installer=Process.Start(start)){
                for(int i=0;i<150;i++){
                    if(ready.WaitOne(200))return;
                    if(installer.HasExited)break;
                }
                throw new IOException("Installer failed to prepare");
            }
        }
    }
    internal static void Cleanup(){
        try{
            foreach(string f in Directory.GetFiles(Shell.root,".island-update-*.exe")){
                if(Regex.IsMatch(Path.GetFileName(f),@"\A\.island-update-[a-f0-9]{32}\.exe\z")){
                    try{File.Delete(f);}catch{}
                }
            }
        }catch{}
    }
}
