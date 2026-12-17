using System;
using System.Windows;
using System.Windows.Media;

namespace DeskGrid {
partial class GroupView {
    internal const int RollMs=345;
    RectangleGeometry revealClip;
    long rollStarted,requestedAt;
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
    // Keep the title interactive while DWM reveals only the area below
    // (or above) it. A mask preserves hit testing over the revealed body.
    Brush TitleMask(){
        double edge=Box.HeaderHeight/Height;
        var mask=new LinearGradientBrush{StartPoint=new Point(0,opensAbove?1:0),EndPoint=new Point(0,opensAbove?0:1)};
        mask.GradientStops.Add(new GradientStop(Colors.White,edge));
        mask.GradientStops.Add(new GradientStop(Colors.Transparent,edge));
        mask.Freeze();return mask;
    }
    bool Compose(double start,double end,double ms,bool bodyOnly){
        if(Program.SoftwareOnly||board.CompositionFailed||board.Handle==IntPtr.Zero||!IsLoaded||!CacheFits(Width,Height))return false;
        try{
            UpdateLayout();
            var pos=TranslatePoint(new Point(),board);
            nativeVisual=board.Compositor.Show(board.Handle,this,pos,opensAbove,start,end,ms/1000,bodyOnly);
            rollStarted=System.Diagnostics.Stopwatch.GetTimestamp();
            if(bodyOnly)OpacityMask=TitleMask();else Opacity=0;
            finish=UI.Timer((int)Math.Ceiling(ms)+16,delegate{
                if(!Composing)return;
                bool open=expanded;
                Journal.Rate("native.done."+b.Id,400,"DComp",LogName+" 合成结束 "+(RollSeconds*1000).ToString("0")+"ms");
                BeginHandoff();
                StopRoll();
                if(!open)Expand(false);else if(refitPending)RefreshFit();
            });
            if(bodyOnly)NativeStarted(nativeVisual);
            Journal.Count("DComp.Start");return true;
        }catch(Exception ex){
            EndComposition();board.CompositionFailed=true;Journal.Error("DComp",ex);return false;
        }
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
    TimeSpan? submittedAt;
    internal bool HandingOff{get{return pendingVisual!=IntPtr.Zero;}}
    void BeginHandoff(){
        if(!Composing)return;
        // Restore the live controls now. Keep the final native image until
        // WPF has had a chance to submit the new frame to its render thread.
        pendingVisual=nativeVisual;nativeVisual=IntPtr.Zero;
        OpacityMask=null;Opacity=1;submittedAt=null;
        CompositionTarget.Rendering+=PresentLiveView;
        handoffTimeout=UI.Timer(250,ReleaseHandoff);
        handoffTimeout.Start();
    }
    void PresentLiveView(object sender,EventArgs args){
        var time=((RenderingEventArgs)args).RenderingTime;
        if(submittedAt.HasValue){
            if(submittedAt.Value!=time)ReleaseHandoff();
            return;
        }
        submittedAt=time;
        var token=handoffTimeout;
        // Rendering fires before WPF submits the batch. Loaded runs after it.
        // Use the Framework render fence when available to avoid drawing two
        // translucent panes together. Otherwise retain the next-frame fallback.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(delegate{
            if(token!=handoffTimeout||!CompleteLiveFrame())return;
            ReleaseHandoff();
        }));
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
    void ReleaseHandoff(){
        if(!HandingOff)return;
        CompositionTarget.Rendering-=PresentLiveView;
        handoffTimeout.Stop();handoffTimeout=null;
        board.Compositor.Remove(ref pendingVisual);
    }
    void EndComposition(){
        if(finish!=null){finish.Stop();finish=null;}
        if(Composing){OpacityMask=null;Opacity=1;board.Compositor.Remove(ref nativeVisual,true);}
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
        const double a=.18,d=.30;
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
            elapsedMs+=StepMs(gap);
        }else elapsedMs=StepMs(RollSeconds*1000);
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
    void CachePane(){
        if(!CacheFits(Width,Height)){ReleasePane();return;}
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
        Journal.RateWarn("hover.stuck."+b.Id,10000,"Hover",LogName+" 动画超过 2 秒，清除裁剪并恢复目标状态");
        Expand(expanded);
        return true;
    }
    void StopRoll(bool preserveCache=false){
        if(revealClip==null)return;
        EndComposition();CompositionTarget.Rendering-=OnRollFrame;
        revealClip=null;if(!preserveCache)ReleasePane();
        Clip=null;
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
        requestedAt=System.Diagnostics.Stopwatch.GetTimestamp();
        ReleaseHandoff();
        bool reverse=InTransition;
        double start=VisiblePaneHeight;
        StopRoll(reverse);
        // During a reversal the expanded geometry is still in place. Preserve
        // the current edge and bitmap instead of rebuilding the entire pane.
        if(open&&!reverse)Expand(true);
        else{
            expanded=open;UpdateHeader();
            if(open)refitPending=true;
        }
        double end=open?Height:Box.HeaderHeight;
        start=Math.Max(Box.HeaderHeight,Math.Min(Height,start));
        double travel=Math.Abs(end-start);
        Journal.Count(open?"Roll.Open":"Roll.Close");
        if(travel<.1){ReleasePane();if(!open)Expand(false);else if(refitPending)RefreshFit();return;}
        double ms=reverse?RollDuration(travel,Height-Box.HeaderHeight):RollMs;
        rollFrom=start;rollTo=end;durationMs=ms;
        bool native=Compose(start,end,ms,open&&!reverse);
        if(!native){CachePane();rollStarted=System.Diagnostics.Stopwatch.GetTimestamp();}
        revealClip=new RectangleGeometry(Slice(native?Height:start),RollRadius,RollRadius);Clip=revealClip;
        Journal.Rate("roll."+b.Id,500,"Roll",LogName+(open?" 展开":" 收起")+(reverse?"（中途反转）":"")+" 高度 "+
            start.ToString("0")+"→"+end.ToString("0")+" 宽 "+Width.ToString("0")+(opensAbove?" 向上":"")+" "+ms.ToString("0")+"ms DComp="+native+" 位图缓存="+(CacheMode!=null));
        if(native)return;
        elapsedMs=0;lastFrame=null;frameCount=0;largestGap=0;
        CompositionTarget.Rendering+=OnRollFrame;
    }
}
}
