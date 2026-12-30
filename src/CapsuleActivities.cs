using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

partial class IslandMenu {
    readonly TextBlock timelineLabel=Label("",12),timerLabel=Label("",13,true);
    readonly StackPanel timerActions=Row();
    Grid seekArea;
    string seekSource,seekTitle;
    double fraction;
    long timerState;
    string timerFile=Path.Combine(Shell.root,"countdown.txt");
    const long Finished=-1;
    static string Duration(double seconds){
        var t=TimeSpan.FromSeconds(Math.Min(8640000,Math.Max(0,Math.Floor(seconds))));
        return t.TotalHours>=1?((int)t.TotalHours)+t.ToString(@"\:mm\:ss"):((int)t.TotalMinutes)+t.ToString(@"\:ss");
    }
    double Remaining{get{return timerState>0?Math.Max(0,(timerState-DateTime.UtcNow.Ticks)/(double)TimeSpan.TicksPerSecond):
        timerState<Finished?-timerState/(double)TimeSpan.TicksPerSecond:0;}}
    string TimerCaption{get{return timerState==0?"":timerState==Finished?"倒计时结束":(timerState<0?"已暂停 ":"倒计时 ")+Duration(Math.Ceiling(Remaining));}}
    void ChangeTimer(long state){
        timerState=state;
        try{LocalSettings.Write(timerFile,state);}catch(IOException){Flash("倒计时保存失败");}catch(UnauthorizedAccessException){Flash("倒计时保存失败");}
        TimerButtons();UpdatePod();
    }
    void TickCountdown(){
        if(timerState>0&&Remaining<=0){
            ChangeTimer(Finished);System.Media.SystemSounds.Exclamation.Play();
            if(ActivePod())Expand();
        }else if(timerState!=0){timerLabel.Text=TimerCaption;UpdatePod();}
    }
    void TimerButton(string caption,Action click){
        var b=new Button{Content=caption,Margin=new Thickness(0,5,6,0),Padding=new Thickness(9,3,9,3),
            Background=Art.B("FF303440"),Foreground=Brushes.White,BorderThickness=new Thickness(0),Cursor=Cursors.Hand};
        b.Click+=delegate{pinned=true;click();};timerActions.Children.Add(b);
    }
    void TimerButtons(){
        timerActions.Children.Clear();timerLabel.Text=timerState==0?"倒计时":TimerCaption;
        if(timerState==0){
            foreach(int minutes in new[]{1,5,25}){int selected=minutes;TimerButton(minutes+" 分钟",()=>ChangeTimer(DateTime.UtcNow.AddMinutes(selected).Ticks));}
        }else if(timerState==Finished)TimerButton("完成",()=>ChangeTimer(0));
        else{
            TimerButton(timerState>0?"暂停":"继续",()=>ChangeTimer(timerState>0?-Math.Max(2,timerState-DateTime.UtcNow.Ticks):DateTime.UtcNow.Ticks-timerState));
            TimerButton("取消",()=>ChangeTimer(0));
        }
    }
    void AddCountdown(StackPanel stack){
        try{long value;if(File.Exists(timerFile)&&long.TryParse(File.ReadAllText(timerFile),out value)&&value>=-TimeSpan.TicksPerDay&&value<=DateTime.MaxValue.Ticks)timerState=value;}catch(IOException){}catch(UnauthorizedAccessException){}
        timerLabel.Margin=new Thickness(0,9,0,0);stack.Children.Add(timerLabel);stack.Children.Add(timerActions);TimerButtons();
    }
    void AddSeekBar(StackPanel stack){
        seekArea=new Grid{Height=18,Background=Brushes.Transparent};
        seekArea.Children.Add(rail);stack.Children.Add(seekArea);stack.Children.Add(timelineLabel);
        seekArea.MouseLeftButtonDown+=(s,e)=>{
            if(!player.available||!player.seekable||player.length<=0)return;
            pinned=true;seekSource=player.source;seekTitle=player.title;
            if(seekArea.CaptureMouse()){PreviewSeek(e.GetPosition(seekArea));e.Handled=true;}
        };
        seekArea.MouseMove+=(s,e)=>{if(seekArea.IsMouseCaptured)PreviewSeek(e.GetPosition(seekArea));};
        seekArea.MouseLeftButtonUp+=async(s,e)=>{
            if(!seekArea.IsMouseCaptured)return;
            PreviewSeek(e.GetPosition(seekArea));double target=fraction;
            var source=seekSource;var title=seekTitle;
            seekArea.ReleaseMouseCapture();e.Handled=true;
            if(!await player.Seek(target,source,title))Flash("播放器未能跳转");
            readAgain=DateTime.MinValue;
        };
        seekArea.LostMouseCapture+=delegate{PaintSeekBar();};
        seekArea.SizeChanged+=delegate{PaintSeekBar();};
    }
    void PreviewSeek(Point p){fraction=Math.Max(0,Math.Min(1,p.X/Math.Max(1,seekArea.ActualWidth)));PaintSeekBar();}
    void PaintSeekBar(){
        bool timed=player.available&&player.length>0;
        seekArea.Visibility=timelineLabel.Visibility=timed?Visibility.Visible:Visibility.Collapsed;
        if(!timed)return;
        bool can=player.seekable;
        seekArea.Cursor=can?Cursors.Hand:Cursors.Arrow;
        seekArea.ToolTip=can?"点击或拖动以跳转":"当前播放器仅支持查看进度";
        double pos=seekArea.IsMouseCaptured?fraction*player.length:Math.Min(player.length,Math.Max(0,player.position));
        progress.Width=seekArea.ActualWidth*pos/player.length;
        timelineLabel.Text=Duration(pos)+"  /  "+Duration(player.length);
    }
}
