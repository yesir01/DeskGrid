using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace DeskGrid {
partial class Board {
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr hwnd,int which);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr hwnd,int flags);
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr hwnd);
    const int Prev=3,RootWindow=2,TopmostStyle=8,ChildStyle=0x40000000;
    const int PositionOnly=0x0013|0x0200; // No move, size, activation or owner changes.
    bool placing;
    DispatcherTimer surfaceWatch;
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
            Interval=TimeSpan.FromMilliseconds(85)
        };
        surfaceWatch.Tick+=delegate{MaintainDesktop(false);};
        IsVisibleChanged+=delegate{
            if(IsVisible){surfaceWatch.Start();UI.Later(Lower);}
            else surfaceWatch.Stop();
        };
        Closed+=delegate{surfaceWatch.Stop();};
    }
    static IntPtr FindShell(){
        var icons=Win.IconList();
        if(icons==IntPtr.Zero)return IntPtr.Zero;
        var shell=GetAncestor(icons,RootWindow);
        string cls=Win.Class(shell);
        return cls=="WorkerW"||cls=="Progman"?shell:IntPtr.Zero;
    }
    void MaintainDesktop(bool force){
        if(placing||IsPeek||App.Closing||!App.Running||Handle==IntPtr.Zero||!IsVisible)return;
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
