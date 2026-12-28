using System;
using System.Windows;
using System.Windows.Media;

namespace DeskGrid {
partial class GroupView {
    internal const int RollMs=345;
    RectangleGeometry revealClip;
    long rollStarted,requestedAt,lastHeld;
    internal bool NativeRunning{get{return Composing&&finish!=null&&finish.IsEnabled;}}
    int surfaceVersion;
    internal object SurfaceKey(){
        return new {surfaceVersion,iconVersion,drawn,Width,Height,opensAbove,marked,ScreenTop,b.X,
            Win.Scale,Frost.Revision,scroll.VerticalOffset,search.Visibility,search.Text};
    }
    IntPtr nativeVisual;
    System.Windows.Threading.DispatcherTimer finish;
    internal bool Composing{get{return nativeVisual!=IntPtr.Zero;}}
    double NativeHeight{get{return !NativeRunning?rollFrom:rollFrom+(rollTo-rollFrom)*Progress(RollSeconds*1000/durationMs);}}
    internal double RollRadius{get{return Math.Min(b.Radius,Box.HeaderHeight*.5);}}
    internal int StackOrder{get{return System.Windows.Controls.Panel.GetZIndex(this);}}
    void RaisePane(){
        int top=54;
        foreach(var child in board.Layer.Children){
            var other=child as GroupView;
            if(other!=null&&other!=this)top=Math.Max(top,other.StackOrder);
        }
        System.Windows.Controls.Panel.SetZIndex(this,top+1);
    }
    // Native visuals sit above the entire WPF canvas. A delayed close
    // behind a newer pane must stay on the canvas, including after handoff.
    bool BehindOpenPane(){
        foreach(var child in board.Layer.Children){
            var other=child as GroupView;
            if(other!=null&&other!=this&&other.HoverOpen&&other.StackOrder>StackOrder&&
                other.OnScreen.IntersectsWith(OnScreen))return true;
        }
        return false;
    }
    // Use a single retained layer for panes that can cover each other.
    // Decide from the stable horizontal spans, even before either opens.
    internal bool SharedLane(){
        foreach(var child in board.Layer.Children){
            var peer=child as GroupView;
            if(peer!=null&&peer!=this&&peer.Hover&&peer.b.X<b.X+Width&&b.X<peer.b.X+peer.Width)return true;
        }
        return false;
    }
    bool Compose(double start,double end,double ms,bool fresh){
        if(board.UsingSoftware||SharedLane()||board.CompositionFailed||board.Handle==IntPtr.Zero||!IsLoaded||!CacheFits(Width,Height))return false;
        try{
            if(fresh||!IsArrangeValid)UpdateLayout();
            var pos=TranslatePoint(new Point(),board);
            nativeVisual=board.Compositor.Show(board.Handle,this,pos,opensAbove,start,end,ms/1000);
            if(fresh)AlignExchange();
            rollStarted=System.Diagnostics.Stopwatch.GetTimestamp();
            Opacity=0;
            finish=UI.Timer((int)Math.Ceiling(ms)+16,delegate{
                if(!Composing)return;
                bool open=expanded;
                // While crossing several titles, keep the final 40-DIP slice
                // in the same tree. Restrict hits to it and bound retention.
                long now=System.Diagnostics.Stopwatch.GetTimestamp();
                if(!open&&board.Compositor.CanHold&&now-board.LastRoll<System.Diagnostics.Stopwatch.Frequency/4){
                    lastHeld=now;
                    revealClip.Rect=Slice(Box.HeaderHeight);
                    finish.Interval=TimeSpan.FromMilliseconds(50);
                    return;
                }
                if(!open&&now-board.LastRoll>=System.Diagnostics.Stopwatch.Frequency/4){
                    // Return all resting titles in one frame when the sweep ends.
                    foreach(var child in board.Layer.Children){
                        var other=child as GroupView;
                        if(other!=null&&other!=this&&other.lastHeld!=0&&other.Composing&&!other.expanded)
                            other.FinishComposition();
                    }
                }
                FinishComposition();
            });
            if(!fresh&&board.Compositor.TryReverse(nativeVisual))NativeStarted(nativeVisual);
            Journal.Count("DComp.Start");return true;
        }catch(Exception ex){
            EndComposition();board.CompositionFailed=true;Journal.Error("DComp",ex);return false;
        }
    }
    void FinishComposition(){
        Journal.Rate("native.done."+b.Id,400,"DComp",LogName+" 合成结束 "+(RollSeconds*1000).ToString("0")+"ms");
        BeginHandoff();
        StopRoll();
        if(!expanded)Expand(false);else if(refitPending)RefreshFit();
    }
    internal void NativeFailed(){
        board.CompositionFailed=true;
        if(Composing)Expand(expanded);
    }
    internal void NativeStarted(IntPtr visual){
        if(visual!=nativeVisual||finish==null)return;
        rollStarted=System.Diagnostics.Stopwatch.GetTimestamp();
        finish.Start();
        double wait=(rollStarted-requestedAt)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        Journal.Rate("native.start."+b.Id+(expanded?".open":".close"),500,"DComp",
            LogName+(expanded?" 展开":" 收起")+" 请求到提交 "+wait.ToString("0.0")+"ms");
    }
    IntPtr pendingVisual;
    System.Windows.Threading.DispatcherTimer handoffTimeout;
    internal bool HandingOff{get{return pendingVisual!=IntPtr.Zero;}}
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]static extern int DwmFlush();
    void AlignExchange(){
        if(board.Compositor.Exchange)return;
        if(!board.Layer.IsArrangeValid)board.Layer.UpdateLayout();
        CompleteLiveFrame();
        DwmFlush();
        board.Compositor.Exchange=true;
    }
    void BeginHandoff(){
        if(!Composing)return;
        // Restore the live controls now. Keep the final native image until
        // WPF has had a chance to submit the new frame to its render thread.
        AlignExchange();
        pendingVisual=nativeVisual;nativeVisual=IntPtr.Zero;
        Opacity=1;
        board.Compositor.HandOff(this);
        handoffTimeout=UI.Timer(250,ReleaseHandoff);
        handoffTimeout.Start();
    }
    static bool fenceUnavailable;
    static Action renderFence;
    internal static bool CompleteLiveFrame(){
        if(fenceUnavailable)return false;
        try{
            if(renderFence==null){
                const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
                var type=typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext",true);
                var ctx=type.GetMethod("From",flags|System.Reflection.BindingFlags.Static).Invoke(null,new object[]{System.Windows.Threading.Dispatcher.CurrentDispatcher});
                var method=type.GetMethod("CompleteRender",flags|System.Reflection.BindingFlags.Instance);
                renderFence=(Action)Delegate.CreateDelegate(typeof(Action),ctx,method);
            }
            renderFence();
            return true;
        }catch(Exception ex){
            fenceUnavailable=true;Journal.Error("DComp.Fence",ex);return false;
        }
    }
    internal void ReleaseHandoff(){ReleaseHandoff(false);}
    void ReleaseHandoff(bool replacing){
        if(!HandingOff)return;
        board.Compositor.CancelHandoff(this);
        handoffTimeout.Stop();handoffTimeout=null;
        board.Compositor.Remove(ref pendingVisual,replacing);
    }
    void EndComposition(){
        if(finish!=null){finish.Stop();finish=null;}
        if(Composing){Opacity=1;board.Compositor.Remove(ref nativeVisual,true);}
    }
    internal double RollSeconds{get{return revealClip==null?0:(System.Diagnostics.Stopwatch.GetTimestamp()-rollStarted)/(double)System.Diagnostics.Stopwatch.Frequency;}}
    internal bool InTransition{get{return revealClip!=null;}}
    internal bool HoverOpen{get{return expanded;}}
    internal double VisiblePaneHeight{get{return Composing?NativeHeight:revealClip==null?Height:revealClip.Rect.Height;}}
    // WPF can skip a clock tick while creating the first surface. Advance
    // only on distinct composition frames and bound catch-up after a stall.
    TimeSpan? lastFrame;
    double rollFrom,rollTo,elapsedMs,durationMs,largestGap;
    int frameCount;
    internal static double StepMs(double ms){return Math.Max(0,Math.Min(ms,25));}
    internal static double Progress(double t){
        // A long constant-speed section keeps the peak edge velocity low.
        const double a=.04,d=.30;
        const double speed=1/(1-(a+d)/2);
        if(t<=0)return 0;
        if(t>=1)return 1;
        if(t<a)return speed*t*t/(2*a);
        if(t>1-d)return 1-speed*(1-t)*(1-t)/(2*d);
        return speed*(t-a/2);
    }
    void OnRollFrame(object sender,EventArgs args){
        if(revealClip==null)return;
        var now=((RenderingEventArgs)args).RenderingTime;
        if(lastFrame.HasValue){
            if(lastFrame.Value==now)return;
            double gap=(now-lastFrame.Value).TotalMilliseconds;
            largestGap=Math.Max(largestGap,gap);
            elapsedMs+=SharedLane()?Math.Max(0,Math.Min(gap,45)):StepMs(gap);
        }else elapsedMs=SharedLane()?Math.Min(45,Math.Max(16,RollSeconds*1000)):StepMs(RollSeconds*1000);
        // The capped visual clock must not turn one late frame into a long
        // backlog on a CPU-rendered layered window.
        if(board.SoftwareSurface)elapsedMs=Math.Max(elapsedMs,RollSeconds*1000);
        lastFrame=now;frameCount++;
        if(elapsedMs<durationMs){
            revealClip.Rect=Slice(rollFrom+(rollTo-rollFrom)*Progress(elapsedMs/durationMs));
            return;
        }
        bool open=expanded;
        double took=RollSeconds;
        StopRoll();
        Journal.Rate("roll.done."+b.Id,500,"Roll",LogName+(open?" 展开":" 收起")+"动画完成，实际 "+(took*1000).ToString("0")+"ms 绘制回调 "+frameCount+" 最大间隔 "+largestGap.ToString("0.0")+"ms");
        if(took>durationMs/1000+1)Journal.RateWarn("roll.slow."+b.Id,10000,"Roll",LogName+" 动画耗时 "+(took*1000).ToString("0")+"ms");
        if(!open)Expand(false);
        else if(refitPending)RefreshFit();
    }
    static bool CacheFits(double width,double height){
        double x=width*Win.Scale,y=height*Win.Scale;
        return x>0&&y>0&&x<=4096&&y<=4096&&x*y<=2000000;
    }
    // Prepare expensive panes between input bursts. Restore the original
    // layout in the same UI turn, before WPF can present the expanded tree.
    internal bool NeedsNativePreview{get{return Hover&&!SharedLane()&&head!=null;}}
    bool previewQueued;
    void QueuePreview(){
        if(previewQueued)return;
        previewQueued=true;
        var timer=new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        timer.Interval=TimeSpan.FromMilliseconds(450);
        timer.Tick+=delegate{
            timer.Stop();previewQueued=false;
            if(!IsLoaded||!IsVisible||SharedLane()||!Folded||!Hover||expanded||InTransition||HandingOff||IsMouseOver||
                board.Handle==IntPtr.Zero||board.CompositionFailed||board.Moving||blocked||
                board.Covered(b)||drawn==0||!board.Compositor.CanPrepare||board.UsingSoftware||
                System.Diagnostics.Stopwatch.GetTimestamp()-board.LastRoll<System.Diagnostics.Stopwatch.Frequency)return;
            double height=Height;
            var cache=CacheMode;
            try{
                expanded=true;
                FitContents();
                if(!CacheFits(Width,Height))return;
                CacheMode=null;TitleLayout();UpdateMaterial();
                var offset=VisualTreeHelper.GetOffset(this);
                Measure(new Size(Width,Height));
                Arrange(new Rect(offset.X,offset.Y,Width,Height));
                board.Compositor.Prepare(board.Handle,this);
            }catch(Exception ex){Journal.Error("DComp.Preview",ex);}
            finally{
                expanded=false;opensAbove=false;Height=height;
                TitleLayout();UpdateMaterial();CacheMode=cache;
                InvalidateMeasure();
            }
        };
        timer.Start();
    }
    void CacheTitle(){
        if(Hover&&Folded&&!board.UsingSoftware&&Width*Height*Win.Scale*Win.Scale<=150000&&board.Layer.Children.Count<=12)CachePane();
    }
    void CachePane(){
        if(board.SoftwareSurface||!CacheFits(Width,Height)){ReleasePane();return;}
        if(CacheMode==null){
            Journal.Count("BitmapCache.Alloc");
            // Limit the animated surface to about 3 MiB even at high DPI.
            double scale=Math.Min(1,Math.Sqrt(800000/(Width*Height*Win.Scale*Win.Scale)));
            CacheMode=new BitmapCache(scale){SnapsToDevicePixels=true};
        }
    }
    void ReleasePane(){
        if(CacheMode!=null)Journal.Count("BitmapCache.Release");
        CacheMode=null;
    }
    internal bool FinishStalledRoll(double seconds){
        if(!InTransition||seconds<=2)return false;
        // A retained title is already at rest. Only treat it as stalled
        // if the short idle checks have stopped running.
        if(lastHeld!=0&&System.Diagnostics.Stopwatch.GetTimestamp()-lastHeld<System.Diagnostics.Stopwatch.Frequency/2)return false;
        Journal.RateWarn("hover.stuck."+b.Id,10000,"Hover",LogName+" 动画超过 2 秒，清除裁剪并恢复目标状态");
        Expand(expanded);
        return true;
    }
    void StopRoll(bool preserveCache=false){
        if(revealClip==null)return;
        lastHeld=0;EndComposition();CompositionTarget.Rendering-=OnRollFrame;
        revealClip=null;if(!preserveCache)ReleasePane();
        Clip=null;
        InvalidateVisual();
    }
    Rect Slice(double height){
        return new Rect(0,opensAbove?Height-height:0,Width,height);
    }
    internal static double RollDuration(double distance,double range){
        if(range<=0||distance>=range)return RollMs;
        return Math.Max(75,RollMs*Math.Sqrt(distance/range));
    }
    void Roll(bool open){
        if(open==expanded)return;
        board.LastRoll=requestedAt=System.Diagnostics.Stopwatch.GetTimestamp();
        // A new roll can interrupt the very first live frame. Remove the
        // previous visual in the replacement commit, never ahead of it.
        ReleaseHandoff(true);
        if(board.SoftwareSurface&&open){
            // Only finish peers already closing. Preserve open panes, user
            // close delays and the current pane's continuous reversal.
            foreach(var child in board.Layer.Children){
                var peer=child as GroupView;
                if(peer!=null&&peer!=this&&peer.InTransition&&!peer.expanded)
                    peer.Expand(false);
            }
        }
        bool reverse=InTransition;
        bool nativeReverse=NativeRunning;
        double start=VisiblePaneHeight;
        StopRoll(reverse);
        // During a reversal the expanded geometry is still in place. Preserve
        // the current edge and bitmap instead of rebuilding the entire pane.
        if(open&&!reverse)Expand(true);
        else{
            expanded=open;if(open)RaisePane();UpdateHeader();
            if(open)refitPending=true;
        }
        double end=open?Height:Box.HeaderHeight;
        start=Math.Max(Box.HeaderHeight,Math.Min(Height,start));
        double travel=Math.Abs(end-start);
        Journal.Count(open?"Roll.Open":"Roll.Close");
        if(travel<.1){ReleasePane();if(!open)Expand(false);else if(refitPending)RefreshFit();return;}
        double ms=reverse?RollDuration(travel,Height-Box.HeaderHeight):RollMs;
        if(board.SoftwareSurface)ms=Math.Min(ms,open?240:180);
        rollFrom=start;rollTo=end;durationMs=ms;
        bool native=(open||!BehindOpenPane())&&Compose(start,end,ms,!nativeReverse);
        if(!native){
            CachePane();rollStarted=System.Diagnostics.Stopwatch.GetTimestamp();
            // Start a fresh reveal one frame in, keeping reversals continuous.
            if(open&&!reverse&&SharedLane())start+=(end-start)*Progress(16/ms);
        }
        revealClip=new RectangleGeometry(Slice(native?Height:start),board.SoftwareSurface?0:RollRadius,board.SoftwareSurface?0:RollRadius);Clip=revealClip;
        Journal.Rate("roll."+b.Id,500,"Roll",LogName+(open?" 展开":" 收起")+(reverse?"（中途反转）":"")+" 高度 "+
            start.ToString("0")+"→"+end.ToString("0")+" 宽 "+Width.ToString("0")+(opensAbove?" 向上":"")+" "+ms.ToString("0")+"ms DComp="+native+" 位图缓存="+(CacheMode!=null));
        if(native)return;
        elapsedMs=0;lastFrame=null;frameCount=0;largestGap=0;
        CompositionTarget.Rendering+=OnRollFrame;
    }
}
}
