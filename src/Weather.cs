using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Globalization;
class Forecast {
    internal readonly WeatherCity city;
    readonly string cache,url;
    public Forecast(WeatherCity location){
        city=location;
        string[] coords=city.Coordinates().Split(',');
        cache=Path.Combine(Shell.root,"weather-"+city.Coordinates()+".json");
        url="https://api.open-meteo.com/v1/forecast?latitude="+coords[0]+"&longitude="+coords[1]+
            "&current=temperature_2m,weather_code,is_day&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=1";
    }
    public string temp="…",description="更新中",range="",stamp="";
    public int code=-1;
    public bool day=true;
    static string Text(int c){
        if(c<=1)return "晴";
        if(c==2)return "多云";
        if(c==3)return "阴";
        if(c<=48)return "有雾";
        if(c<=57)return "毛毛雨";
        if(c<=67)return c==61?"小雨":c==63?"中雨":c==65?"大雨":"冻雨";
        if(c<=77||c==85||c==86)return "降雪";
        if(c<=82)return "阵雨";
        return "雷雨";
    }
    class Current{public double temperature_2m{get;set;}public int weather_code{get;set;}public int is_day{get;set;}public string time{get;set;}}
    class Daily{public double[] temperature_2m_max{get;set;}public double[] temperature_2m_min{get;set;}}
    class Report{public int utc_offset_seconds{get;set;}public Current current{get;set;}public Daily daily{get;set;}}
    static string Degrees(double n){return Math.Round(n,MidpointRounding.AwayFromZero)+"°";}
    void Read(string json){
        var report=new JavaScriptSerializer().Deserialize<Report>(json);
        var c=report.current;
        var date=DateTime.ParseExact(c.time,"yyyy-MM-dd'T'HH:mm",CultureInfo.InvariantCulture);
        if(Math.Abs((DateTime.UtcNow.AddSeconds(report.utc_offset_seconds)-date).TotalHours)>5)throw new InvalidDataException();
        range="高 "+Degrees(report.daily.temperature_2m_max[0])+"   低 "+Degrees(report.daily.temperature_2m_min[0]);
        temp=Degrees(c.temperature_2m);code=c.weather_code;description=Text(code);day=c.is_day==1;stamp=date.ToString("HH:mm");
    }
    class Client:WebClient{protected override WebRequest GetWebRequest(Uri address){var req=base.GetWebRequest(address);req.Timeout=10000;return req;}}
    internal static string Request(string url){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        using(var wc=new Client()){
            wc.Headers.Add("User-Agent","IslandDock/"+typeof(Forecast).Assembly.GetName().Version);
            wc.Encoding=Encoding.UTF8;
            try{return wc.DownloadString(url);}
            catch(WebException ex){
                var response=ex.Response as HttpWebResponse;
                if(response!=null){
                    int code=(int)response.StatusCode;
                    response.Dispose();
                    if(code<500)throw;
                }
                // Both callers run on a worker thread. Retry a temporary failure once.
                System.Threading.Thread.Sleep(450);
                return wc.DownloadString(url);
            }
        }
    }
    public bool Fetch(bool force){
        try{
            if(!force&&File.Exists(cache)&&(DateTime.UtcNow-File.GetLastWriteTimeUtc(cache)).TotalMinutes<15){Read(File.ReadAllText(cache));return true;}
            string json=Request(url);
            Read(json);
            try{File.WriteAllText(cache,json);}catch{}
            return true;
        }catch{
            try{Read(File.ReadAllText(cache));description+=" · 缓存";}catch{temp="—";description="暂时离线";range="右键刷新天气";code=-1;}
            return false;
        }
    }
}
