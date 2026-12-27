using System;
using System.Runtime.InteropServices;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;

static class Status {
    [StructLayout(LayoutKind.Sequential)]public struct Power{public byte AC,flags,percent,save;public int remaining,life;}
    [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out Power info);
    [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(int v,IntPtr r,out int version,out IntPtr h);
    [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h,IntPtr r);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr ptr);
    [DllImport("wlanapi.dll")] static extern int WlanQueryInterface(IntPtr h,ref Guid id,int code,IntPtr r,out int size,out IntPtr data,IntPtr type);
    public static int Wifi(){
        int result=-1;
        try{
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){
                if(n.NetworkInterfaceType!=NetworkInterfaceType.Wireless80211 || n.OperationalStatus!=OperationalStatus.Up)continue;
                result=-2;
                var id=new Guid(n.Id);IntPtr h,ptr=IntPtr.Zero;int version,len;
                if(WlanOpenHandle(2,IntPtr.Zero,out version,out h)!=0)continue;
                try{
                    // WLAN_REALTIME_CONNECTION_QUALITY reports link quality without requesting SSID or location.
                    if(WlanQueryInterface(h,ref id,19,IntPtr.Zero,out len,out ptr,IntPtr.Zero)==0 && len>=8){
                        int pct=Marshal.ReadInt32(ptr,4);
                        if(pct>=0 && pct<=100)return pct;
                    }
                }finally{if(ptr!=IntPtr.Zero)WlanFreeMemory(ptr);WlanCloseHandle(h,IntPtr.Zero);}
            }
        }catch{}
        return result;
    }
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Devices{}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Enumerator{void Skip();void GetDefaultAudioEndpoint(int flow,int role,out Device device);}
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device{void Activate(ref Guid id,uint ctx,IntPtr p,[MarshalAs(UnmanagedType.Interface)]out Endpoint endpoint);}
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Endpoint{
        void Register();void Unregister();void Channels();void SetDB();void SetLevel(float level,IntPtr context);void GetDB();void GetLevel(out float level);
        void SetChannel();void SetChannelLevel();void GetChannel();void GetChannelLevel();void SetMute(int mute,IntPtr context);void GetMute(out int mute);
    }
    internal sealed class Mixer{
        public int level;
        public bool muted;
    }
    internal static Mixer Audio(int? level=null,bool? muted=null){
        Enumerator e=null;Device dev=null;Endpoint ep=null;
        try{
            e=(Enumerator)new Devices();e.GetDefaultAudioEndpoint(0,1,out dev);
            Guid id=typeof(Endpoint).GUID;dev.Activate(ref id,23,IntPtr.Zero,out ep);
            if(level.HasValue)ep.SetLevel(Math.Min(100,Math.Max(0,level.Value))/100f,IntPtr.Zero);
            if(muted.HasValue)ep.SetMute(muted.Value?1:0,IntPtr.Zero);
            float scalar;int mute;ep.GetLevel(out scalar);ep.GetMute(out mute);
            return new Mixer{level=(int)Math.Round(100*scalar),muted=mute!=0};
        }catch{return null;}
        finally{if(ep!=null)Marshal.ReleaseComObject(ep);if(dev!=null)Marshal.ReleaseComObject(dev);if(e!=null)Marshal.ReleaseComObject(e);}
    }
    public static int Sound(){
        var a=Audio();return a==null?-1:a.muted?0:a.level;
    }
    [DllImport("wlanapi.dll")]static extern int WlanEnumInterfaces(IntPtr h,IntPtr reserved,out IntPtr list);
    [DllImport("wlanapi.dll")]static extern int WlanGetProfileList(IntPtr h,ref Guid id,IntPtr reserved,out IntPtr list);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct Connection{
        public int mode;[MarshalAs(UnmanagedType.LPWStr)]public string profile;
        public IntPtr ssid,bssids;public int bssType,flags;
    }
    [DllImport("wlanapi.dll")]static extern int WlanConnect(IntPtr h,ref Guid id,ref Connection request,IntPtr reserved);
    internal sealed class SavedWifi{
        public Guid adapter;
        public string name;
        public bool active;
        public int signal=-1;
    }
    internal sealed class WifiState{
        public List<SavedWifi> entries=new List<SavedWifi>();
        public bool connected,hasAdapter,filtered;
    }
    static Dictionary<Guid,string> ActiveProfiles(){
        var active=new Dictionary<Guid,string>();
        try{
            foreach(var p in global::Windows.Networking.Connectivity.NetworkInformation.GetConnectionProfiles()){
                if(!p.IsWlanConnectionProfile||p.NetworkAdapter==null||
                  p.GetNetworkConnectivityLevel()==global::Windows.Networking.Connectivity.NetworkConnectivityLevel.None)continue;
                active[p.NetworkAdapter.NetworkAdapterId]=p.ProfileName;
            }
        }catch{}
        return active;
    }
    [DllImport("wlanapi.dll")]static extern int WlanGetAvailableNetworkList(IntPtr h,ref Guid id,uint flags,IntPtr reserved,out IntPtr list);
    static Dictionary<string,int> NearbySaved(IntPtr h,Guid guid){
        IntPtr list=IntPtr.Zero;
        try{
            // Only use the system's cached list on an explicit click and with
            // existing access. Never request location consent or force a scan.
            var access=global::Windows.Security.Authorization.AppCapabilityAccess.AppCapability.Create("location");
            if(access.CheckAccess()!=global::Windows.Security.Authorization.AppCapabilityAccess.AppCapabilityAccessStatus.Allowed)return null;
            if(WlanGetAvailableNetworkList(h,ref guid,0,IntPtr.Zero,out list)!=0)return null;
            var matches=new Dictionary<string,int>();
            for(int i=0;i<Marshal.ReadInt32(list)&&i<2048;i++){
                var row=IntPtr.Add(list,8+628*i);
                if((Marshal.ReadInt32(row,620)&2)==0||Marshal.ReadInt32(row,556)==0)continue;
                string name=Marshal.PtrToStringUni(row);
                if(!String.IsNullOrEmpty(name))matches[name]=Marshal.ReadInt32(row,604);
            }
            return matches.Count>0?matches:null;
        }catch{return null;}finally{if(list!=IntPtr.Zero)WlanFreeMemory(list);}
    }
    public static WifiState Networks(bool nearby=false){
        var result=new WifiState();
        IntPtr h=IntPtr.Zero,list=IntPtr.Zero;
        try{
            int version;
            if(WlanOpenHandle(2,IntPtr.Zero,out version,out h)!=0||WlanEnumInterfaces(h,IntPtr.Zero,out list)!=0)return result;
            var active=ActiveProfiles();
            // Windows returns an 8-byte list header, then fixed-size WLAN_INTERFACE_INFO
            // and WLAN_PROFILE_INFO records. Read names only, never profile XML or keys.
            for(int i=0;i<Marshal.ReadInt32(list)&&i<32;i++){
                IntPtr row=IntPtr.Add(list,8+532*i);
                Guid guid=(Guid)Marshal.PtrToStructure(row,typeof(Guid));
                bool up=Marshal.ReadInt32(row,528)==1;
                result.connected|=up;result.hasAdapter=true;
                string current;active.TryGetValue(guid,out current);
                var matches=nearby?NearbySaved(h,guid):null;
                result.filtered|=matches!=null;
                IntPtr profiles=IntPtr.Zero;
                try{
                    if(WlanGetProfileList(h,ref guid,IntPtr.Zero,out profiles)!=0)continue;
                    for(int j=0;j<Marshal.ReadInt32(profiles)&&j<1024;j++){
                        string name=Marshal.PtrToStringUni(IntPtr.Add(profiles,8+516*j));
                        if(String.IsNullOrEmpty(name))continue;
                        var wifi=new SavedWifi{adapter=guid,name=name,active=up&&name==current};
                        if(matches!=null&&!matches.TryGetValue(name,out wifi.signal)&&!wifi.active)continue;
                        if(wifi.active)result.entries.Insert(0,wifi);else result.entries.Add(wifi);
                    }
                }finally{if(profiles!=IntPtr.Zero)WlanFreeMemory(profiles);}
            }
        }catch{}finally{
            if(list!=IntPtr.Zero)WlanFreeMemory(list);
            if(h!=IntPtr.Zero)WlanCloseHandle(h,IntPtr.Zero);
        }
        return result;
    }
    public static bool Connect(SavedWifi wifi){
        IntPtr h=IntPtr.Zero;
        try{
            int ver;
            if(wifi==null||wifi.active||String.IsNullOrEmpty(wifi.name)||WlanOpenHandle(2,IntPtr.Zero,out ver,out h)!=0)return false;
            var request=new Connection{mode=0,profile=wifi.name,bssType=1};
            Guid guid=wifi.adapter;
            return WlanConnect(h,ref guid,ref request,IntPtr.Zero)==0;
        }catch{return false;}finally{if(h!=IntPtr.Zero)WlanCloseHandle(h,IntPtr.Zero);}
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr w,StringBuilder b,int c);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w,out int id);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int key,out int value,int len);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int n);
    public static Func<IntPtr,bool> RestorePreview;
    public static void Focus(IntPtr w){
        if(Shell.IsIconic(w)&&RestorePreview!=null&&RestorePreview(w))return;
        FocusNow(w);
    }
    public static void FocusNow(IntPtr w){if(Shell.IsIconic(w))ShowWindowAsync(w,9);Shell.SetForegroundWindow(w);}
    public static IEnumerable<KeyValuePair<IntPtr,string>> Windows(){
        int own=Process.GetCurrentProcess().Id,steps=0;
        for(IntPtr w=Shell.GetTopWindow(IntPtr.Zero);w!=IntPtr.Zero && steps++<3000;w=Shell.GetWindow(w,2)){
            if(!Shell.IsWindowVisible(w)||(Shell.GetWindowLong(w,-20)&0x80)!=0||w==Shell.GetShellWindow())continue;
            int pid,cloaked;GetWindowThreadProcessId(w,out pid);
            if(own==pid || (DwmGetWindowAttribute(w,14,out cloaked,4)==0 && cloaked!=0))continue;
            var title=new StringBuilder(256);if(GetWindowText(w,title,256)<1)continue;
            yield return new KeyValuePair<IntPtr,string>(w,title.ToString());
        }
    }
    public static ImageSource Glyph(string kind,int value,bool plugged=false){
        var drawing=new DrawingGroup();
        using(var g=drawing.Open()){
            Brush white=Brushes.White;
            var pen=new Pen(white,1.65){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            g.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,kind=="power"?28:22,22));
            if(kind=="wifi"){
                string[] arcs={"M7.6 14 Q11 11.3 14.4 14","M4.7 10.8 Q11 5.55 17.3 10.8","M1.9 7.55 Q11 -.1 20.1 7.55"};
                for(int i=0;i<3;i++){
                    var ink=new Pen(value==-1 || (value>=0 && value<i*32)?Art.B("65FFFFFF"):white,2.35){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                    g.DrawGeometry(null,ink,Geometry.Parse(arcs[i]));
                }
                g.DrawEllipse(white,null,new Point(11,17.3),1.6,1.6);
                if(value==-1)g.DrawLine(pen,new Point(3,3),new Point(19,19));
            }else if(kind=="power"){
                g.DrawRoundedRectangle(null,new Pen(Art.B("B5FFFFFF"),1.2),new Rect(1,4.5,22.7,13),3.6,3.6);
                g.DrawRoundedRectangle(Art.B("CCFFFFFF"),null,new Rect(25.2,8.65,1.9,4.7),1,1);
                if(value>0)g.DrawRoundedRectangle(plugged?Art.B("70F59D"):value<20?Art.B("FF695D"):white,null,new Rect(2.5,6,19.7*value/100,10),2.1,2.1);
                if(plugged)g.DrawGeometry(Art.B("162635"),new Pen(Art.B("CCFFFFFF"),.55),Geometry.Parse("M14.9 2 L7.4 12.3 H11.7 L10 20 L17.9 9.6 H13.4Z"));
            }else if(kind=="sound"){
                g.DrawGeometry(white,null,Geometry.Parse("M1 8 H5 L10 3.5 V18.5 L5 14 H1Z"));
                if(value==0)g.DrawGeometry(null,pen,Geometry.Parse("M14 8 L20 14 M20 8 L14 14"));
                else{
                    if(value>0)g.DrawGeometry(null,pen,Geometry.Parse("M13 8 Q15.5 11 13 14"));
                    if(value>=33)g.DrawGeometry(null,pen,Geometry.Parse("M15.7 5.8 Q20 11 15.7 16.2"));
                    if(value>=66)g.DrawGeometry(null,pen,Geometry.Parse("M18.3 3.5 Q24.2 11 18.3 18.5"));
                }
            }else if(kind=="control"){
                for(int j=0;j<2;j++){
                    g.DrawRoundedRectangle(white,null,new Rect(2,3.3+j*8.5,18,6.7),3.35,3.35);
                    g.DrawEllipse(Art.B("32343E"),null,new Point(j==0?5.5:16.5,6.65+8.5*j),2.27,2.27);
                }
            }else{
                g.DrawEllipse(white,null,new Point(15.9,5.25),2.9,2.9);
                g.DrawGeometry(white,null,Geometry.Parse("M.4 16 L7.7 4.8 Q8.6 3.4 9.6 4.8 L14 11.8 L15.9 9.3 Q16.7 8.2 17.5 9.6 L21.8 16 H17 L16 14.4 L14.5 16 L8.6 7.8 L3.9 16 Z M4 17.6 Q11 19.1 19 17.6 Q12 22 4 17.6 Z"));
            }
        }
        drawing.Freeze();return new DrawingImage(drawing);
    }
}
