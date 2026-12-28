using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Markup;
using System.Windows.Shell;
using System.Web.Script.Serialization;

sealed partial class Finder {
    sealed class Entry : System.ComponentModel.INotifyPropertyChanged {
        public string PathName,NameValue;
        public bool Folder,offline;
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        static readonly System.Threading.SemaphoreSlim loaders=new System.Threading.SemaphoreSlim(2);
        ImageSource thumbnail;
        bool requested;
        public ImageSource TileIcon{
            get{
                if(!requested&&!Folder&&!offline&&Bytes<16000000&&
                    new[]{".png",".jpg",".jpeg",".bmp",".gif"}.Contains(Path.GetExtension(Name).ToLowerInvariant())){
                    requested=true;Thumbnail();
                }
                return thumbnail??Icon;
            }
        }
        async void Thumbnail(){
            await loaders.WaitAsync();
            try{
                thumbnail=await Task.Run(()=>Decode(PathName,160));
                var notify=PropertyChanged;
                if(notify!=null)notify(this,new System.ComponentModel.PropertyChangedEventArgs("TileIcon"));
            }catch(Exception){}finally{loaders.Release();}
        }
        public long Bytes;
        public DateTime Date;
        public string Name{get{return NameValue;}}
        public string Size{get{return Folder?"文件夹":Format(Bytes);}}
        public string Modified{get{return Date.ToString("yyyy/MM/dd HH:mm");}}
        public ImageSource Icon{get{return IconFor(this);}}
    }
    static string Format(long bytes){
        double n=bytes;int unit=0;while(n>=1024&&unit<4){n/=1024;unit++;}
        return n.ToString("0.#")+" "+new[]{"B","KB","MB","GB","TB"}[unit];
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct ShellInfo{
        public IntPtr icon;public int index;public uint attributes;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string type;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SHGetFileInfo(string path,uint attributes,out ShellInfo info,uint size,uint flags);
    [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
    static readonly Dictionary<string,ImageSource> cache=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
    static ImageSource IconFor(Entry e){
        string ext=e.Folder?"folder":Path.GetExtension(e.Name);
        ImageSource result;if(cache.TryGetValue(ext,out result))return result;
        if(e.Folder){
            var d=new DrawingGroup();
            using(var dc=d.Open()){
                dc.DrawGeometry(Art.G("78D5FF","318FF7"),null,Geometry.Parse("M2,15 Q2,10 7,10 L22,10 Q25,10 29,15 L57,15 Q62,15 62,20 L62,50 Q62,55 57,55 L7,55 Q2,55 2,50 Z"));
                dc.DrawRoundedRectangle(Art.B("E3F5FF"),null,new Rect(6,18,52,23),3,3);
                dc.DrawRoundedRectangle(Art.G("75DBFF","2596F2"),new Pen(Art.B("4586DAFF"),.7),new Rect(1,21,62,34),5,5);
            }
            result=new DrawingImage(d);
        }else{
            ShellInfo info;
            if(SHGetFileInfo("item"+ext,128,out info,(uint)Marshal.SizeOf(typeof(ShellInfo)),0x110)==IntPtr.Zero||info.icon==IntPtr.Zero)return null;
            try{result=Imaging.CreateBitmapSourceFromHIcon(info.icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());}
            finally{DestroyIcon(info.icon);}
        }
        result.Freeze();if(cache.Count>512)cache.Clear();cache[ext]=result;return result;
    }
    static bool Same(string a,string b){return String.Equals(a.TrimEnd('\\'),b.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);}
    static bool ValidPath(string value){
        if(String.IsNullOrWhiteSpace(value)||value.Length<3||value[1]!=':'||!Char.IsLetter(value[0])||value[2]!='\\')return false;
        try{return Path.GetFullPath(value).Length>0;}catch{return false;}
    }
    static List<Entry> ReadFolder(string path,bool showHidden){
        var result=new List<Entry>();
        foreach(var f in new DirectoryInfo(path).EnumerateFileSystemInfos()){
            try{
                if(!showHidden&&(f.Attributes&(FileAttributes.Hidden|FileAttributes.System))!=0)continue;
                bool folder=f is DirectoryInfo;
                result.Add(new Entry{PathName=f.FullName,NameValue=f.Name,Folder=folder,offline=(f.Attributes&(FileAttributes.Offline|FileAttributes.ReparsePoint))!=0,Bytes=folder?-1:((FileInfo)f).Length,Date=f.LastWriteTime});
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return result;
    }
    void NewPage(string path){
        if(pages.Count>=8){Error("最多同时打开 8 个标签页");return;}
        var p=new Page{folder=path};pages.Add(p);SelectPage(p);
    }
    void SelectPage(Page p){current=p;Load(true);}
    void ClosePage(Page p){
        int i=pages.IndexOf(p);if(i<0)return;
        if(pages.Count==1){Close();return;}
        pages.Remove(p);if(current==p)SelectPage(pages[Math.Min(i,pages.Count-1)]);else Tabs();
    }
    void Tabs(){
        var host=Part<System.Windows.Controls.Primitives.UniformGrid>("Tabs");host.Children.Clear();
        foreach(var tab in pages){
            var row=new DockPanel();host.Children.Add(row);
            var close=Btn(row,"×","关闭标签页",()=>ClosePage(tab),false);
            DockPanel.SetDock(close,System.Windows.Controls.Dock.Right);close.Padding=new Thickness(5,0,5,0);
            var b=Btn(row,"",tab.folder,()=>SelectPage(tab),false);
            b.Content=new TextBlock{Text=Short(tab.folder),TextTrimming=TextTrimming.CharacterEllipsis};
            b.Background=tab==current?Art.B("22FFFFFF"):Brushes.Transparent;
            b.MouseDown+=(s,e)=>{if(e.ChangedButton==MouseButton.Middle)ClosePage(tab);};
        }
    }
    void Navigate(string path){
        if(!ValidPath(path)){Error("请输入本机文件夹的完整路径，例如 D:\\");return;}
        path=new DirectoryInfo(path).FullName;
        if(!Same(path,current.folder)){
            current.back.Push(current.folder);current.forward.Clear();current.folder=path;
        }
        current.query="";Load(true);
    }
    void ParentFolder(){var parent=Directory.GetParent(current.folder);if(parent!=null)Navigate(parent.FullName);}
    void Travel(bool forward){
        var from=forward?current.forward:current.back;if(from.Count==0)return;
        (forward?current.back:current.forward).Push(current.folder);current.folder=from.Pop();current.query="";Load(true);
    }
    FileSystemWatcher watcher;
    readonly DispatcherTimer reload=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(380)};
    List<Entry> entries=new List<Entry>();
    int total;
    void StopWatch(){
        reload.Stop();
        if(watcher!=null){watcher.Dispose();watcher=null;}
    }
    void Changed(object sender,FileSystemEventArgs e){
        Dispatcher.BeginInvoke(new Action(()=>{if(sender!=watcher||done)return;reload.Stop();reload.Start();}));
    }
    async void Load(bool navigation){
        if(done||current==null)return;
        int version=++request;string path=current.folder;
        StopWatch();loading=true;
        if(navigation){
            entries.Clear();page=0;files.ItemsSource=null;find.Text=current.query;address.Text=path;
            Title=Short(path)+"  —  访达";Part<TextBlock>("Heading").Text=Short(path);
            back.IsEnabled=current.back.Count>0;next.IsEnabled=current.forward.Count>0;up.IsEnabled=Directory.GetParent(path)!=null;
            SelectPlace();Tabs();
        }
        info.Text="正在读取…";
        try{
            var list=await Task.Run(()=>ReadFolder(path,hidden));
            if(done||version!=request)return;
            entries=list;loading=false;Filter();
            try{
                watcher=new FileSystemWatcher(path){NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite};
                watcher.Created+=Changed;watcher.Deleted+=Changed;watcher.Renamed+=Changed;watcher.Changed+=Changed;
                watcher.EnableRaisingEvents=true;
            }catch{StopWatch();}
        }catch(Exception e){
            if(version==request&&!done){entries.Clear();loading=false;Filter();info.Text=e.Message;}
        }
    }
    void View(bool icons){grid=icons;page=0;Filter();}
    void Filter(){
        if(current==null||loading)return;
        var text=find.Text.Trim();var list=entries.Where(x=>x.Name.IndexOf(text,StringComparison.CurrentCultureIgnoreCase)>=0);
        var byFolder=list.OrderByDescending(x=>x.Folder);
        IOrderedEnumerable<Entry> sorted;
        if(sort==1)sorted=descending?byFolder.ThenByDescending(x=>x.Bytes):byFolder.ThenBy(x=>x.Bytes);
        else if(sort==2)sorted=descending?byFolder.ThenByDescending(x=>x.Date):byFolder.ThenBy(x=>x.Date);
        else sorted=descending?byFolder.ThenByDescending(x=>x.Name,StringComparer.CurrentCultureIgnoreCase):byFolder.ThenBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase);
        var data=sorted.ToList();total=data.Count;
        page=grid?Math.Max(0,Math.Min(page,Math.Max(0,total-1)/batch)):0;
        prevPage.Visibility=nextPage.Visibility=grid&&total>batch?Visibility.Visible:Visibility.Collapsed;
        prevPage.IsEnabled=page>0;nextPage.IsEnabled=(page+1)*batch<total;
        tiles.Background=grid?Accent:Brushes.Transparent;rows.Background=grid?Brushes.Transparent:Accent;
        Part<Grid>("Columns").Visibility=grid?Visibility.Collapsed:Visibility.Visible;
        int k=0;foreach(var id in new[]{"ByName","BySize","ByDate"}){
            Part<Button>(id).Content=new[]{"名称","大小","修改日期"}[k]+(k==sort?(descending?"  ↓":"  ↑"):"");k++;
        }
        var selected=new HashSet<string>(Selected());
        files.ItemsPanel=(ItemsPanelTemplate)root.Resources[grid?"tiles":"rows"];
        files.ItemTemplate=(DataTemplate)root.Resources[grid?"tile":"row"];
        files.ItemsSource=grid?data.Skip(batch*page).Take(batch).ToList():data;
        foreach(Entry f in files.Items)if(selected.Contains(f.PathName))files.SelectedItems.Add(f);
        if(files.Items.Count>0&&selected.Count==0)files.ScrollIntoView(files.Items[0]);
        Report();
    }
    void Report(){
        if(loading)return;
        info.Text=(total==0?(find.Text.Length==0?"此文件夹为空":"没有匹配的项目"):total+" 个项目")+
            (files.SelectedItems.Count==0?"":"    ·    已选择 "+files.SelectedItems.Count+" 项")+
            (grid&&total>batch?"    ·    第 "+(page+1)+" / "+((total+batch-1)/batch)+" 页":"");
    }
    void ToggleInspect(){
        inspecting=!inspecting;inspectorButton.Background=inspecting?Accent:Brushes.Transparent;
        Part<ColumnDefinition>("InspectorWidth").Width=new GridLength(inspecting?Math.Min(260,ActualWidth*.24):0);
        Inspect();
    }
    void Inspect(){
        var panel=Part<ContentControl>("Inspector");panel.Content=null;
        if(inspecting)Preview(files.SelectedItem as Entry,panel,false);
    }
    static BitmapImage Decode(string path,int width){
        using(var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.DecodePixelWidth=width;
            b.StreamSource=stream;b.EndInit();b.Freeze();return b;
        }
    }
    async void Preview(Entry f,ContentControl panel,bool large){
        var box=new DockPanel();panel.Content=box;
        if(f==null){box.Children.Add(new TextBlock{Text="选择项目以预览",Foreground=Brushes.LightGray});return;}
        var meta=new TextBlock{Text=f.Name+"\n"+f.Size+"   "+f.Modified,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(7,12,7,12)};
        DockPanel.SetDock(meta,System.Windows.Controls.Dock.Bottom);box.Children.Add(meta);
        var image=new Image{Source=f.Icon,MaxWidth=110,MaxHeight=110};box.Children.Add(image);
        if(f.Folder||f.Bytes>32000000||f.offline&&!large)return;
        try{
            string ext=Path.GetExtension(f.Name).ToLowerInvariant();
            if(new[]{".jpg",".jpeg",".png",".gif",".bmp",".tiff"}.Contains(ext)){
                var bitmap=await Task.Run(()=>Decode(f.PathName,large?1200:440));
                image.Source=bitmap;image.MaxWidth=image.MaxHeight=Double.PositiveInfinity;
            }else if(new[]{".txt",".md",".csv",".json",".log",".cs",".xml",".ini",".js",".py"}.Contains(ext)){
                string text=await Task.Run(()=>{using(var r=new StreamReader(f.PathName,true)){var chars=new char[32768];return new string(chars,0,r.ReadBlock(chars,0,chars.Length));}});
                box.Children.Remove(image);
                box.Children.Add(new TextBox{Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    Foreground=Brushes.White,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(8)});
            }
        }catch(Exception){meta.Text+="\n无法显示内容预览";}
    }
    void QuickLook(){
        var f=files.SelectedItem as Entry;if(f==null)return;
        var p=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        var w=new Window{Title=f.Name,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
            Width=Math.Min(800,ActualWidth),Height=Math.Min(600,ActualHeight),Content=p,Background=Art.B("FF20242B")};
        w.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Space||e.Key==Key.Escape){e.Handled=true;w.Close();}};
        Preview(f,p,true);w.ShowDialog();
    }
}