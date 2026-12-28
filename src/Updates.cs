using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class Dock {
    readonly DispatcherTimer updateTimer=new DispatcherTimer();
    readonly string updateStamp=Path.Combine(Shell.root,"update-check.txt");
    internal static readonly string NoUpdates=Path.Combine(Shell.root,"no-update-check");
    DockRelease available;
    UpdateWindow updateWindow;
    bool checkingUpdate,installingUpdate,deferred;
    DateTime checkAfter;
    internal string UpdateLabel{
        get{return available==null?"检查更新…":"更新到 v"+available.Version+"…";}
    }
    void StartUpdates(){
        if(File.Exists(updateStamp)){
            var last=File.GetLastWriteTimeUtc(updateStamp);
            if(last<=DateTime.UtcNow)checkAfter=last.AddDays(1);
        }
        updateTimer.Interval=TimeSpan.FromSeconds(12);
        updateTimer.Tick+=delegate{
            if(updateTimer.Interval.TotalSeconds<60){
                if(!installingUpdate)DockRelease.Cleanup();
                updateTimer.Interval=TimeSpan.FromMinutes(1);
            }
            if(ending||installingUpdate||checkingUpdate||File.Exists(NoUpdates))return;
            if(deferred){
                if(!IsFullscreenApp(FrontApp())&&updateWindow==null)ShowUpdate(false);
            }else if(DateTime.UtcNow>=checkAfter&&updateWindow==null)CheckRelease();
        };
        updateTimer.Start();
    }
    void StopUpdates(){
        updateTimer.Stop();
        if(updateWindow!=null)updateWindow.Finish();
    }
    internal void Updates(){ShowUpdate(true);}
    void ShowUpdate(bool manual){
        deferred=false;
        if(updateWindow!=null){updateWindow.Activate();return;}
        updateWindow=new UpdateWindow(manual,CheckRelease,InstallRelease);
        updateWindow.Closed+=delegate{updateWindow=null;};
        updateWindow.Show();
        if(available!=null)updateWindow.Offer(available);
        else CheckRelease();
    }
    async void CheckRelease(){
        if(checkingUpdate||installingUpdate||ending)return;
        checkingUpdate=true;
        if(updateWindow!=null)updateWindow.Checking();
        try{
            var release=await Task.Run(()=>DockRelease.Check(DockRelease.Current));
            if(ending)return;
            available=release;
            checkAfter=DateTime.UtcNow.AddDays(1);
            try{File.WriteAllText(updateStamp,DateTime.UtcNow.ToString("o"));}catch{}
            if(updateWindow!=null)updateWindow.Offer(release);
            else if(release!=null&&!File.Exists(NoUpdates)){
                if(IsFullscreenApp(FrontApp()))deferred=true;
                else ShowUpdate(false);
            }
        }catch(Exception ex){
            checkAfter=DateTime.UtcNow.AddHours(2);
            if(updateWindow!=null)updateWindow.Error(ex is InvalidDataException?
                "发布信息或校验文件不匹配，已停止更新。":DockRelease.ApiRetry>DateTime.UtcNow?
                "发布附件暂时不可用，备用接口限流至 "+DockRelease.ApiRetry.ToLocalTime().ToString("HH:mm")+"。可从发布说明下载。":"无法连接 GitHub，请检查网络后重试。");
        }finally{checkingUpdate=false;}
    }
    async void InstallRelease(){
        if(installingUpdate||checkingUpdate||ending||available==null)return;
        if(Finder.Busy){MessageBox.Show("请等待访达完成文件操作后再更新。","浮岛 Dock");return;}
        var target=available;
        installingUpdate=true;
        updateWindow.Progress(0);
        try{
            await Task.Run(()=>target.Prepare(Shell.root,n=>Dispatcher.BeginInvoke(new Action(()=>{
                if(installingUpdate&&updateWindow!=null)updateWindow.Progress(n);
            }))));
        }catch(Exception ex){
            installingUpdate=false;
            if(updateWindow!=null)updateWindow.Error(ex is InvalidDataException?
                "安装包校验未通过，已停止更新。":"下载或安装准备失败，请检查网络连接及目录权限后重试。");
            return;
        }
        // The installer has opened our process handle and staged the new files.
        // Do not use /restore here, which removes startup and desktop preferences.
        installingUpdate=false;
        if(updateWindow!=null)updateWindow.Finish();
        Application.Current.Shutdown();
    }
}

sealed class UpdateWindow : Window {
    readonly TextBlock title=new TextBlock{FontSize=19,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White};
    readonly TextBlock detail=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=13,LineHeight=20,Foreground=Art.B("CED2DE"),Margin=new Thickness(0,9,0,12)};
    readonly ProgressBar bar=new ProgressBar{Height=4,Margin=new Thickness(0,0,0,12),Visibility=Visibility.Collapsed};
    readonly CheckBox auto=new CheckBox{Content="每天自动检查更新",Foreground=Brushes.White,VerticalContentAlignment=VerticalAlignment.Center};
    readonly Button primary=new Button{MinWidth=99,Height=32,Padding=new Thickness(10,0,10,0),IsDefault=false};
    readonly Button later=new Button{Content="稍后",MinWidth=70,Height=32,Margin=new Thickness(0,0,9,0)};
    readonly Action check,install;
    bool busy;
    Action command;
    public UpdateWindow(bool manual,Action check,Action install){
        this.check=check;this.install=install;
        Title="IslandDock 软件更新";
        Width=390;SizeToContent=SizeToContent.Height;
        ResizeMode=ResizeMode.NoResize;WindowStyle=WindowStyle.None;AllowsTransparency=true;
        Background=Brushes.Transparent;ShowActivated=manual;Topmost=true;
        WindowStartupLocation=manual?WindowStartupLocation.CenterScreen:WindowStartupLocation.Manual;
        if(!manual){Left=SystemParameters.WorkArea.Right-Width-18;Top=SystemParameters.WorkArea.Top+18;}
        var stack=new StackPanel();
        Content=new Border{CornerRadius=new CornerRadius(18),BorderThickness=new Thickness(1),BorderBrush=Art.B("60868DA5"),
            Background=Art.G("FF313644","FF1B1D25"),Padding=new Thickness(22,20,22,19),Child=stack};
        var label=new TextBlock{Text="IslandDock   /   当前版本 v"+DockRelease.Current,FontSize=12,Foreground=Art.B("ACBEDD"),Margin=new Thickness(0,0,0,9)};
        label.MouseLeftButtonDown+=delegate{DragMove();};
        stack.Children.Add(label);stack.Children.Add(title);stack.Children.Add(detail);stack.Children.Add(bar);
        var settings=new DockPanel{Margin=new Thickness(0,0,0,19)};
        var notes=new Button{Content="发布说明  ↗",Background=Brushes.Transparent,BorderThickness=new Thickness(0),Foreground=Art.B("91C6FF"),Cursor=System.Windows.Input.Cursors.Hand};
        notes.Click+=delegate{Shell.Open(DockRelease.Repo+"/releases/latest");};
        DockPanel.SetDock(notes,System.Windows.Controls.Dock.Right);
        settings.Children.Add(notes);settings.Children.Add(auto);stack.Children.Add(settings);
        var direct=new CheckBox{Content="连接失败时允许直连 GitHub 发布附件",Foreground=Brushes.White,
            IsChecked=File.Exists(DockRelease.DirectFlag),Margin=new Thickness(0,-6,0,16),
            ToolTip="仅在系统网络连接失败时重试。GitHub 将看到直连出口 IP。"};
        direct.Click+=delegate{
            try{if(direct.IsChecked==true)File.WriteAllText(DockRelease.DirectFlag,"1");else File.Delete(DockRelease.DirectFlag);}
            catch{direct.IsChecked=File.Exists(DockRelease.DirectFlag);MessageBox.Show(this,"无法保存网络设置。",Title);}
        };
        stack.Children.Add(direct);
        auto.IsChecked=!File.Exists(Dock.NoUpdates);
        auto.Click+=delegate{
            try{if(auto.IsChecked==true)File.Delete(Dock.NoUpdates);else File.WriteAllText(Dock.NoUpdates,"1");}
            catch{auto.IsChecked=!File.Exists(Dock.NoUpdates);MessageBox.Show(this,"无法保存更新设置。",Title);}
        };
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        later.Click+=delegate{Close();};
        primary.Click+=delegate{if(command!=null)command();};
        buttons.Children.Add(later);buttons.Children.Add(primary);stack.Children.Add(buttons);
        PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape&&!busy)Close();};
        Closing+=(s,e)=>{if(busy&&!Application.Current.Dispatcher.HasShutdownStarted)e.Cancel=true;};
        Checking();
    }
    void State(string heading,string message,string action,Action run){
        title.Text=heading;detail.Text=message;primary.Content=action;command=run;
        primary.IsEnabled=run!=null;
        later.IsEnabled=auto.IsEnabled=!busy;
        later.Content=action=="立即更新"?"稍后":"关闭";
        bar.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
    }
    internal void Finish(){busy=false;Close();}
    internal void Checking(){State("正在检查更新…","正在查询 GitHub 最新正式版。","检查中",null);}
    internal void Offer(DockRelease release){
        if(release==null)State("已是最新版本","你正在使用最新的 IslandDock 正式版。","重新检查",check);
        else State("新版本 v"+release.Version+" 可用","从 GitHub 下载并校验后，浮岛将自动重启，保留你的布局和偏好。校验值来自 GitHub，请确认信任此项目再安装。","立即更新",install);
    }
    internal void Error(string message){busy=false;State("未完成更新",message,"重试",check);}
    internal void Progress(int n){
        busy=true;bar.Value=Math.Min(100,n);
        State(n>100?"正在校验并准备安装…":"正在下载更新  "+n+"%","完成后将自动重新启动 IslandDock。","更新中",null);
    }
}
