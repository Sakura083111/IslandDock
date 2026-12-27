using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Runtime.InteropServices;

partial class IslandMenu {
    [StructLayout(LayoutKind.Sequential)]
    struct MouseDevice {
        public ushort page,usage;
        public uint flags;
        public IntPtr target;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct InputHeader {
        public uint type,size;
        public IntPtr device,parameter;
    }
    [DllImport("user32.dll")]
    static extern bool RegisterRawInputDevices(MouseDevice[] devices,uint count,uint size);
    [DllImport("user32.dll")]
    static extern uint GetRawInputData(IntPtr input,uint command,byte[] buffer,ref uint size,uint headerSize);
    [DllImport("user32.dll")] static extern uint GetMessagePos();

    bool watching;
    readonly byte[] mousePacket=new byte[64];
    static readonly uint headerBytes=(uint)Marshal.SizeOf(typeof(InputHeader));
    void WatchPanels(){
        popup.Opened+=delegate{UpdateMouseWatch();};
        popup.Closed+=delegate{UpdateMouseWatch();};
        details.Opened+=delegate{UpdateMouseWatch();};
        details.Closed+=delegate{pinned=false;UpdateMouseWatch();UpdatePod();};
    }
    // Observe mouse presses only while a panel is open. Windows still delivers
    // the original click to the application under the pointer.
    void UpdateMouseWatch(){
        bool need=!closed&&(popup.IsOpen||details.IsOpen);
        if(handle==IntPtr.Zero||need==watching)return;
        var device=new MouseDevice{page=1,usage=2,flags=need?0x100u:1u,target=need?handle:IntPtr.Zero};
        if(RegisterRawInputDevices(new[]{device},1,(uint)Marshal.SizeOf(typeof(MouseDevice))))watching=need;
        else if(need){
            if(popup.IsOpen)popup.StaysOpen=false;
            if(details.IsOpen)details.StaysOpen=false;
        }
    }
    void HandleMouseInput(IntPtr packet){
        uint size=(uint)mousePacket.Length;
        uint count=GetRawInputData(packet,0x10000003,mousePacket,ref size,headerBytes);
        if(count==uint.MaxValue||count<headerBytes+6||BitConverter.ToUInt32(mousePacket,0)!=0)return;
        // RAWMOUSE.usButtonFlags follows a 4-byte aligned union.
        ushort flags=BitConverter.ToUInt16(mousePacket,(int)headerBytes+4);
        if((flags&0x15)==0)return;
        uint pos=GetMessagePos();
        DismissOutside(new Point(unchecked((short)pos),unchecked((short)(pos>>16))));
    }
    static bool InsidePanel(Popup panel,Point point){
        if(panel.Child==null)return false;
        var source=PresentationSource.FromVisual(panel.Child) as HwndSource;
        RECT bounds;
        if(source==null||!GetWindowRect(source.Handle,out bounds))return false;
        if(point.X>=bounds.x&&point.X<bounds.r&&point.Y>=bounds.y&&point.Y<bounds.b)return true;
        var anchor=panel.PlacementTarget as FrameworkElement;
        if(anchor==null||PresentationSource.FromVisual(anchor)==null)return false;
        return new Rect(anchor.RenderSize).Contains(anchor.PointFromScreen(point));
    }
    void DismissOutside(Point screen){
        if(details.IsOpen&&!InsidePanel(details,screen))CollapsePod();
        if(popup.IsOpen&&!InsidePanel(popup,screen))popup.IsOpen=false;
    }
}
