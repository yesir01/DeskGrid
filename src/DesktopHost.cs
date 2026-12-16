using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
using PixelRect=System.Drawing.Rectangle;

namespace DeskGrid {
partial class Board {
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr hwnd,int which);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr hwnd,int flags);
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr hwnd);
    const int Prev=3,RootWindow=2,TopmostStyle=8,ChildStyle=0x40000000;
    const int PositionOnly=0x0013|0x0200; // No move, size, activation or owner changes.
    bool placing;
    const uint ForegroundEvent=0x0003,MoveSizeEnd=0x000B,MinimizeStart=0x0016,MinimizeEnd=0x0017;
    const uint OutOfContextSkipOwnProcess=0x0002;
    delegate void WinEventProc(IntPtr hook,uint kind,IntPtr window,int objectId,int child,uint thread,uint time);
    [DllImport("user32.dll")]static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WinEventProc callback,uint process,uint thread,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(IntPtr hook);
    readonly IntPtr[] hooks=new IntPtr[3];
    WinEventProc surfaceEvent;
    DispatcherTimer surfaceWatch,surfaceChange;
    IntPtr shellWindow,previousWindow,foreground;
    DateTime refreshShell;
    internal bool IndependentSurface{
        get{return Handle!=IntPtr.Zero&&GetAncestor(Handle,RootWindow)==Handle&&
            (Win.GetWindowLong(Handle,-16)&ChildStyle)==0;}
    }
    internal bool DisplayReady{
        get{return IndependentSurface&&IsVisible&&IsLoaded&&Win.IsWindowVisible(Handle)&&
            !Win.IsIconic(Handle)&&Opacity>0&&Layer.ActualWidth>0&&Layer.ActualHeight>0&&
            (Hidden||Drawing||!S.Visible.Any()||Layer.Children.OfType<GroupView>().Any(v=>v.IsVisible&&v.ActualHeight>0));}
    }
    void InitSurface(){
        // An Explorer child HWND can accept mouse input yet contribute no pixels
        // to a redirected desktop. Keep the layered WPF window independent.
        surfaceWatch=new DispatcherTimer(DispatcherPriority.Background){
            Interval=TimeSpan.FromMilliseconds(1500)
        };
        surfaceWatch.Tick+=delegate{MaintainDesktop(false);};
        surfaceChange=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(30)};
        surfaceChange.Tick+=delegate{surfaceChange.Stop();MaintainDesktop(false);};
        // Out-of-context events run on this installing dispatcher thread.
        // Keep the delegate rooted for the entire lifetime of the native hooks.
        surfaceEvent=OnSurfaceEvent;
        IsVisibleChanged+=delegate{
            if(IsVisible)StartSurface();
            else StopSurface();
        };
        Closed+=delegate{StopSurface();};
    }
    IntPtr Hook(uint first,uint last){
        return SetWinEventHook(first,last,IntPtr.Zero,surfaceEvent,0,0,OutOfContextSkipOwnProcess);
    }
    void StartSurface(){
        if(surfaceWatch.IsEnabled)return;
        hooks[0]=Hook(ForegroundEvent,ForegroundEvent);
        hooks[1]=Hook(MinimizeStart,MinimizeEnd);
        hooks[2]=Hook(MoveSizeEnd,MoveSizeEnd);
        surfaceWatch.Start();UI.Later(Lower);
    }
    void StopSurface(){
        surfaceWatch.Stop();surfaceChange.Stop();
        for(int i=0;i<hooks.Length;i++){
            if(hooks[i]!=IntPtr.Zero)UnhookWinEvent(hooks[i]);
            hooks[i]=IntPtr.Zero;
        }
    }
    void OnSurfaceEvent(IntPtr hook,uint kind,IntPtr window,int objectId,int child,uint thread,uint time){
        if(!surfaceWatch.IsEnabled||IsPeek||App.Closing||App.SessionLocked)return;
        if(objectId!=0||child!=0)return;
        if(!surfaceChange.IsEnabled)surfaceChange.Start();
    }
    internal static bool CoversScreen(string cls,PixelRect window,PixelRect screen){
        return cls!="Progman"&&cls!="WorkerW"&&cls!="Shell_TrayWnd"&&cls!="Shell_SecondaryTrayWnd"&&
            screen.Width>0&&screen.Height>0&&window.Contains(screen);
    }
    internal bool IsFullscreenAppActive(){
        if(IsPeek)return false;
        IntPtr active=Win.GetForegroundWindow();
        if(active==IntPtr.Zero||active==Handle||!IsWindow(active)||Win.IsIconic(active)||!Win.IsWindowVisible(active)||
            (App.Settings!=null&&active==new WindowInteropHelper(App.Settings).Handle))return false;
        DesktopArea.Edges rect;
        return DesktopArea.GetWindowRect(active,out rect)&&
            CoversScreen(Win.Class(active),rect.Rect,Forms.Screen.FromHandle(active).Bounds);
    }
    static IntPtr FindShell(){
        var icons=Win.IconList();
        if(icons==IntPtr.Zero)return IntPtr.Zero;
        var shell=GetAncestor(icons,RootWindow);
        string cls=Win.Class(shell);
        return cls=="WorkerW"||cls=="Progman"?shell:IntPtr.Zero;
    }
    void MaintainDesktop(bool force){
        if(placing||IsPeek||App.Closing||!App.Running||App.SessionLocked||Handle==IntPtr.Zero||!IsVisible)return;
        if(!force&&IsFullscreenAppActive())return;
        if(Win.IsIconic(Handle)||!Win.IsWindowVisible(Handle)){
            Win.ShowWindowAsync(Handle,Win.IsIconic(Handle)?4:8);
            return;
        }
        var now=DateTime.UtcNow;
        if(force||now>=refreshShell||shellWindow!=IntPtr.Zero&&!IsWindow(shellWindow)){
            var current=FindShell();
            // Logon tasks may be running before Explorer has created its icon view.
            refreshShell=current==IntPtr.Zero?now.AddMilliseconds(120):now.AddSeconds(3);
            if(current!=shellWindow){
                shellWindow=current;force=true;
                if(current!=IntPtr.Zero)UI.Later(App.SyncNativeIcons);
            }
        }
        if(shellWindow==IntPtr.Zero){
            if(force)Win.Bottom(Handle);
            return;
        }
        // Show Desktop moves Explorer through the Z order. Follow its immediate
        // predecessor, never HWND_TOPMOST or the foreground application itself.
        IntPtr before=GetWindow(shellWindow,Prev),active=Win.GetForegroundWindow();
        bool changed=previousWindow!=before||active!=foreground;
        previousWindow=before;foreground=active;
        if(before==Handle||!force&&!changed)return;
        if(before!=IntPtr.Zero&&(Win.GetWindowLong(before,-20)&TopmostStyle)!=0)
            before=IntPtr.Zero;
        placing=true;
        try{
            if(!Win.SetWindowPos(Handle,before,0,0,0,0,PositionOnly))previousWindow=Handle;
        }finally{placing=false;}
    }
}
}
