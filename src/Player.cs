using System;
using System.Threading.Tasks;
using Windows.Media.Control;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
class Player {
    Manager manager;Session session;DateTime retry;
    public string source="";
    public string title="",artist="";public bool playing,available;public double position,length;
    public async Task Refresh(){
        if(manager==null&&DateTime.UtcNow<retry)return;
        try{
            if(manager==null)manager=await Manager.RequestAsync();
            session=manager.GetCurrentSession();
            if(session==null){available=playing=false;source=title=artist="";length=position=0;return;}
            var state=session.GetPlaybackInfo();
            bool running=state!=null&&state.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var data=await session.TryGetMediaPropertiesAsync();
            var ts=session.GetTimelineProperties();
            source=session.SourceAppUserModelId??"";
            title=data.Title??"";artist=data.Artist??"";available=true;playing=running;
            length=ts.EndTime.TotalSeconds;
            position=ts.Position.TotalSeconds;
            if(playing)position+=Math.Max(0,(DateTimeOffset.Now-ts.LastUpdatedTime).TotalSeconds);
        }catch{manager=null;session=null;available=playing=false;source=title=artist="";retry=DateTime.UtcNow.AddSeconds(12);}
    }
    public async Task<bool> Control(int n){
        try{if(session==null)return false;
            if(n==0)return await session.TryTogglePlayPauseAsync();
            if(n<0)return await session.TrySkipPreviousAsync();
            return await session.TrySkipNextAsync();
        }catch{return false;}
    }
}
