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

partial class Dock {
    internal void OpenFinder(){
        try{Finder.Open();RefreshApps();}
        catch(Exception e){MessageBox.Show(e.Message,"无法打开访达");}
    }
}

sealed partial class Finder : Window {
    static Finder instance;
    IntPtr hwnd;
    internal static bool Owns(IntPtr w){return w!=IntPtr.Zero&&instance!=null&&instance.hwnd==w;}
    internal static void Open(){
        if(instance==null){
            var f=new Finder();
            instance=f;
            try{f.Show();}
            catch{instance=null;throw;}
        }
        if(instance.WindowState==WindowState.Minimized)Shell.ShowWindow(instance.hwnd,9);
        instance.Activate();Shell.SetForegroundWindow(instance.hwnd);
    }
    internal static void Finish(){if(instance!=null)instance.Close();}
    internal static void Append(List<AppWindow> apps){
        var f=instance;if(f==null||!f.CheckAccess()||!f.IsVisible||f.hwnd==IntPtr.Zero)return;
        apps.Add(new AppWindow{key="@desktop",hwnd=f.hwnd,pid=System.Diagnostics.Process.GetCurrentProcess().Id,
            title=f.Title,exe="访达",minimized=Shell.IsIconic(f.hwnd)});
    }
    sealed class Page {
        public string folder,query="";
        public Stack<string> back=new Stack<string>(),forward=new Stack<string>();
    }
    readonly List<Page> pages=new List<Page>();
    Page current;
    Grid root;
    ListBox files;
    TextBox find,address;
    Button back,next,up,tiles,rows,inspectorButton,favorite,prevPage,nextPage;
    TextBlock info;
    bool grid=true,inspecting,descending,hidden,loading,done;
    int sort,page,request;
    const int batch=144;
    readonly List<string> favorites=new List<string>();
    readonly string pins=Path.Combine(Shell.root,"finder-favorites.json");
    static string Home{get{return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);}}
    static string Short(string path){var d=new DirectoryInfo(path);return d.Name==""?path:d.Name;}
    T Part<T>(string id)where T:class{return (T)root.FindName(id);}
    StackPanel Bar(string id){return Part<StackPanel>(id);}
    static Brush Accent{get{return Art.B("48388BF8");}}
    static Button Btn(Panel parent,string label,string tip,Action click,bool glyph=true){
        var b=new Button{Content=label,ToolTip=tip,VerticalAlignment=VerticalAlignment.Center};
        if(glyph){b.FontFamily=new FontFamily("Segoe MDL2 Assets");b.FontSize=15;}
        System.Windows.Automation.AutomationProperties.SetName(b,tip);
        b.Click+=delegate{click();};parent.Children.Add(b);return b;
    }
    Finder(){
        Title="访达";Width=Math.Min(1100,SystemParameters.WorkArea.Width);Height=Math.Min(710,SystemParameters.WorkArea.Height);
        MinWidth=Math.Min(800,Width);MinHeight=Math.Min(460,Height);WindowStartupLocation=WindowStartupLocation.CenterScreen;
        WindowStyle=WindowStyle.None;UseLayoutRounding=true;Icon=Art.Icon(0);
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(6),
            GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
        Background=Art.B("FF222B3B");
        root=(Grid)XamlReader.Parse(Layout);Content=root;
        files=Part<ListBox>("Files");find=Part<TextBox>("Find");address=Part<TextBox>("Address");info=Part<TextBlock>("Info");
        SourceInitialized+=delegate{
            hwnd=new WindowInteropHelper(this).Handle;
            if(!SystemParameters.HighContrast&&Glass.Apply(hwnd,0xA3392B21)){
                HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor=Colors.Transparent;
                Background=Art.B("71223749");
            }
        };
        root.MouseLeftButtonDown+=(s,e)=>{
            if(e.GetPosition(root).Y>=55||e.Handled||e.OriginalSource is TextBox)return;
            if(e.ClickCount==2)Zoom();else if(e.LeftButton==MouseButtonState.Pressed)DragMove();
        };
        Lights();
        Btn(Bar("NewTab"),"\uE710","新建标签页  Ctrl + T",()=>NewPage(current.folder));
        var nav=Bar("Nav");var tools=Bar("Tools");
        back=Btn(nav,"\uE76B","后退  Alt + ←",()=>Travel(false));
        next=Btn(nav,"\uE76C","前进  Alt + →",()=>Travel(true));
        up=Btn(nav,"\uE74A","上一级  Alt + ↑",ParentFolder);
        tiles=Btn(tools,"\uE80A","图标  Ctrl + 1",()=>View(true));
        rows=Btn(tools,"\uEA37","列表  Ctrl + 2",()=>View(false));
        inspectorButton=Btn(tools,"\uE8A1","切换预览栏",ToggleInspect);
        Btn(tools,"\uE8F4","新建文件夹  Ctrl + Shift + N",()=>NameItem(true));
        favorite=Btn(tools,"\uE734","收藏此文件夹",()=>Favorite(current.folder));
        Btn(tools,"\uE712","更多操作",()=>Menu(tools));
        Btn(Bar("Paging"),"\uE72C","刷新  F5",()=>Load(false));
        prevPage=Btn(Bar("Paging"),"\uE76B","上一页",()=>{page--;Filter();});
        nextPage=Btn(Bar("Paging"),"\uE76C","下一页",()=>{page++;Filter();});
        Part<Button>("Bin").Click+=delegate{Shell.Open("shell:RecycleBinFolder");};
        int i=0;
        foreach(var id in new[]{"ByName","BySize","ByDate"}){
            int k=i++;Part<Button>(id).Click+=delegate{descending=sort==k?!descending:k!=0;sort=k;page=0;Filter();};
        }
        address.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){Navigate(address.Text.Trim().Trim('"'));e.Handled=true;}
            if(e.Key==Key.Escape){address.Text=current.folder;files.Focus();e.Handled=true;}};
        find.TextChanged+=delegate{
            Part<TextBlock>("Hint").Visibility=find.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            if(current!=null){current.query=find.Text;page=0;Filter();}
        };
        files.SelectionChanged+=delegate{Report();Inspect();};
        files.MouseDoubleClick+=(s,e)=>{if(e.ChangedButton==MouseButton.Left&&At(e.OriginalSource)!=null)OpenItem();};
        files.PreviewMouseRightButtonDown+=(s,e)=>{
            var f=At(e.OriginalSource);if(f==null)files.UnselectAll();else if(!files.SelectedItems.Contains(f))files.SelectedItem=f;
        };
        files.MouseRightButtonUp+=(s,e)=>{e.Handled=true;Menu(files);};
        SetupDrag();PreviewKeyDown+=Keys;
        try{if(File.Exists(pins))favorites.AddRange(new JavaScriptSerializer().Deserialize<string[]>(File.ReadAllText(pins)).Where(ValidPath).Take(100));}catch{}
        Sidebar();
        Loaded+=delegate{NewPage(Home);};
        Closing+=(s,e)=>{if(operating)e.Cancel=true;};
        Closed+=delegate{done=true;request++;StopWatch();if(instance==this)instance=null;};
    }
    void Lights(){
        var colors=new[]{"FF6059","FFBF2F","29C943"};
        for(int i=0;i<3;i++){
            int k=i;var mark=new TextBlock{Text=new[]{"×","−","+"}[k],FontWeight=FontWeights.Bold,Foreground=Art.B("95202020"),
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Opacity=0,FontSize=11};
            var dot=new Border{Child=mark,CornerRadius=new CornerRadius(8),Width=14,Height=14,Background=Art.B(colors[k]),
                Margin=new Thickness(4),Cursor=Cursors.Hand,ToolTip=new[]{"关闭","最小化","最大化 / 还原"}[k]};
            Bar("Lights").Children.Add(dot);
            Bar("Lights").MouseEnter+=delegate{mark.Opacity=1;};Bar("Lights").MouseLeave+=delegate{mark.Opacity=0;};
            dot.MouseLeftButtonDown+=(s,e)=>e.Handled=true;
            dot.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;if(k==0)Close();else if(k==1)WindowState=WindowState.Minimized;else Zoom();};
        }
    }
    void Zoom(){WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
    void Sidebar(){
        var side=Bar("Side");side.Children.Clear();
        Section("常用位置");
        Place(Home,"个人文件夹","\uE80F");
        Place(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"桌面","\uE770");
        Place(Downloads(),"下载","\uE896");
        Place(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"文稿","\uE8A5");
        Place(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"图片","\uEB9F");
        Place(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),"音乐","\uE8D6");
        Place(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"影片","\uE714");
        if(favorites.Count>0)Section("收藏");
        foreach(var dir in favorites)Place(dir,Short(dir),"\uE735",true);
        Section("位置");
        foreach(var drive in DriveInfo.GetDrives())Place(drive.Name,drive.Name,"\uEDA2");
        SelectPlace();
    }
    [DllImport("shell32.dll")]static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
    static string Downloads(){
        Guid id=new Guid("374DE290-123F-4565-9164-39C4925E467B");IntPtr p;
        if(SHGetKnownFolderPath(ref id,0,IntPtr.Zero,out p)!=0)return Path.Combine(Home,"Downloads");
        try{return Marshal.PtrToStringUni(p);}finally{Marshal.FreeCoTaskMem(p);}
    }
    void Section(string label){
        Bar("Side").Children.Add(new TextBlock{Text=label,Margin=new Thickness(10,15,0,5),FontSize=11,Opacity=.68,FontWeight=FontWeights.Bold});
    }
    void Place(string path,string label,string glyph,bool saved=false){
        if(String.IsNullOrWhiteSpace(path))return;
        var b=Btn(Bar("Side"),label,path,()=>Navigate(path),false);
        b.Tag=path;b.HorizontalContentAlignment=HorizontalAlignment.Left;
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        row.Children.Add(new TextBlock{Text=glyph,FontFamily=new FontFamily("Segoe MDL2 Assets"),Foreground=Art.B("77C5FF"),FontSize=16,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)});
        row.Children.Add(new TextBlock{Text=label,MaxWidth=113,TextTrimming=TextTrimming.CharacterEllipsis});b.Content=row;
        if(saved){var m=new ContextMenu();Choice(m,"移除收藏",()=>Favorite(path));b.ContextMenu=m;}
    }
    void SelectPlace(){
        if(current==null)return;
        foreach(var b in Bar("Side").Children.OfType<Button>())b.Background=Same((string)b.Tag,current.folder)?Accent:Brushes.Transparent;
        bool pinned=favorites.Any(p=>Same(p,current.folder));
        favorite.Content=pinned?"\uE735":"\uE734";favorite.ToolTip=pinned?"移除收藏":"收藏此文件夹";
    }
    void Favorite(string folder){
        if(favorites.RemoveAll(p=>Same(p,folder))==0)favorites.Add(folder);
        try{LocalSettings.Write(pins,favorites);}catch(Exception e){Error(e.Message);}
        Sidebar();
    }
    const string Layout=@"<Grid xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TextElement.Foreground=""#F4F6FC"" TextElement.FontSize=""13"" TextElement.FontFamily=""Segoe UI, Microsoft YaHei UI"">
<Grid.Resources>
<Style TargetType=""Button"">
 <Setter Property=""Cursor"" Value=""Hand""/><Setter Property=""Padding"" Value=""9,5""/><Setter Property=""MinHeight"" Value=""28""/><Setter Property=""Margin"" Value=""1""/><Setter Property=""Foreground"" Value=""#F7F9FF""/><Setter Property=""Background"" Value=""Transparent""/>
 <Setter Property=""Template""><Setter.Value><ControlTemplate TargetType=""Button"">
 <Border x:Name=""box"" Background=""{TemplateBinding Background}"" Padding=""{TemplateBinding Padding}"" CornerRadius=""7""><ContentPresenter HorizontalAlignment=""{TemplateBinding HorizontalContentAlignment}"" VerticalAlignment=""Center""/></Border>
 <ControlTemplate.Triggers><Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""box"" Property=""Background"" Value=""#30FFFFFF""/></Trigger>
 <Trigger Property=""IsPressed"" Value=""True""><Setter TargetName=""box"" Property=""Background"" Value=""#4899C8FF""/></Trigger>
 <Trigger Property=""IsEnabled"" Value=""False""><Setter TargetName=""box"" Property=""Opacity"" Value="".35""/></Trigger></ControlTemplate.Triggers>
 </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType=""TextBox""><Setter Property=""Foreground"" Value=""White""/><Setter Property=""CaretBrush"" Value=""White""/><Setter Property=""Background"" Value=""Transparent""/><Setter Property=""BorderThickness"" Value=""0""/><Setter Property=""VerticalContentAlignment"" Value=""Center""/></Style>
<Style TargetType=""ListBoxItem"">
<Setter Property=""Foreground"" Value=""White""/><Setter Property=""HorizontalContentAlignment"" Value=""Stretch""/>
<Setter Property=""Template""><Setter.Value><ControlTemplate TargetType=""ListBoxItem"">
<Border x:Name=""item"" Margin=""1"" CornerRadius=""7"" Background=""Transparent"" Padding=""6,4""><ContentPresenter/></Border>
<ControlTemplate.Triggers>
<Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""item"" Property=""Background"" Value=""#16FFFFFF""/></Trigger>
<Trigger Property=""IsSelected"" Value=""True""><Setter TargetName=""item"" Property=""Background"" Value=""#246BCE""/></Trigger>
</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
</Style>
<DataTemplate x:Key=""row"">
<Grid Height=""29"" ToolTip=""{Binding Name}"">
<Grid.ColumnDefinitions><ColumnDefinition Width=""31""/><ColumnDefinition Width=""*""/><ColumnDefinition Width=""100""/><ColumnDefinition Width=""135""/></Grid.ColumnDefinitions>
<Image Width=""24"" Height=""24"" Source=""{Binding Icon}""/>
<TextBlock Grid.Column=""1"" Margin=""5,0"" VerticalAlignment=""Center"" Text=""{Binding Name}"" TextTrimming=""CharacterEllipsis""/>
<TextBlock Grid.Column=""2"" VerticalAlignment=""Center"" Text=""{Binding Size}"" Opacity="".75""/>
<TextBlock Grid.Column=""3"" VerticalAlignment=""Center"" Text=""{Binding Modified}"" Opacity="".75""/>
</Grid></DataTemplate>
<DataTemplate x:Key=""tile""><StackPanel Width=""102"" Height=""106"" ToolTip=""{Binding Name}"">
<Image Width=""65"" Height=""65"" Margin=""0,3"" Source=""{Binding TileIcon}""/>
<TextBlock TextAlignment=""Center"" Text=""{Binding Name}"" TextWrapping=""Wrap"" TextTrimming=""CharacterEllipsis"" MaxHeight=""35"" FontSize=""12""/>
</StackPanel></DataTemplate>
<ItemsPanelTemplate x:Key=""rows""><VirtualizingStackPanel/></ItemsPanelTemplate>
<ItemsPanelTemplate x:Key=""tiles""><WrapPanel/></ItemsPanelTemplate>
</Grid.Resources>
<Grid.ColumnDefinitions><ColumnDefinition Width=""183""/><ColumnDefinition/></Grid.ColumnDefinitions>
<Grid Background=""#73253348"">
<Grid.RowDefinitions><RowDefinition Height=""58""/><RowDefinition/><RowDefinition Height=""48""/></Grid.RowDefinitions>
<StackPanel x:Name=""Lights"" Orientation=""Horizontal"" Margin=""15,0,0,0""/>
<ScrollViewer Grid.Row=""1"" VerticalScrollBarVisibility=""Auto"" HorizontalScrollBarVisibility=""Disabled""><StackPanel x:Name=""Side"" Margin=""9,0,9,10""/></ScrollViewer>
<Button Grid.Row=""2"" x:Name=""Bin"" Content=""回收站"" HorizontalContentAlignment=""Left"" Margin=""11,6""/>
</Grid>
<Grid Grid.Column=""1"" Background=""#F3232730"">
<Grid.RowDefinitions><RowDefinition Height=""58""/><RowDefinition Height=""36""/><RowDefinition Height=""40""/><RowDefinition Height=""Auto""/><RowDefinition/><RowDefinition Height=""38""/></Grid.RowDefinitions>
<DockPanel Margin=""10,8,14,8"">
<StackPanel x:Name=""Nav"" Orientation=""Horizontal""/>
<Border DockPanel.Dock=""Right"" Background=""#17FFFFFF"" BorderBrush=""#20FFFFFF"" BorderThickness=""1"" CornerRadius=""11"" Width=""154"" Height=""31"" Padding=""9,0"">
<DockPanel><TextBlock FontFamily=""Segoe MDL2 Assets"" Text=""&#xE721;"" VerticalAlignment=""Center"" Margin=""0,0,6,0""/>
<Grid><TextBlock x:Name=""Hint"" Text=""搜索当前文件夹"" VerticalAlignment=""Center"" Opacity="".56"" IsHitTestVisible=""False""/><TextBox x:Name=""Find""/></Grid></DockPanel></Border>
<StackPanel DockPanel.Dock=""Right"" Orientation=""Horizontal"" x:Name=""Tools"" Margin=""0,0,8,0""/>
<TextBlock x:Name=""Heading"" VerticalAlignment=""Center"" FontWeight=""SemiBold"" FontSize=""16"" Margin=""8,0"" TextTrimming=""CharacterEllipsis""/>
</DockPanel>
<Border Grid.Row=""1"" BorderBrush=""#18FFFFFF"" BorderThickness=""0,1"" Background=""#26000000""><DockPanel><StackPanel x:Name=""NewTab"" DockPanel.Dock=""Right"" Orientation=""Horizontal"" Margin=""0,0,6,0""/><UniformGrid x:Name=""Tabs"" Rows=""1"" Margin=""5,0""/></DockPanel></Border>
<Border Grid.Row=""2"" Background=""#0EFFFFFF"" CornerRadius=""7"" Margin=""13,6"" Padding=""9,0""><TextBox x:Name=""Address"" ToolTip=""输入文件夹路径后按回车 · Ctrl + L""/></Border>
<Grid x:Name=""Columns"" Grid.Row=""3"" Margin=""18,0,28,0""><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width=""100""/><ColumnDefinition Width=""135""/></Grid.ColumnDefinitions>
<Button x:Name=""ByName"" Content=""名称"" HorizontalContentAlignment=""Left""/><Button x:Name=""BySize"" Grid.Column=""1"" Content=""大小"" HorizontalContentAlignment=""Left""/><Button x:Name=""ByDate"" Grid.Column=""2"" Content=""修改日期"" HorizontalContentAlignment=""Left""/></Grid>
<Grid Grid.Row=""4"">
<Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition x:Name=""InspectorWidth"" Width=""0""/></Grid.ColumnDefinitions>
<ListBox x:Name=""Files"" Margin=""10,3,8,4"" Background=""Transparent"" BorderThickness=""0"" SelectionMode=""Extended"" ScrollViewer.HorizontalScrollBarVisibility=""Disabled"" VirtualizingPanel.VirtualizationMode=""Recycling""/>
<Border Grid.Column=""1"" BorderBrush=""#20FFFFFF"" BorderThickness=""1,0,0,0"" Padding=""10""><ContentControl x:Name=""Inspector"" HorizontalContentAlignment=""Stretch"" VerticalContentAlignment=""Stretch""/></Border>
</Grid>
<DockPanel Grid.Row=""5"" Margin=""15,0,12,5"">
<StackPanel x:Name=""Paging"" Orientation=""Horizontal"" DockPanel.Dock=""Right""/>
<TextBlock x:Name=""Info"" VerticalAlignment=""Center"" Opacity="".78"" TextTrimming=""CharacterEllipsis""/>
</DockPanel>
</Grid>
</Grid>";
}