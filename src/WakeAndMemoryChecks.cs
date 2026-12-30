#if VERIFY
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace DeskGrid {
partial class Hub {
    internal bool TestDisplayOff{get{return displayOff;}}
    internal void TestResume(){PowerChanged(null,new PowerModeChangedEventArgs(PowerModes.Resume));}
}
partial class Board {
    internal int TestWakeGeneration{get{return wakeGeneration;}}
    internal bool WakeReviewPending{get{return wakeReview!=null&&wakeReview.IsEnabled;}}
    internal void CheckUnchangedShell(IntPtr shell){
        // Reproduce the missed repair even when both cached neighbours match.
        shellWindow=shell;refreshShell=DateTime.UtcNow.AddSeconds(3);
        previousWindow=GetWindow(shellWindow,Prev);
        foreground=Win.GetForegroundWindow();
        MaintainDesktop(false);
    }
}
partial class GroupView {
    internal bool HoverFlagsClear{get{return !blocked&&!manualClose&&!deferredClose&&activeMenu==null&&(leave==null||!leave.IsEnabled);}}
    internal void InterruptHoverClose(){
        Expand(true);Fold();
        activeMenu=UI.Menu();blocked=deferredClose=true;
        Opacity=0;
    }
    internal void ShowTestMenu(ContextMenu menu){OpenMenu(menu);}
}
static partial class Verification {
    static void WakeAndMemoryChecks(Hub h){
        var d=h.Desk;
        long commit,working;
        Check(Win.TryReadProcessMemory(out commit,out working)&&commit>0&&working>0,"positive private commit and working set from process counters");
        var image=Frost.TestSurface(Win.Work);
        Check(image.IsFrozen&&!(image is RenderTargetBitmap)&&object.ReferenceEquals(image,Frost.TestSurface(Win.Work)),
            "wallpaper sampling reuses a compact frozen bitmap without a render target");
        WakeZOrder(d);
        var saved=h.S;
        long lastRoll=d.LastRoll;
        try{
            h.S=State.Initial(Win.Work);
            var first=h.S.Groups[0];first.Hover=true;
            h.Bind();d.Render();Drain(120);AwaitIcons(h.Icons);
            var v=d.Layer.Children.OfType<GroupView>().Single(x=>x.Group==first);
            Check(v.Height==Box.HeaderHeight&&v.CacheMode==null&&d.Layer.Children.OfType<GroupView>().Any(x=>!x.Group.Hover&&x.CacheMode==null),
                "idle hover title and ordinary pane have no bitmap cache");
            var area=d.Area;
            int revision=Frost.Revision,icons=h.Icons.CachedCount;
            h.SessionSwitched(null,new SessionSwitchEventArgs(SessionSwitchReason.SessionLock));Drain(75);
            Check(h.SessionLocked&&icons>0&&h.Icons.CachedCount==icons,"session lock retains the warm icon cache");
            d.CompositionFailed=true;
            v.InterruptHoverClose();
            Check(v.InTransition&&v.Clip!=null&&!v.HoverFlagsClear,"manual close interrupted with stale menu and clip");
            h.SessionSwitched(null,new SessionSwitchEventArgs((SessionSwitchReason)15));
            Check(!h.SessionLocked,"WTS_SESSION_DESKTOP_READY releases session lock");
            Drain(100);
            Check(d.Area==area&&revision==Frost.Revision&&v.IsLoaded&&v.HoverFlagsClear&&!v.InTransition&&!v.HandingOff&&
                !v.HoverOpen&&v.Height==Box.HeaderHeight&&v.Clip==null&&v.Opacity==1&&v.CacheMode==null&&!d.CompositionFailed&&d.WakeReviewPending,
                "desktop ready normalizes hover and compositor without a display or wallpaper change");
            v.HoverMenu(true);d.Maintain();
            Check(v.HoverFlagsClear,"routine maintenance unblocks a lost menu");
            v.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
            Check(v.HoverOpen&&v.InTransition,"first MouseEnter after recovery starts the opening animation");
            WakePowerSignals(h,v);
            AuxiliaryRenderTargets(h,v);
        }finally{
            d.StopWakeRecovery();
            d.LastRoll=lastRoll;
            h.S=saved;h.Bind();d.Render();Drain(90);
        }
    }
    static void WakeZOrder(Board d){
        Check(!Board.IsWindowAbove(IntPtr.Zero,d.Handle)&&!Board.IsWindowAbove(d.Handle,IntPtr.Zero)&&
            !Board.IsWindowAbove(d.Handle,d.Handle)&&!Board.IsWindowAbove(d.Handle,new IntPtr(-1)),
            "Z-order comparison rejects missing, identical and invalid window handles");
        var icons=Win.IconList();
        if(icons==IntPtr.Zero){report.Add("SKIP    Explorer unavailable for Z-order repair");return;}
        var shell=GetAncestor(icons,2);
        d.Lower();
        Check(Board.IsWindowAbove(d.Handle,shell)&&!Board.IsWindowAbove(shell,d.Handle),"board ranks above Explorer before simulated displacement");
        Window proxy=null,witness=null;
        try{
            Check(Win.SetWindowPos(d.Handle,new IntPtr(1),0,0,0,0,0x213),"Windows accepts HWND_BOTTOM for the isolated board");
            report.Add("HWND_BOTTOM   board "+ZRank(d.Handle)+"   shell "+ZRank(shell)+"   "+Win.Class(shell));
            d.CheckUnchangedShell(shell);
            int boardRank=ZRank(d.Handle);
            Check(boardRank>=0&&boardRank<ZRank(shell)&&Board.IsWindowAbove(d.Handle,shell),"non-forced maintenance repairs Z-order with unchanged neighbours");
            // Windows can pin Progman to the absolute bottom. Always exercise
            // a real crossover too, using two private non-topmost HWNDs.
            witness=new Window{Width=40,Height=40};HideTestWindow(witness);
            proxy=new Window{Width=40,Height=40};HideTestWindow(proxy);
            var app=new WindowInteropHelper(witness).Handle;
            var desktop=new WindowInteropHelper(proxy).Handle;
            Win.Bottom(app);Win.Bottom(desktop);Win.Bottom(d.Handle);
            Check(Board.IsWindowAbove(app,desktop)&&Board.IsWindowAbove(desktop,d.Handle)&&!Board.IsWindowAbove(d.Handle,desktop),
                "HWND_BOTTOM puts the verification board below a movable desktop surface");
            d.CheckUnchangedShell(desktop);
            Check(ZRank(app)<ZRank(d.Handle)&&ZRank(d.Handle)<ZRank(desktop)&&Board.IsWindowAbove(d.Handle,desktop),
                "non-forced poll repairs actual displacement below a shell neighbour without overtaking an application");
        }finally{
            if(proxy!=null)proxy.Close();
            if(witness!=null)witness.Close();
            d.Lower();
        }
    }
    static void WakePowerSignals(Hub h,GroupView v){
        var d=h.Desk;
        bool handled=false;
        int generation=d.TestWakeGeneration;
        h.TestResume();
        h.Handle(IntPtr.Zero,0x218,new IntPtr(0x12),IntPtr.Zero,ref handled);
        h.Handle(IntPtr.Zero,0x218,new IntPtr(7),IntPtr.Zero,ref handled);
        Check(d.TestWakeGeneration==generation+3,"system resume and both WM_POWERBROADCAST resume codes schedule recovery");
        var console=new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
        var session=new Guid("02731015-4510-4526-99e6-e5a17ebd1aea");
        var data=Marshal.AllocHGlobal(24);
        try{
            Action<Guid,int,int> send=delegate(Guid id,int bytes,int state){
                Marshal.StructureToPtr(id,data,false);Marshal.WriteInt32(data,16,bytes);Marshal.WriteInt32(data,20,state);
                h.Handle(IntPtr.Zero,0x218,new IntPtr(0x8013),data,ref handled);
            };
            generation=d.TestWakeGeneration;
            h.Handle(IntPtr.Zero,0x218,new IntPtr(0x8013),IntPtr.Zero,ref handled);
            send(console,0,0);send(Guid.Empty,4,0);send(session,4,2);
            Check(!h.TestDisplayOff&&d.TestWakeGeneration==generation,"null, empty, unrelated and already-lit dim notifications are ignored");
            send(console,4,0);send(session,4,0);Drain(65);
            Check(h.TestDisplayOff&&!d.WakeReviewPending,"screen off cancels the previous recovery review");
            generation=d.TestWakeGeneration;
            send(session,4,2);
            Check(!h.TestDisplayOff&&d.TestWakeGeneration==generation+1,"dim after off recovers the session display");
            send(session,4,0);send(console,4,1);
            d.CompositionFailed=true;
            Drain(100);
            Check(!h.TestDisplayOff&&!d.CompositionFailed&&d.WakeReviewPending,"rapid off and on delivers immediate recovery before the delayed review");
            d.CompositionFailed=true;v.HoverMenu(true);
            Drain(1350);
            Check(!d.CompositionFailed&&v.HoverFlagsClear&&!d.WakeReviewPending,"one-shot wake review repairs a late compositor and menu failure");
        }finally{Marshal.FreeHGlobal(data);}
    }
    static bool SoftwareTarget(Visual visual){
        var source=PresentationSource.FromVisual(visual) as HwndSource;
        return source!=null&&source.CompositionTarget!=null&&source.CompositionTarget.RenderMode==RenderMode.SoftwareOnly;
    }
    static void AuxiliaryRenderTargets(Hub h,GroupView v){
        var board=HwndSource.FromHwnd(h.Desk.Handle);
        UI.UseSoftwareRender(board);UI.UseSoftwareRender(v);
        Check(Program.SoftwareOnly||board.CompositionTarget.RenderMode==RenderMode.Default,"board always opts out of auxiliary software rendering");
        var center=new Center(h,1);
        h.Settings=center;
        var menu=UI.Menu();menu.Opacity=0;menu.Placement=PlacementMode.Bottom;menu.PlacementTarget=center;
        var parent=UI.Item(menu,"Parent");
        var child=UI.Item(parent,"Child");
        var tip=new ToolTip{Content="Test",Opacity=0,PlacementTarget=v,Placement=PlacementMode.Bottom};
        try{
            HideTestWindow(center);Drain(75);
            Check(SoftwareTarget(center)&&!h.CanTrim(),"settings uses an isolated software target and blocks idle trim");
            var choice=Descend<ComboBox>(center).First();
            var dropdown=choice.Template.FindName("PART_Popup",choice) as Popup;
            if(dropdown!=null&&dropdown.Child!=null)dropdown.Child.Opacity=0;
            choice.IsDropDownOpen=true;Drain(60);
            Check(dropdown!=null&&dropdown.IsOpen&&SoftwareTarget(dropdown.Child),"ComboBox drop-down uses a software popup target");
            choice.IsDropDownOpen=false;Drain(45);
            tip.IsOpen=true;Drain(45);
            Check(SoftwareTarget(tip)&&UI.OpenMenuCount==0,"ToolTip uses a software popup without counting as a menu");
            tip.IsOpen=false;
            v.ShowTestMenu(menu);Drain(60);v.CheckHoverHealth();
            Check(v.MenuOpen&&SoftwareTarget(menu)&&UI.OpenMenuCount==1,"open context menu survives maintenance and uses one isolated target");
            var submenu=parent.Template.FindName("PART_Popup",parent) as Popup;
            if(submenu!=null&&submenu.Child!=null)submenu.Child.Opacity=0;
            parent.IsSubmenuOpen=true;Drain(60);
            Check(parent.IsSubmenuOpen&&SoftwareTarget(child)&&UI.OpenMenuCount==1,"submenu uses its own software target without double counting");
            Check(Program.SoftwareOnly||board.CompositionTarget.RenderMode==RenderMode.Default,"auxiliary windows leave the board render mode unchanged");
        }finally{
            parent.IsSubmenuOpen=false;menu.IsOpen=false;tip.IsOpen=false;
            center.Close();Drain(240);
        }
        Check(UI.OpenMenuCount==0&&!v.MenuOpen&&v.HoverFlagsClear&&h.Settings==null,"closed menus and settings release all interaction guards");
    }
}
}
#endif
