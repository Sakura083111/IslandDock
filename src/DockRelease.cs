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
    const string Sums=Repo+"/releases/latest/download/SHA256SUMS.txt";
    const long MaxBytes=128*1024*1024;
    internal static DateTime ApiRetry;
    internal static readonly string DirectFlag=Path.Combine(Shell.root,"update-direct-retry");
    internal static DockRelease ParseSums(string text,string redirect,Version installed){
        var m=Regex.Match(text,@"\A([0-9a-fA-F]{64})  (IslandDock-Setup-([0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5})-x64\.exe)(?:\r?\n)?\z");
        Version v;
        if(!m.Success||!System.Version.TryParse(m.Groups[3].Value,out v)||v.ToString()!=m.Groups[3].Value||
            v.Major>65534||v.Minor>65534||v.Build>65534)throw new InvalidDataException();
        string root=Repo+"/releases/download/v"+v+"/";
        if(redirect!=root+"SHA256SUMS.txt")throw new InvalidDataException();
        if(v<=installed)return null;
        return new DockRelease(v,new Asset{browser_download_url=root+m.Groups[2].Value,digest="sha256:"+m.Groups[1].Value});
    }
    static string Fetch(string address,Stream output,long limit,Action<int> progress){
        try{return Transfer(address,output,limit,progress,false);}
        catch(WebException ex){
            var response=ex.Response as HttpWebResponse;
            if(response!=null){
                using(response){
                    int status=(int)response.StatusCode;
                    if(address==Latest&&(status==403||status==429)){
                        long reset;
                        int seconds;
                        var until=DateTime.UtcNow.AddHours(1);
                        if(long.TryParse(response.Headers["X-RateLimit-Reset"],out reset)&&reset>0&&reset<253402300799)
                            until=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(reset+1);
                        if(int.TryParse(response.Headers["Retry-After"],out seconds)&&seconds>0&&seconds<86400)
                            until=DateTime.UtcNow.AddSeconds(seconds+1);
                        ApiRetry=until>DateTime.UtcNow?until:DateTime.UtcNow.AddMinutes(1);
                    }
                    if(status<500)throw;
                }
            }
            if(address==Latest||ex.Status==WebExceptionStatus.TrustFailure||!File.Exists(DirectFlag))throw;
            output.SetLength(0);output.Position=0;
            try{return Transfer(address,output,limit,progress,true);}
            catch(WebException retry){if(retry.Response!=null)retry.Response.Dispose();throw;}
        }
    }
    static string Transfer(string address,Stream output,long limit,Action<int> progress,bool direct){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        string releasePath=null;
        var elapsed=Stopwatch.StartNew();
        for(int hop=0;hop<5;hop++){
            var req=(HttpWebRequest)WebRequest.Create(address);
            if(direct)req.Proxy=null;
            req.UserAgent="IslandDock-Updater";
            req.AllowAutoRedirect=false;
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            req.Timeout=progress==null?9000:20000;req.ReadWriteTimeout=req.Timeout;
            using(var res=(HttpWebResponse)req.GetResponse()){
                int status=(int)res.StatusCode;
                if(status==301||status==302||status==303||status==307||status==308){
                    var next=new Uri(req.RequestUri,res.Headers["Location"]);
                    if(address==Sums){
                        releasePath=next.AbsoluteUri;
                        if(!Regex.IsMatch(releasePath,@"\A"+Regex.Escape(Repo)+@"/releases/download/v\d{1,5}\.\d{1,5}\.\d{1,5}/SHA256SUMS\.txt\z"))throw new InvalidDataException();
                    }else if(address==Latest||next.Scheme!="https"||!next.IsDefaultPort||next.UserInfo!=""||
                          (next.Host!="release-assets.githubusercontent.com"&&next.Host!="objects.githubusercontent.com"))
                        throw new InvalidDataException();
                    address=next.AbsoluteUri;
                    continue;
                }
                if(status!=200||res.ContentLength>limit)throw new InvalidDataException();
                long length=res.ContentLength>0?res.ContentLength:limit;
                using(var input=res.GetResponseStream()){
                    byte[] buffer=new byte[32768];
                    int count,last=-1;
                    while((count=input.Read(buffer,0,buffer.Length))>0){
                        if(output.Length+count>length||elapsed.Elapsed.TotalSeconds>120)throw new InvalidDataException();
                        output.Write(buffer,0,count);
                        int percent=(int)(output.Length*100/length);
                        if(progress!=null&&percent!=last){progress(percent);last=percent;}
                    }
                }
                if(output.Length==0||(res.ContentLength>=0&&output.Length!=res.ContentLength))throw new InvalidDataException();
                return releasePath;
            }
        }
        throw new InvalidDataException();
    }
    internal static DockRelease Check(Version installed){
        using(var data=new MemoryStream()){
            string redirect;
            try{redirect=Fetch(Sums,data,4096,null);}
            catch(WebException){
                if(DateTime.UtcNow<ApiRetry)throw;
                data.SetLength(0);data.Position=0;
                Fetch(Latest,data,2*1024*1024,null);
                return Parse(Encoding.UTF8.GetString(data.ToArray()),installed);
            }
            return ParseSums(Encoding.ASCII.GetString(data.ToArray()),redirect,installed);
        }
    }
    internal void Download(string file,Action<int> progress){
        using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            Fetch(url,output,size>0?size:MaxBytes,progress);
    }
    internal void Verify(FileStream stream){
        if(stream.Length==0||stream.Length>MaxBytes||(size>0&&stream.Length!=size))throw new InvalidDataException();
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
            if(latest==null||latest.Version!=Version||!String.Equals(latest.hash,hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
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
