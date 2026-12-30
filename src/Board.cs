using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media.Animation;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

namespace DeskGrid {
partial class Board:Window {
    internal long LastRoll;
    internal volatile int PositionEvents,ResizeEvents,PaintEvents;
    internal volatile int SurfaceMiB;
    internal bool SoftwareSurface;
    internal bool UsingSoftware{
        get{return SoftwareSurface||Program.SoftwareOnly||RenderOptions.ProcessRenderMode==RenderMode.SoftwareOnly;}
    }
    internal Hub App;
    public State S{get{return App.S;}}
    public bool IsPeek,Hidden,Drawing,Revealed;
    bool moving;
    public bool Moving{
        get{return moving;}
        set{
            if(moving==value)return;
            moving=value;
            foreach(var view in Layer.Children.OfType<GroupView>()){
                view.UpdateHeader();
                if(!moving)view.ResumeHoverClose();
            }
        }
    }
    public Dictionary<string,string> Folders=new Dictionary<string,string>(),Queries=new Dictionary<string,string>();
    public Dictionary<string,Stack<string>> Back=new Dictionary<string,Stack<string>>(),Forward=new Dictionary<string,Stack<string>>();
    public Dictionary<string,double> Offsets=new Dictionary<string,double>();
    public Canvas Layer=new Canvas();
    Grid root=new Grid();
    Border hint=new Border(),outline;
    DispatcherTimer clear;
    public IntPtr Handle;
    public Rect Bounds;
    internal DesktopArea Area;
    DateTime nextCheck;
    bool geometryPending;
    int pendingDpi;
    [StructLayout(LayoutKind.Sequential)] struct WinPos {
        public IntPtr Handle,After;
        public int X,Y,CX,CY;
        public uint Flags;
    }
    Point? down;
    bool swiping,lasso;
    public string RevealOne;
    public HashSet<Box> Chosen=new HashSet<Box>();
    Dictionary<Box,Point> origins=new Dictionary<Box,Point>();
    public bool Mask{get{return S.Private&&!Revealed;}}
    public bool Covered(Box b){return (S.Private||b.Private)&&!(S.RevealMode==0&&Revealed)&&!(S.RevealMode==1&&RevealOne==b.Id);}
    public void Mark(Box b){
        if(b.Locked||S.Lock)return;
        if(!Chosen.Remove(b))Chosen.Add(b);ShowSelection();
    }
    public void ShowSelection(){
        foreach(var v in Layer.Children.OfType<GroupView>())v.Marked(Chosen.Contains(v.Group));
    }
    public void SelectArea(Rect area){
        if(S.Lock)return;
        if((Keyboard.Modifiers&ModifierKeys.Control)==0)Chosen.Clear();
        foreach(var v in Layer.Children.OfType<GroupView>().Where(x=>!x.Group.Locked&&area.IntersectsWith(x.OnScreen)))Chosen.Add(v.Group);
        ShowSelection();if(Chosen.Count>1)Banner("已选中 "+Chosen.Count+" 个分组  ·  拖动任意标题栏一起移动");
    }
    public void ResetNavigation(){
        bool dirty=false;
        foreach(var b in S.Groups.Where(q=>q.ResetFolder))foreach(var t in b.Tabs){
            dirty|=Folders.Remove(t.Id);Back.Remove(t.Id);Forward.Remove(t.Id);
        }
        if(dirty){App.Watch();UI.Later(Render);}
    }
    public Board(Hub app){
        App=app;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;
        AllowsTransparency=true;Background=Brushes.Transparent;ShowActivated=false;FontFamily=UI.Font;FontSize=13;
        UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        WindowStartupLocation=WindowStartupLocation.Manual;
        root.Children.Add(Layer);Content=root;
        hint.Background=UI.Paint("#12213B",.96);hint.CornerRadius=new CornerRadius(12);hint.Padding=new Thickness(20,12,20,12);
        hint.IsHitTestVisible=false;hint.Visibility=Visibility.Collapsed;
        hint.VerticalAlignment=VerticalAlignment.Top;hint.HorizontalAlignment=HorizontalAlignment.Center;
        hint.Margin=new Thickness(0,28,0,0);root.Children.Add(hint);
        clear=UI.Timer(1700,delegate{hint.Visibility=Visibility.Collapsed;clear.Stop();});
        SourceInitialized+=delegate{
            Handle=new WindowInteropHelper(this).Handle;
            Win.SetWindowLong(Handle,-20,(Win.GetWindowLong(Handle,-20)|0x80)&~0x40000);
            var src=HwndSource.FromHwnd(Handle);src.AddHook(Messages);
            Area.Apply(Handle);
        };
        InitSurface();
        Closed+=delegate{
            StopWakeRecovery();
            if(repaint!=null)repaint.Stop();
            foreach(var view in Layer.Children.OfType<GroupView>())view.Retire();
            Compositor.Dispose();
        };
        Activated+=delegate{if(!IsPeek)UI.Later(Lower);};
        ContentRendered+=delegate{
            if(!IsVisible)return;
            Area.Apply(Handle);
            if(S.Visible.Any(b=>b.Hover||S.AllHover))UI.Later(delegate{
                if(IsVisible&&!App.Closing&&Layer.Children.OfType<GroupView>().Any(v=>v.NeedsNativePreview))
                    Compositor.Warm(Handle);
            });
        };
        Layer.LostMouseCapture+=delegate(object sender,MouseEventArgs e){
            if(e.OriginalSource==Layer&&down.HasValue&&!Layer.IsMouseCaptured)EndDraw();
        };
        Closing+=delegate(object o,System.ComponentModel.CancelEventArgs e){
            if(!App.Closing&&!Program.Test){e.Cancel=true;UI.Later(delegate{App.Pause();App.Show(0);});}
        };
        Deactivated+=delegate{
            if(!App.Running||App.Closing)return;
            CancelPointer();
            if(Revealed||RevealOne!=null){Revealed=false;RevealOne=null;UI.Later(Render);}
            if(!Moving)ResetNavigation();
            if(IsPeek&&!Moving)UI.Later(delegate{if(!IsActive&&!Moving&&IsPeek)Peek(false);});
        };
        PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Key==Key.Escape&&Layer.Children.OfType<GroupView>().Any(v=>v.CancelBand())){e.Handled=true;return;}
            if(Sizing!=null){
                if(e.Key==Key.Escape){Sizing.CancelResize();e.Handled=true;return;}
                if(e.Key==Key.LeftAlt||e.Key==Key.RightAlt||e.SystemKey==Key.LeftAlt||e.SystemKey==Key.RightAlt){Sizing.ChangeBypass(true);e.Handled=true;return;}
            }
            if(DraggingGroups&&(e.Key==Key.LeftAlt||e.Key==Key.RightAlt||e.SystemKey==Key.LeftAlt||e.SystemKey==Key.RightAlt)){MovingBy(lastDelta,true);e.Handled=true;return;}
            if(e.Key==Key.Escape&&DraggingGroups){CancelPointer();e.Handled=true;return;}
            if(e.Key==Key.Escape&&(Drawing||IsPeek)){Peek(false);e.Handled=true;}
            if(e.Key==Key.Escape){CancelPointer();Chosen.Clear();ShowSelection();}
            if(e.Key==Key.F5){App.Scan();e.Handled=true;}
            if(IsKeyboardFocused&&e.Key==Key.V&&Keyboard.Modifiers==ModifierKeys.Control&&!Drawing){
                if(!e.IsRepeat)UI.Try(()=>Recycle.Paste(this,null,null));
                e.Handled=true;
            }
        };
        PreviewKeyUp+=delegate(object sender,KeyEventArgs e){
            if(Sizing!=null&&(e.Key==Key.LeftAlt||e.Key==Key.RightAlt||e.SystemKey==Key.LeftAlt||e.SystemKey==Key.RightAlt)){Sizing.ChangeBypass(false);e.Handled=true;return;}
            if(DraggingGroups&&(e.Key==Key.LeftAlt||e.Key==Key.RightAlt||e.SystemKey==Key.LeftAlt||e.SystemKey==Key.RightAlt)){MovingBy(lastDelta,false);e.Handled=true;}
        };
        Layer.MouseDown+=MouseStart;Layer.MouseMove+=MouseTrack;Layer.MouseUp+=MouseEnd;
        Layer.MouseWheel+=delegate(object o,MouseWheelEventArgs e){
            if(e.OriginalSource==Layer&&S.Pages.Count>1){App.Switch(e.Delta>0?-1:1);e.Handled=true;}
        };
        Position();
    }
    [DllImport("user32.dll")] static extern bool ValidateRect(IntPtr hwnd,IntPtr rect);
    [DllImport("user32.dll")] static extern bool GetUpdateRect(IntPtr hwnd,out DesktopArea.Edges rect,bool erase);
    [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr hwnd,IntPtr rect,bool erase);
    [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr hwnd,ref DesktopArea.Edges rect,bool erase);
    DispatcherTimer repaint;
    int paintStart,paintCount,merged;
    DesktopArea.Edges mergedRect;
    bool hasMergedRect,mergeFull;
    internal static bool PaintBurst(int now,ref int start,ref int count){
        if(count==0||unchecked((uint)(now-start))>=60){start=now;count=0;}
        return ++count>=5;
    }
    // WM_PAINT storms can enqueue multiple full layered surfaces per frame.
    // Only defer redundant paints. Never throttle CompositionTarget.Rendering.
    bool MergePaint(IntPtr hwnd){
        bool burst=PaintBurst(Environment.TickCount,ref paintStart,ref paintCount);
        if(!burst&&(repaint==null||!repaint.IsEnabled))return false;
        DesktopArea.Edges dirty;
        bool valid=GetUpdateRect(hwnd,out dirty,false)&&dirty.R>dirty.L&&dirty.B>dirty.T;
        if(!ValidateRect(hwnd,IntPtr.Zero))return false;
        if(!valid)mergeFull=true;
        else if(!hasMergedRect){mergedRect=dirty;hasMergedRect=true;}
        else{
            mergedRect.L=Math.Min(mergedRect.L,dirty.L);
            mergedRect.T=Math.Min(mergedRect.T,dirty.T);
            mergedRect.R=Math.Max(mergedRect.R,dirty.R);
            mergedRect.B=Math.Max(mergedRect.B,dirty.B);
        }
        merged++;
        if(repaint==null){
            repaint=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(64)};
            repaint.Tick+=delegate{
                repaint.Stop();paintCount=0;
                int n=merged;merged=0;
                bool full=mergeFull,hasRect=hasMergedRect;
                var rect=mergedRect;
                hasMergedRect=mergeFull=false;mergedRect=new DesktopArea.Edges();
                if(!IsVisible||App.Closing||HwndSource.FromHwnd(Handle)==null)return;
                if(!full&&hasRect)InvalidateRect(Handle,ref rect,false);
                else InvalidateRect(Handle,IntPtr.Zero,false);
                Journal.RateWarn("paint.merge",5000,"Board","合并密集重绘 "+n+" 次");
            };
        }
        if(!repaint.IsEnabled)repaint.Start();
        return true;
    }
    internal void RecoverSurface(){
        if(repaint!=null)repaint.Stop();
        paintCount=0;merged=0;
        hasMergedRect=mergeFull=false;mergedRect=new DesktopArea.Edges();
        foreach(var view in Layer.Children.OfType<GroupView>().ToList())view.ResetSurface();
        Compositor.Dispose();
        Layer.InvalidateVisual();
        if(IsLoaded)UpdateLayout();
        GroupView.CompleteLiveFrame();
        if(Handle!=IntPtr.Zero)InvalidateRect(Handle,IntPtr.Zero,false);
        Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate{
            if(!IsVisible||App.Closing||Moving||Mouse.Captured!=null)return;
            Mouse.Synchronize();
            foreach(var view in Layer.Children.OfType<GroupView>().ToList())view.RecoverHover();
        }));
    }
    internal IntPtr Messages(IntPtr w,int msg,IntPtr wp,IntPtr lp,ref bool handled){
        if(msg==0x47)PositionEvents++;
        else if(msg==5)ResizeEvents++;
        else if(msg==15){
            PaintEvents++;
            if(w==Handle&&w!=IntPtr.Zero&&MergePaint(w)){handled=true;return IntPtr.Zero;}
        }
        // Normal desktop use must never raise the board above application windows.
        if(msg==0x0046&&!IsPeek&&!placing&&lp!=IntPtr.Zero){
            var pos=(WinPos)Marshal.PtrToStructure(lp,typeof(WinPos));
            // Allow HWND_NOTOPMOST and HWND_BOTTOM, including the fallback while
            // the shell is rebuilding its desktop after a display change.
            if((pos.Flags&4)==0&&pos.After!=new IntPtr(-2)&&pos.After!=new IntPtr(1)){
                pos.Flags|=4;Marshal.StructureToPtr(pos,lp,false);
            }
        }
        if(msg==0x0084&&Area!=null){
            long xy=lp.ToInt64();
            if(!Area.ContainsPixel((short)(xy&65535),(short)((xy>>16)&65535))){handled=true;return new IntPtr(-1);}
        }
        // WM_SETTINGCHANGE also covers unrelated preferences. Never tear down a
        // live drag or hover for e.g. a keyboard or sound setting notification.
        if(msg==0x7e||msg==0x02e0||msg==0x1a&&(wp.ToInt64()==0x2f||wp.ToInt64()==0x14||wp.ToInt64()==0x43)){
            Journal.Rate("board.msg."+msg,3000,"Board","窗口消息 0x"+msg.ToString("X")+" wParam=0x"+wp.ToInt64().ToString("X")+"，安排重新定位");
            SchedulePosition(msg==0x02e0?(int)(wp.ToInt64()&0xffff):0,msg==0x7e);
        }
        if(msg==0x112&&(wp.ToInt64()&0xfff0)==0xf020&&!IsPeek){handled=true;UI.Later(Lower);}
        return IntPtr.Zero;
    }
    int wakeGeneration;
    DispatcherTimer wakeReview;
    internal void StopWakeRecovery(){
        Interlocked.Increment(ref wakeGeneration);
        if(wakeReview!=null)wakeReview.Stop();
    }
    internal void OnDisplayOff(){
        StopWakeRecovery();
        App.ScheduleIdleTrim(true);
    }
    internal void ScheduleWakeRecovery(string reason){
        int generation=Interlocked.Increment(ref wakeGeneration);
        UI.Later(delegate{
            if(App.Closing||generation!=Volatile.Read(ref wakeGeneration))return;
            if(wakeReview!=null)wakeReview.Stop();
            // Explorer and DWM can recreate their windows after the first
            // usable display geometry has already been reported.
            wakeReview=UI.Timer(1200,delegate{
                wakeReview.Stop();
                if(generation==Volatile.Read(ref wakeGeneration))RecoverAfterWake(reason,true);
            });
            wakeReview.Start();
            RecoverAfterWake(reason,false);
        });
    }
    static bool TryReadArea(out DesktopArea area){
        // WM_DISPLAYCHANGE or the maintenance tick may beat the wake pass
        // to a monitor whose work area is not ready yet.
        try{area=DesktopArea.Read();}
        catch(InvalidOperationException ex){
            area=null;Journal.RateWarn("area.pending",5000,"Board","等待显示器工作区："+ex.Message);return false;
        }
        return area.Extent.Width>0&&area.Extent.Height>0;
    }
    void RecoverAfterWake(string reason,bool review){
        if(App.Closing||App.SessionLocked)return;
        Journal.Info("Board",(review?"唤醒复核：":"唤醒恢复：")+reason);
        Win.RefreshScale();
        DesktopArea area;
        if(!TryReadArea(out area))return;
        if(Area==null||area.Signature!=Area.Signature){
            Position(area);
            if(App.Running)Render();
            if(App.Settings!=null)App.Settings.Rebuild();
        }else{
            DesktopArea.Edges rect;
            if(Handle!=IntPtr.Zero&&DesktopArea.GetWindowRect(Handle,out rect)&&rect.Rect!=Area.Extent)Area.Apply(Handle);
            int revision=Frost.Revision;
            Frost.Recheck();
            if(revision!=Frost.Revision)
                foreach(var pane in Layer.Children.OfType<GroupView>())pane.UpdateMaterial();
        }
        if(!App.Running||!IsVisible)return;
        CancelPointer();
        if(Drawing)Peek(false);
        CompositionFailed=false;
        var views=Layer.Children.OfType<GroupView>().ToList();
        if(!views.Any(v=>v.InTransition||v.HandingOff))Compositor.Dispose();
        foreach(var view in views)view.NormalizeAfterWake();
        shellWindow=IntPtr.Zero;refreshShell=DateTime.MinValue;
        Lower();
        if(Handle!=IntPtr.Zero)InvalidateRect(Handle,IntPtr.Zero,false);
        Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate{
            if(App.Closing||App.SessionLocked||!App.Running||!IsVisible)return;
            Mouse.Synchronize();
            ReconcileHover();
        }));
    }
    bool forcePosition;
    internal void SchedulePosition(int dpi=0,bool checkDisplay=false){
        // Coalescing must never swallow an explicit wallpaper/DPI reset.
        forcePosition|=!checkDisplay;
        if(dpi>0)pendingDpi=dpi;
        if(geometryPending)return;
        geometryPending=true;
        UI.Later(delegate{
            geometryPending=false;
            if(App.Closing)return;
            Journal.Count("Board.Reposition");
            Win.RefreshScale(pendingDpi);pendingDpi=0;
            DesktopArea area;
            if(!TryReadArea(out area))return;
            bool checkOnly=!forcePosition;forcePosition=false;
            if(checkOnly&&Area!=null&&Area.Signature==area.Signature){
                // Explorer broadcasts display changes during logon even when
                // bounds and DPI stay fixed. Reuse decoded wallpaper by stamp.
                int revision=Frost.Revision;
                Frost.Recheck();
                if(revision==Frost.Revision){Area.Apply(Handle);return;}
            }else Material.Reset();
            Position(area);
            if(App.Running)Render();
            if(App.Settings!=null)App.Settings.Rebuild();
        });
    }
    public void Position(){Position(DesktopArea.Read());}
    void Position(DesktopArea area){
        if(DraggingGroups||Sizing!=null)CancelPointer();
        if(Area==null||Area.Signature!=area.Signature)
            Journal.Info("Board","桌面区域 "+(Area==null?"(初始)":Area.Signature)+" → "+area.Signature+"  窗口像素 "+area.Extent.Width+"x"+area.Extent.Height);
        SurfaceMiB=(int)(((long)area.Extent.Width*area.Extent.Height*4+524288)>>20);
        Area=area;Bounds=DesktopArea.Logical(Area.Extent);
        root.Clip=Area.Clip();
        Left=Bounds.Left;Top=Bounds.Top;Width=Bounds.Width;Height=Bounds.Height;
        if(S.FitDisplay(area))App.Save();
        Area.Apply(Handle);
    }
    void CancelPointer(){
        if(Sizing!=null)Sizing.CancelResize();
        AbortMove();
        if(down.HasValue||Layer.IsMouseCaptured)EndDraw();
        if(IsMouseCaptureWithin&&Mouse.Captured!=null)Mouse.Capture(null);
        Moving=false;
    }
    public Point Absolute(Point local){return new Point(local.X+Bounds.X,local.Y+Bounds.Y);}
    public void Place(GroupView v,Box b){Canvas.SetLeft(v,b.X-Bounds.X);Canvas.SetTop(v,v.ScreenTop-Bounds.Y);}
    public void Lower(){MaintainDesktop(true);}
    bool PointerStale(){
        return (IsMouseCaptureWithin||Moving||down.HasValue)&&Mouse.LeftButton==MouseButtonState.Released&&
            Mouse.RightButton==MouseButtonState.Released&&Mouse.MiddleButton==MouseButtonState.Released;
    }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint processId);
    internal GroupView HoverTarget(Point local){
        var hit=Layer.InputHitTest(local) as Visual;
        while(hit!=null&&hit!=Layer){
            var pane=hit as GroupView;
            if(pane!=null)return pane;
            hit=VisualTreeHelper.GetParent(hit) as Visual;
        }
        return null;
    }
    internal GroupView CurrentHoverTarget(){
        GroupView target;
        TryCurrentHoverTarget(out target);
        return target;
    }
    internal bool TryCurrentHoverTarget(out GroupView target){
        target=null;
        var cursor=System.Windows.Forms.Cursor.Position;
        var hit=WindowFromPoint(cursor);
        if(hit==IntPtr.Zero||Handle==IntPtr.Zero)return false;
        var rootWindow=GetAncestor(hit,RootWindow);
        if(hit!=Handle&&rootWindow!=Handle){
            uint pid;
            GetWindowThreadProcessId(hit,out pid);
            if(pid!=Win.CurrentProcessId||UI.OpenMenuCount!=0)return true;
            var source=HwndSource.FromHwnd(rootWindow)??HwndSource.FromHwnd(hit);
            if(source==null||!source.CheckAccess()||source.RootVisual==null)return true;
            // ToolTip uses its own WPF PopupRoot. Never see through a
            // settings window, dialog or a popup owned by either one.
            var window=source.RootVisual as Window;
            if(window!=null&&window.IsVisible)return true;
            var owner=GetWindow(rootWindow,4); // GW_OWNER
            if(owner!=IntPtr.Zero&&owner!=Handle&&Win.IsWindowVisible(owner))return true;
        }
        target=HoverTarget(Layer.PointFromScreen(new Point(cursor.X,cursor.Y)));
        return true;
    }
    void ReconcileHover(){
        // A layered surface reset can lose mouse enter/leave. Check the actual
        // receiving HWND before hit testing, so covered groups stay closed.
        if(!IsVisible||Hidden||Drawing||Mouse.Captured!=null||
           System.Windows.Forms.Control.MouseButtons!=System.Windows.Forms.MouseButtons.None)return;
        GroupView target;
        if(!TryCurrentHoverTarget(out target))return;
        foreach(var pane in Layer.Children.OfType<GroupView>().ToList())
            pane.RecoverHover(pane==target);
    }
    public void Maintain(){
        if(Handle==IntPtr.Zero)return;
        // A normal-priority maintenance tick can precede a queued mouse-up.
        // Give the input handler a chance to commit before recovering a stale capture.
        if(PointerStale())UI.Later(delegate{if(PointerStale())CancelPointer();});
        MaintainResidency();
        if(Moving)return;
        foreach(var pane in Layer.Children.OfType<GroupView>())pane.CheckHoverHealth();
        ReconcileHover();
        if(DateTime.UtcNow>=nextCheck){
            nextCheck=DateTime.UtcNow.AddSeconds(2);
            if(!IsFullscreenAppActive()){
                Win.RefreshScale();
                DesktopArea updated;
                if(!TryReadArea(out updated))return;
                if(updated.Signature!=Area.Signature){
                    Journal.Rate("board.signature",5000,"Board","巡检发现工作区变化 "+Area.Signature+" → "+updated.Signature);
                    SchedulePosition();
                }
                else{
                    DesktopArea.Edges rect;
                    if(!Win.IsIconic(Handle)&&DesktopArea.GetWindowRect(Handle,out rect)&&rect.Rect!=Area.Extent)Area.Apply(Handle);
                }
            }
        }
        if(IsPeek)return;
        if(Revealed&&!IsActive){Revealed=false;Render();}
        if(RevealOne!=null&&!Layer.Children.OfType<GroupView>().Any(v=>v.Group.Id==RevealOne&&v.IsMouseOver)){RevealOne=null;Render();}
    }
    public void Banner(string text){
        hint.Child=UI.Text(text,14,UI.White,true);hint.Visibility=Visibility.Visible;clear.Again();
    }
    public void Render(){
        if(App.Closing)return;
        Journal.Count("Board.Render");
        if(DraggingGroups||Sizing!=null)CancelPointer();
        Chosen.RemoveWhere(b=>!S.Visible.Contains(b)||b.Locked||S.Lock);
        Layer.Background=IsPeek?UI.Paint("#08132C",.58):!App.ReadingInitial&&App.Status==""?UI.Paint("#000000",.005):Brushes.Transparent;
        var visibleBoxes=S.Visible.Where(b=>!Drawing&&(!Hidden||b.Keep||IsPeek)).ToList();
        var ids=new HashSet<string>(visibleBoxes.Select(b=>b.Id));
        var existing=new Dictionary<string,GroupView>();
        foreach(var view in Layer.Children.OfType<GroupView>().ToList()){
            if(ids.Contains(view.Group.Id))existing.Add(view.Group.Id,view);
            else{view.Retire();Layer.Children.Remove(view);}
        }
        if(Drawing)return;
        // Keep group order (including the last dragged group) without clearing
        // the canvas or discarding non-group overlays.
        int index=0;
        foreach(var b in visibleBoxes){
            b.Fit(Area.Closest(new Point(b.X+b.W*.5,b.Y+20)),S.AllHover);
            GroupView v;
            if(!existing.TryGetValue(b.Id,out v)||!v.Matches(b)){
                if(v!=null){v.Retire();Layer.Children.Remove(v);}
                var previous=v;v=new GroupView(this,b);v.ContinueVisit(previous);
            }else{
                if(v.Portal)v.UpdateMaterial();
                else v.Refresh();
            }
            v.Marked(Chosen.Contains(b));Place(v,b);
            if(index>=Layer.Children.Count||Layer.Children[index]!=v){
                if(v.Parent==Layer)Layer.Children.Remove(v);
                Layer.Children.Insert(index,v);
            }
            index++;
        }
        if(!S.Visible.Any()&&!Hidden)Banner("空白桌面  ·  右键拖动绘制分组");
    }
    public void Refresh(){foreach(GroupView g in Layer.Children.OfType<GroupView>().ToList())g.Refresh();}
    internal string DiagnosticState(){
        var views=Layer.Children.OfType<GroupView>().ToList();
        var source=Handle==IntPtr.Zero?null:HwndSource.FromHwnd(Handle);
        var sb=new System.Text.StringBuilder();
        sb.Append("桌面窗口 ").Append(Area==null?"?":Area.Extent.Width+"x"+Area.Extent.Height).Append("px 可见=").Append(IsVisible)
          .Append(" 软件表面=").Append(SoftwareSurface).Append(" 目标渲染=").Append(source==null||source.CompositionTarget==null?"无":source.CompositionTarget.RenderMode.ToString())
          .Append(" 快速查看=").Append(IsPeek).Append(" 拖动=").Append(Moving).Append(" 调整尺寸=").Append(Sizing!=null)
          .Append(" 捕获=").Append(Mouse.Captured==null?"无":Mouse.Captured.GetType().Name)
          .Append(" 层元素=").Append(Layer.Children.Count).Append(" 分组视图=").Append(views.Count);
        foreach(var v in views)sb.Append("\n    ").Append(v.DiagnosticState());
        return sb.ToString();
    }
    public void Toggle(){
        if(IsPeek)Peek(false);Hidden=!Hidden;Render();
        if(Hidden)Banner("分组已隐藏  ·  "+(S.Hotkeys&&S.Shortcuts[1]!=0?App.KeyName(1):"托盘菜单")+" 恢复");
    }
    public void Peek(bool on){
        if(on&&App.WaitingForIcons)return;
        EndDraw();Drawing=false;
        IsPeek=on;Topmost=on;
        if(on){if(!IsVisible)Show();if(!Program.Test){Activate();Focus();}}
        else {Revealed=false;RevealOne=null;Lower();}
        if(IsVisible)Area.Apply(Handle);
        Render();
        if(on)Banner("快速查看  ·  "+(Mask?"点击分组以查看":"Esc 返回桌面"));
    }
    public void Draw(){
        if(!App.Running)return;
        Peek(true);Drawing=true;Render();Cursor=Cursors.Cross;
        Banner("拖出一个矩形创建分组  ·  Esc 取消");clear.Stop();
    }
    void EndDraw(){
        if(outline!=null){Layer.Children.Remove(outline);outline=null;}
        down=null;
        if(Layer.IsMouseCaptured)Layer.ReleaseMouseCapture();
        Cursor=null;swiping=false;lasso=false;hint.Visibility=Visibility.Collapsed;
    }
    void MouseStart(object sender,MouseButtonEventArgs e){
        if(e.OriginalSource!=Layer)return;
        if(!Drawing&&e.ChangedButton==MouseButton.Left&&e.ClickCount==2&&S.Quick){Toggle();e.Handled=true;return;}
        if(IsPeek&&!Drawing&&e.ChangedButton==MouseButton.Left){Peek(false);return;}
        lasso=!Drawing&&e.ChangedButton==MouseButton.Left;
        if(lasso){Focus();foreach(var g in Layer.Children.OfType<GroupView>())g.ClearSelection();
            if((Keyboard.Modifiers&ModifierKeys.Control)==0){Chosen.Clear();ShowSelection();}
        }
        swiping=e.ChangedButton==MouseButton.Middle;
        if(!Drawing&&!swiping&&!lasso&&e.ChangedButton!=MouseButton.Right)return;
        desktopShift=!Drawing&&e.ChangedButton==MouseButton.Right&&ShellMenu.Shift;
        down=e.GetPosition(Layer);Layer.CaptureMouse();e.Handled=true;
    }
    void MouseTrack(object sender,MouseEventArgs e){
        if(!down.HasValue||swiping||desktopShift)return;
        Rect a=new Rect(down.Value,e.GetPosition(Layer));
        if(outline==null){
            outline=new Border{BorderBrush=Brushes.White,BorderThickness=new Thickness(1.5),Background=UI.Paint("#788AFF",.36),CornerRadius=new CornerRadius(10),IsHitTestVisible=false};
            Panel.SetZIndex(outline,9000);Layer.Children.Add(outline);
        }
        Canvas.SetLeft(outline,a.X);Canvas.SetTop(outline,a.Y);outline.Width=a.Width;outline.Height=a.Height;
    }
    void MouseEnd(object sender,MouseButtonEventArgs e){
        if(!down.HasValue)return;
        var from=down.Value;var to=e.GetPosition(Layer);bool swipe=swiping,select=lasso;
        var rect=new Rect(Absolute(from),Absolute(to));EndDraw();e.Handled=true;
        if(select){if(rect.Width>5&&rect.Height>5)SelectArea(rect);return;}
        if(swipe){if(Math.Abs(to.X-from.X)>60)App.Switch(to.X<from.X?1:-1);return;}
        if(!Drawing&&e.ChangedButton==MouseButton.Right&&ShellMenu.Requested(desktopShift,ShellMenu.Shift)){
            NativeDesktop();return;
        }
        if(rect.Width>75&&rect.Height>60){
            if(Drawing)Peek(false);App.Create(false,null,rect);
        }else if(!Drawing&&!IsPeek)DesktopMenu(Absolute(from));
    }
    public void DesktopMenu(Point at){BuildDesktopMenu(at).IsOpen=true;}
    internal ContextMenu BuildDesktopMenu(Point at){
        ContextMenu m=UI.Menu();
        NewItems.Add(m,this,null,null);
        Win.SystemMenu(m,this,null);
        Recycle.AddPaste(m,this,null,null);
        UI.Sep(m);
        UI.Item(m,"新建分组",()=>App.Create(false,null,new Rect(at,new Size(420,300))),null,"\uE710");
        UI.Item(m,"新建文件夹入口",()=>App.Create(true,null,new Rect(at,new Size(430,340))),null,"\uE8B7");
        UI.Item(m,"打开桌面文件夹",()=>Win.Open(App.Roots.First()));
        UI.Item(m,"打开回收站",()=>Process.Start("explorer.exe","shell:RecycleBinFolder"));
        UI.Sep(m);
        if(S.Pages.Count>1){
            var pages=UI.Item(m,"切换桌面页");
            foreach(Page p in S.Pages)UI.Item(pages,p.Name,delegate{
                if(S.Current==p.Id&&!Hidden)return;
                S.Current=p.Id;Hidden=false;App.Changed();
            },S.Current==p.Id);
            UI.Sep(pages);UI.Item(pages,"新建桌面页…",App.AddPage);
        }
        UI.Item(m,"查找项目",Find,null,"\uE721");
        UI.Item(m,"刷新",App.Scan,null,"\uE72C").InputGestureText="F5";
        UI.Item(m,Hidden?"显示分组":"隐藏分组",Toggle);
        UI.Item(m,"隐私模式",App.Privacy,S.Private);
        UI.Item(m,"锁定布局",delegate{S.Lock=!S.Lock;App.Changed();},S.Lock);
        UI.Sep(m);UI.Item(m,"桌格设置",()=>App.Show(0),null,"\uE713");
        return m;
    }
    public void Reveal(){if(S.RevealMode!=0){Banner(S.RevealMode==1?"悬停查看分组":"已设置为始终遮罩，请从设置关闭");return;}Activate();Revealed=true;Render();}
    internal Task<List<Tuple<string,string>>> FindPortals(CancellationToken cancel){
        // Snapshot labels and roots on the dispatcher. A portal may be an inactive tab.
        var folders=S.Groups.SelectMany(b=>b.Tabs).Where(t=>!string.IsNullOrWhiteSpace(t.Folder))
            .Select(t=>Tuple.Create(t.Folder,S.Label(t)+"  [文件夹入口]")).ToArray();
        return Task.Run(delegate{
            var found=new List<Tuple<string,string>>();
            foreach(var pair in folders){
                if(cancel.IsCancellationRequested)break;
                var dir=pair.Item1;
                if(dir.Length<3||dir[1]!=':'||dir[2]!='\\')continue;
                try{
#if VERIFY
                    Recycle.CheckFixture(dir);
#endif
                    if(new DriveInfo(Path.GetPathRoot(dir)).DriveType==DriveType.Network||!Directory.Exists(dir))continue;
                    foreach(var entry in Entry.Read(dir)){
                        if(cancel.IsCancellationRequested)break;
                        found.Add(Tuple.Create(entry.Path,pair.Item2));
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            }
            return found;
        });
    }
    public void Find(){
        if(IsPeek)Peek(false);
        var search=new TextBox{ToolTip="输入文件名、扩展名或分组名"};
        var results=new ListBox{Height=344,BorderBrush=UI.Paint(UI.Line),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var source=new List<Tuple<string,string>>();
        foreach(var t in S.Manual){
            List<Entry> entries;if(!App.Bins.TryGetValue(t.Id,out entries))continue;
            string label=S.Label(t);
            foreach(var e in entries)source.Add(Tuple.Create(e.Path,label));
        }
        var status=UI.Para("正在读取本地文件夹入口…");
        Func<string> selectedPath=()=>results.SelectedItem==null?null:(string)((ListBoxItem)results.SelectedItem).Tag;
        var locate=UI.Btn("打开所在位置",delegate{var path=selectedPath();if(path!=null)Win.Locate(path);});
        locate.IsEnabled=false;
        results.SelectionChanged+=delegate{locate.IsEnabled=results.SelectedItem!=null;};
        Action fill=delegate{
            string keep=selectedPath(),query=search.Text.Trim();
            results.Items.Clear();
            foreach(var pair in source.Where(x=>(Path.GetFileName(x.Item1)+" "+x.Item2).IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0).Take(300)){
                var row=new ListBoxItem{Content=UI.Dock(null,UI.Text(Path.GetFileName(pair.Item1)),UI.Text(pair.Item2,11,UI.Muted)).Margin(8,6,8,6),
                    Tag=pair.Item1,ToolTip=pair.Item1};
                row.PreviewMouseRightButtonDown+=delegate{row.IsSelected=true;};
                row.MouseDoubleClick+=delegate(object sender,MouseButtonEventArgs e){if(e.ChangedButton==MouseButton.Left)Window.GetWindow(results).DialogResult=true;};
                results.Items.Add(row);
                if(pair.Item1==keep)row.IsSelected=true;
            }
            if(results.SelectedItem==null&&results.Items.Count!=0)results.SelectedIndex=0;
        };
        var actions=UI.Menu();
        UI.Item(actions,"打开",delegate{if(selectedPath()!=null)Window.GetWindow(results).DialogResult=true;});
        UI.Item(actions,"打开所在位置",delegate{if(selectedPath()!=null)Win.Locate(selectedPath());});
        UI.Item(actions,"复制路径",delegate{if(selectedPath()!=null)UI.Clip(selectedPath());});
        results.ContextMenu=actions;
        search.TextChanged+=delegate{fill();};search.Loaded+=delegate{search.Focus();};
        search.PreviewKeyDown+=delegate(object o,KeyEventArgs e){if(e.Key==Key.Down){results.Focus();e.Handled=true;}};
        fill();
        var stop=new CancellationTokenSource();
        var cancel=stop.Token;
        FindPortals(cancel).ContinueWith(task=>UI.Later(delegate{
            if(cancel.IsCancellationRequested)return;
            if(task.Status==TaskStatus.RanToCompletion)source.AddRange(task.Result);
            status.Text="按名称或分组筛选，最多显示 300 项。";fill();
        }));
        try{
            if(UI.Dialog("搜索桌面、固定项目和文件夹入口",UI.Stack(search,UI.Dock(null,status,locate).Margin(0,6,0,6),results),
                ()=>selectedPath()!=null,null,660,"打开")&&selectedPath()!=null)Win.Open(selectedPath());
        }finally{stop.Cancel();stop.Dispose();}
    }
}
}
