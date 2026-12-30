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
        idleMemory.Reset();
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
    // One request per sustained period of occlusion, never a working-set cap.
    internal sealed class IdlePeriod {
        long since=-1,last=-1;
        bool done;
        internal int Generation{get;private set;}
        internal void Reset(){if(since>=0)Generation++;since=-1;done=false;}
        internal void RetryLater(){since=-1;Generation++;}
        internal void Completed(long seconds){since=seconds;done=true;last=seconds;}
        internal bool Due(long seconds,bool covered){
            if(!covered){Reset();return false;}
            if(since<0)since=seconds;
            // Re-entering the desktop starts a new quiet period. During
            // uninterrupted coverage only recheck for large rebounds.
            if(seconds-since<35||(last>=0&&seconds-last<(done?180:45)))return false;
            return true;
        }
    }
    readonly IdlePeriod idleMemory=new IdlePeriod();
    [DllImport("psapi.dll",SetLastError=true)]internal static extern bool EmptyWorkingSet(IntPtr process);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr hwnd,int key,out int value,int size);
    [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
    [DllImport("gdi32.dll")]static extern int CombineRgn(IntPtr dst,IntPtr a,IntPtr b,int mode);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
    // Subtract visible windows above the board, including maximized apps
    // behind small utility windows. Exclude space between monitors.
    bool WorkspaceCovered(){
        IntPtr remaining=CreateRectRgn(0,0,0,0);
        if(remaining==IntPtr.Zero)return false;
        try{
            foreach(var part in Area.Parts){
                if(ApplyRect(remaining,part,2)==0)return false; // RGN_OR
            }
            IntPtr w=Handle;
            for(int i=0;i<128;i++){
                w=GetWindow(w,Prev);
                if(w==IntPtr.Zero||w==Handle)break;
                if(!Win.IsWindowVisible(w)||Win.IsIconic(w)||(Win.GetWindowLong(w,-20)&0x80020)!=0)continue;
                DesktopArea.Edges r;int cloaked;
                if(!DesktopArea.GetWindowRect(w,out r)||!r.Rect.IntersectsWith(Area.Extent)||
                    DwmGetWindowAttribute(w,14,out cloaked,4)!=0||cloaked!=0)continue;
                string cls=Win.Class(w);
                if(cls=="Progman"||cls=="WorkerW"||cls=="Shell_TrayWnd"||cls=="Shell_SecondaryTrayWnd")continue;
                int result=ApplyRect(remaining,r.Rect,4); // RGN_DIFF
                if(result<=1)return result==1;
            }
            return false;
        }finally{DeleteObject(remaining);}
    }
    static int ApplyRect(IntPtr remaining,PixelRect rect,int mode){
        var part=CreateRectRgn(rect.Left,rect.Top,rect.Right,rect.Bottom);
        if(part==IntPtr.Zero)return 0;
        try{return CombineRgn(remaining,remaining,part,mode);}
        finally{DeleteObject(part);}
    }
    string idleState;
    bool IdleStatus(string state){
        if(state!=idleState){
            idleState=state;
            Journal.Rate("idle."+state,15000,"Memory","闲置判断 "+state);
        }
        return state=="完全遮挡";
    }
    bool CoveredAndIdle(){
        if(!IsVisible||IsPeek||Moving||Drawing||Sizing!=null||IsMouseCaptureWithin||
            App.Copies!=0||App.Closing||App.SessionLocked||App.ReadingInitial||Area==null||UI.OpenMenuCount!=0)
            return IdleStatus("桌格操作中");
        if(App.Settings!=null&&App.Settings.IsVisible&&App.Settings.WindowState!=System.Windows.WindowState.Minimized)
            return IdleStatus("设置可见");
        IntPtr w=Win.GetForegroundWindow();
        if(w==IntPtr.Zero||w==Handle)return IdleStatus("桌面活动中");
        foreach(var child in Layer.Children){
            var view=child as GroupView;
            if(view!=null&&(view.InTransition||view.HandingOff||view.HoverOpen||view.MenuOpen))return IdleStatus("分组活动中");
        }
        // A covered WPF window may retain MouseOver until the next mouse move.
        // Verify the foreground bounds directly before walking the Z order.
        DesktopArea.Edges rect;
        if(!Win.IsIconic(w)&&Win.IsWindowVisible(w)&&DesktopArea.GetWindowRect(w,out rect)&&
           CoversScreen(Win.Class(w),rect.Rect,Area.Extent)&&(Win.GetWindowLong(w,-20)&0x80020)==0)
            return IdleStatus("完全遮挡");
        if(IsActive||IsMouseOver)return IdleStatus("鼠标位于桌格");
        return IdleStatus(WorkspaceCovered()?"完全遮挡":"未完全遮挡");
    }
    // Logon only. Once input begins, the regular occlusion policy owns residency.
    internal sealed class StartupPeriod {
        int ticks,quiet;
        bool finished;
        internal bool Pending{get{return !finished;}}
        internal bool Due(bool ready,bool interacted){
            if(finished)return false;
            if(interacted||++ticks>20){finished=true;return false;}
            quiet=ready?quiet+1:0;
            finished=quiet>=3;return finished;
        }
    }
    readonly StartupPeriod startup=new StartupPeriod();
    bool StartupBusy(){
        return LastRoll!=0||Moving||Drawing||Sizing!=null||IsMouseCaptureWithin||IsPeek||
            App.Copies!=0||App.Closing||App.SessionLocked||!App.Running||!IsVisible||
            (App.Settings!=null&&App.Settings.IsVisible)||
            Layer.Children.OfType<GroupView>().Any(v=>v.IsMouseOver||v.InTransition||v.HandingOff||v.HoverOpen);
    }
    bool firstShow=true;
    internal void BeforeFirstShow(){
        if(!firstShow)return;
        firstShow=false;
        // Separate the driver initialization high-water mark from creation
        // of the full-size layered window. Never run on resume or hover.
        if(Program.Login&&!Program.SoftwareOnly&&!Program.Test&&LastRoll==0)TrimStartup(true);
    }
    void FinishStartup(){
        if(StartupBusy()||App.ReadingInitial||App.Icons.Loading||geometryPending)return;
        TrimStartup(false);
    }
    void TrimStartup(bool beforeShow){
        try{
            using(var p=System.Diagnostics.Process.GetCurrentProcess()){
                long before=p.WorkingSet64>>20;
                if(before<(beforeShow?128:160))return;
                if(!EmptyWorkingSet(p.Handle)){
                    Journal.Warn("Memory","启动工作集回收失败 "+Marshal.GetLastWin32Error());return;
                }
                if(!beforeShow)foreach(var view in Layer.Children.OfType<GroupView>())view.InvalidateVisual();
                Journal.Info("Memory",(beforeShow?"首次显示前":"登录初始化完成")+"，已请求回收启动驻留页，原工作集 "+before+"MB");
            }
        }catch(Exception ex){Journal.Error("Memory.Startup",ex);}
    }
    bool reclaimQueued;
    long observedRoll,lastTrimCommit;
    void MaintainResidency(){
        if(Program.Test)return;
        if(Program.Login&&startup.Pending&&startup.Due(!App.ReadingInitial&&!App.Icons.Loading&&!geometryPending,StartupBusy()))
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(FinishStartup));
        long now=System.Diagnostics.Stopwatch.GetTimestamp()/System.Diagnostics.Stopwatch.Frequency;
        // Also catch a short interaction entirely between two maintenance ticks.
        if(observedRoll!=LastRoll){observedRoll=LastRoll;idleMemory.Reset();}
        if(!idleMemory.Due(now,CoveredAndIdle())||reclaimQueued)return;
        int generation=idleMemory.Generation;
        long roll=LastRoll;
        reclaimQueued=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
            reclaimQueued=false;
            if(generation!=idleMemory.Generation)return;
            if(roll!=LastRoll||!App.Running||!CoveredAndIdle()||!App.CanTrim()){idleMemory.Reset();return;}
            Frost.ReleaseScratch();
            Compositor.Dispose();
            long commit,working;
            if(!Win.TryReadProcessMemory(out commit,out working)){idleMemory.RetryLater();return;}
            bool collect=commit-lastTrimCommit>(48L<<20);
            // Sample the working set after any pending finalizers. The quiet
            // interval can end while they run, even without a new foreground HWND.
            reclaimQueued=App.TryTrimMemory(collect,bytes=>bytes>=(115L<<20)&&
                generation==idleMemory.Generation&&roll==LastRoll&&App.Running&&CoveredAndIdle(),delegate(bool trimmed){
                reclaimQueued=false;
                if(generation!=idleMemory.Generation||roll!=LastRoll)return;
                long after,resident;
                if((collect||trimmed)&&Win.TryReadProcessMemory(out after,out resident)){
                    lastTrimCommit=after;
                    Journal.Info("Memory","遮挡回收后工作集 "+(resident>>20)+"MB，私有提交 "+(after>>20)+"MB");
                }
                if(trimmed)idleMemory.Completed(now);
                else idleMemory.RetryLater();
            });
            if(!reclaimQueued)idleMemory.RetryLater();
        }));
    }
    static IntPtr FindShell(){
        var icons=Win.IconList();
        if(icons==IntPtr.Zero)return IntPtr.Zero;
        var shell=GetAncestor(icons,RootWindow);
        string cls=Win.Class(shell);
        return cls=="WorkerW"||cls=="Progman"?shell:IntPtr.Zero;
    }
    internal static bool IsWindowAbove(IntPtr upper,IntPtr lower){
        if(upper==IntPtr.Zero||lower==IntPtr.Zero||upper==lower)return false;
        IntPtr cur=lower;
        for(int i=0;i<512;i++){
            cur=GetWindow(cur,Prev);
            if(cur==IntPtr.Zero)return false;
            if(cur==upper)return true;
        }
        return false;
    }
    static bool VisibleApplication(IntPtr window){
        if(!Win.IsWindowVisible(window)||Win.IsIconic(window)||(Win.GetWindowLong(window,-20)&TopmostStyle)!=0)return false;
        string cls=Win.Class(window);
        if(cls=="Progman"||cls=="WorkerW"||cls=="Shell_TrayWnd"||cls=="Shell_SecondaryTrayWnd")return false;
        int cloaked;
        // If DWM cannot classify a window, keep the board behind it.
        return DwmGetWindowAttribute(window,14,out cloaked,4)!=0||cloaked==0;
    }
    bool CanRaiseAboveShell(){
        IntPtr cur=shellWindow;
        for(int i=0;i<512;i++){
            cur=GetWindow(cur,Prev);
            if(cur==IntPtr.Zero)return IsWindow(shellWindow);
            if(cur==Handle||VisibleApplication(cur))return false;
        }
        return false;
    }
    void MaintainDesktop(bool force){
        if(placing||IsPeek||App.Closing||!App.Running||App.SessionLocked||Handle==IntPtr.Zero||!IsVisible)return;
        if(!force&&IsFullscreenAppActive()&&IsWindowAbove(Handle,shellWindow))return;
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
        bool aboveShell=IsWindowAbove(Handle,shellWindow);
        if(before==Handle||(!force&&!changed&&aboveShell))return;
        placing=true;
        try{
            // A changed predecessor alone does not prove the shell is below
            // us. Try adjacent anchors without ever crossing an application.
            for(int attempt=0;attempt<6&&before!=IntPtr.Zero;attempt++){
                if(before==Handle||(Win.GetWindowLong(before,-20)&TopmostStyle)!=0)break;
                Win.SetWindowPos(Handle,before,0,0,0,0,PositionOnly);
                if(IsWindowAbove(Handle,shellWindow))return;
                if(VisibleApplication(before))break;
                before=GetWindow(before,Prev);
            }
            if(!IsWindowAbove(Handle,shellWindow)&&CanRaiseAboveShell())
                Win.SetWindowPos(Handle,IntPtr.Zero,0,0,0,0,PositionOnly);
        }finally{placing=false;}
    }
}
}
