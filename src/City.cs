using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

class WeatherCity {
    public string name {get;set;}
    public string admin1 {get;set;}
    public string country {get;set;}
    public double latitude {get;set;}
    public double longitude {get;set;}
    public override string ToString(){
        return String.Join(" · ",new[]{name,admin1,country}.Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct());
    }
    internal bool Valid(){
        return !String.IsNullOrWhiteSpace(name)&&Math.Abs(latitude)<=90&&Math.Abs(longitude)<=180;
    }
    internal string Coordinates(){
        return latitude.ToString("0.#####",CultureInfo.InvariantCulture)+","+longitude.ToString("0.#####",CultureInfo.InvariantCulture);
    }
    static readonly string config=Path.Combine(Shell.root,"weather-city.json");
    internal static WeatherCity Current=Read();
    static WeatherCity Read(){
        try{
            var city=new JavaScriptSerializer().Deserialize<WeatherCity>(File.ReadAllText(config));
            if(city!=null&&city.Valid())return city;
        }catch{}
        return null;
    }
    class Response {public WeatherCity[] results {get;set;}}
    internal static WeatherCity[] Search(string term){
        string url="https://geocoding-api.open-meteo.com/v1/search?language=zh&count=10&name="+Uri.EscapeDataString(term);
        var data=new JavaScriptSerializer().Deserialize<Response>(Forecast.Request(url));
        return (data.results??new WeatherCity[0]).Where(c=>c.Valid()).ToArray();
    }
    public void Select(){
        LocalSettings.Write(config,this);
        Current=this;
    }
}

class CityPicker : Window {
    readonly TextBox input=new TextBox{MaxLength=80,FontSize=15,Padding=new Thickness(8,5,8,5)};
    readonly ListBox results=new ListBox{Height=165,Margin=new Thickness(0,9,0,10),FontSize=14};
    readonly TextBlock status=new TextBlock{Text="输入城市名或拼音，如昆明、成都、Shanghai",Margin=new Thickness(0,12,0,0)};
    readonly Button search=new Button{Content="搜索",Width=70,Margin=new Thickness(8,0,0,0),IsDefault=true};
    readonly Button apply=new Button{Content="使用所选城市",Padding=new Thickness(13,6,13,6),IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Right};
    public CityPicker(){
        Title="天气城市 · IslandDock";
        Width=430;SizeToContent=SizeToContent.Height;
        ResizeMode=ResizeMode.NoResize;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=Art.B("F7F8FB");
        FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
        var panel=new StackPanel{Margin=new Thickness(22)};
        Content=panel;
        panel.Children.Add(new TextBlock{Text="选择天气城市",FontSize=21,FontWeight=FontWeights.SemiBold});
        panel.Children.Add(new TextBlock{Text="Open-Meteo 将收到搜索词和所选城市的坐标。",Margin=new Thickness(0,5,0,16),Foreground=Art.B("545D6B")});
        var row=new DockPanel();
        DockPanel.SetDock(search,System.Windows.Controls.Dock.Right);
        row.Children.Add(search);row.Children.Add(input);
        input.TextChanged+=delegate{results.ItemsSource=null;};
        panel.Children.Add(row);panel.Children.Add(status);panel.Children.Add(results);panel.Children.Add(apply);
        if(WeatherCity.Current!=null)input.Text=WeatherCity.Current.name;
        Loaded+=delegate{input.Focus();input.SelectAll();};
        search.Click+=async delegate{await Search();};
        results.SelectionChanged+=delegate{apply.IsEnabled=results.SelectedItem!=null;};
        results.MouseDoubleClick+=delegate{Choose();};
        apply.Click+=delegate{Choose();};
        PreviewKeyDown+=(sender,e)=>{
            if(e.Key==Key.Escape)Close();
            if(e.Key==Key.Enter&&results.IsKeyboardFocusWithin){e.Handled=true;Choose();}
        };
    }
    async Task Search(){
        string term=input.Text.Trim();
        if(term.Length<2){status.Text="请输入至少两个字或字母";return;}
        input.IsEnabled=search.IsEnabled=false;
        results.ItemsSource=null;
        status.Text="正在查询…";
        try{
            var cities=await Task.Run(()=>WeatherCity.Search(term));
            if(!IsVisible)return;
            results.ItemsSource=cities;
            status.Text=cities.Length==0?"未找到城市，请尝试拼音或去掉市、区、县后缀":"请选择城市，双击即可使用";
            if(cities.Length>0)results.SelectedIndex=0;
        }catch{status.Text="暂时无法搜索，请检查网络后重试";}
        finally{input.IsEnabled=search.IsEnabled=true;}
    }
    void Choose(){
        var city=results.SelectedItem as WeatherCity;
        if(city==null)return;
        try{city.Select();DialogResult=true;}
        catch(Exception e){status.Text="保存失败 · "+e.Message;}
    }
}
