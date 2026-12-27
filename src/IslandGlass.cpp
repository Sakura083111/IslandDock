#define NOMINMAX
#include <windows.h>
#include <dwmapi.h>
#include <DispatcherQueue.h>
#include <windows.ui.composition.interop.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.System.h>
#include <winrt/Windows.UI.h>
#include <winrt/Windows.UI.Composition.h>
#include <winrt/Windows.UI.Composition.Desktop.h>
#include <memory>
using namespace winrt;
using namespace winrt::Windows::UI::Composition;
using DesktopInterop = ABI::Windows::UI::Composition::Desktop::ICompositorDesktopInterop;
using Target = Desktop::DesktopWindowTarget;
using winrt::Windows::System::DispatcherQueue;
using winrt::Windows::System::DispatcherQueueController;

struct Engine{
    DispatcherQueueController dispatcher{nullptr};
    Compositor comp{nullptr};
    Engine(){
        if(!DispatcherQueue::GetForCurrentThread()){
            DispatcherQueueOptions opts{sizeof(opts), DQTYPE_THREAD_CURRENT,DQTAT_COM_NONE};
            check_hresult(CreateDispatcherQueueController(opts,reinterpret_cast<PDISPATCHERQUEUECONTROLLER*>(put_abi(dispatcher))));
        }
        comp=Compositor();
    }
};
static Engine* engine=nullptr;
static LRESULT CALLBACK GlassProc(HWND w,UINT msg,WPARAM wp,LPARAM lp){
    if(msg==WM_NCHITTEST)return HTTRANSPARENT;
    if(msg==WM_MOUSEACTIVATE)return MA_NOACTIVATE;
    if(msg==WM_CLOSE)return 0;
    return DefWindowProcW(w,msg,wp,lp);
}
struct Backdrop{
    HWND hwnd=nullptr;
    Target target{nullptr};
    SpriteVisual root{nullptr};
    CompositionRoundedRectangleGeometry geom{nullptr};
    int width=0,height=0;
    float curve=0;
    void init(){
        if(!engine)engine=new Engine();
        auto& c=engine->comp;
        WNDCLASSW cls{};cls.lpfnWndProc=GlassProc;cls.hInstance=GetModuleHandle(nullptr);
        cls.lpszClassName=L"IslandGlass.RoundedBackdrop";
        if(!RegisterClassW(&cls)&&GetLastError()!=ERROR_CLASS_ALREADY_EXISTS)throw_last_error();
        hwnd=CreateWindowExW(WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW|WS_EX_NOREDIRECTIONBITMAP|WS_EX_TRANSPARENT,
            cls.lpszClassName,L"",WS_POPUP,0,0,1,1,nullptr,nullptr,cls.hInstance,nullptr);
        if(!hwnd)throw_last_error();
        BOOL enable=TRUE;
        check_hresult(DwmSetWindowAttribute(hwnd,DWMWA_USE_HOSTBACKDROPBRUSH,&enable,sizeof(enable)));
        auto interop=c.as<DesktopInterop>();
        check_hresult(interop->CreateDesktopWindowTarget(hwnd,false,reinterpret_cast<ABI::Windows::UI::Composition::Desktop::IDesktopWindowTarget**>(put_abi(target))));
        root=c.CreateSpriteVisual();
        root.Brush(c.CreateHostBackdropBrush());
        geom=c.CreateRoundedRectangleGeometry();
        root.Clip(c.CreateGeometricClip(geom));
        target.Root(root);
    }
    void size(int w,int h,float r){
        if(w==width&&h==height&&curve==r)return;
        width=w;height=h;curve=r;
        // Leave a little wallpaper detail beneath the compositor's soft backdrop.
        root.Opacity(w>h*2 ? .76f : .84f);
        root.Size({float(w),float(h)});
        geom.Size({float(w),float(h)});
        geom.CornerRadius({r,r});
    }
    ~Backdrop(){
        try{if(target){target.Root(nullptr);target.Close();}}catch(...){}
        if(hwnd)DestroyWindow(hwnd);
    }
};
extern "C" __declspec(dllexport) HRESULT WINAPI NewGlass(Backdrop** output,HWND* hwnd) noexcept{
    try{
        auto obj=std::make_unique<Backdrop>();obj->init();
        *hwnd=obj->hwnd;*output=obj.release();return S_OK;
    }catch(...){return to_hresult();}
}
extern "C" __declspec(dllexport) HRESULT WINAPI SizeGlass(Backdrop* b,int w,int h,float r) noexcept{
    try{b->size(w,h,r);return S_OK;}catch(...){return to_hresult();}
}
extern "C" __declspec(dllexport) void WINAPI CloseGlass(Backdrop* b) noexcept{delete b;}
extern "C" __declspec(dllexport) void WINAPI EndGlass() noexcept{
    if(!engine)return;
    try{if(engine->comp)engine->comp.Close();}catch(...){}
    delete engine;engine=nullptr;
}
