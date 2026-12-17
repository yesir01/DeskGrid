using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DeskGrid {
partial class GroupView {
    internal const int RollMs=300;
    RectangleGeometry revealClip;
    long rollStarted;
    internal double RollSeconds{get{return revealClip==null?0:(System.Diagnostics.Stopwatch.GetTimestamp()-rollStarted)/(double)System.Diagnostics.Stopwatch.Frequency;}}
    internal bool InTransition{get{return revealClip!=null;}}
    internal bool HoverOpen{get{return expanded;}}
    internal double VisiblePaneHeight{get{return revealClip==null?Height:revealClip.Rect.Height;}}
    static readonly SineEase rollEase=CreateEase();
    static SineEase CreateEase(){
        var curve=new SineEase{EasingMode=EasingMode.EaseInOut};
        curve.Freeze();return curve;
    }
    static bool prepared;
    internal static void PrepareRoll(){
        if(prepared)return;
        prepared=true;
        // Initialize the WPF animation clock once, after the desktop's first
        // paint. The detached geometry has no pixels and no recurring timer.
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
            var clip=new RectangleGeometry(new Rect(0,0,1,1));
            var animation=new RectAnimation(clip.Rect,new Rect(0,0,1,2),TimeSpan.FromMilliseconds(1)){
                EasingFunction=rollEase,FillBehavior=FillBehavior.Stop
            };
            clip.BeginAnimation(RectangleGeometry.RectProperty,animation);
        }));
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
        var old=revealClip;revealClip=null;if(!preserveCache)ReleasePane();
        Clip=null;
        old.BeginAnimation(RectangleGeometry.RectProperty,null);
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
        CachePane();
        var clip=new RectangleGeometry(Slice(start));
        revealClip=clip;Clip=clip;rollStarted=System.Diagnostics.Stopwatch.GetTimestamp();
        // Let the compositor pace the animation, without a fixed-rate timer.
        double ms=reverse?RollDuration(travel,Height-Box.HeaderHeight):RollMs;
        Journal.Rate("roll."+b.Id,500,"Roll",LogName+(open?" 展开":" 收起")+(reverse?"（中途反转）":"")+" 高度 "+
            start.ToString("0")+"→"+end.ToString("0")+" 宽 "+Width.ToString("0")+(opensAbove?" 向上":"")+" "+ms.ToString("0")+"ms 位图缓存="+(CacheMode!=null));
        var animation=new RectAnimation(Slice(start),Slice(end),TimeSpan.FromMilliseconds(ms)){
            EasingFunction=rollEase
        };
        animation.Completed+=delegate{
            if(revealClip!=clip)return;
            double took=RollSeconds;
            Journal.Rate("roll.done."+b.Id,500,"Roll",LogName+(open?" 展开":" 收起")+"动画完成，实际 "+(took*1000).ToString("0")+"ms");
            if(took>ms/1000+1)Journal.RateWarn("roll.slow."+b.Id,10000,"Roll",LogName+" 动画计划 "+ms.ToString("0")+"ms，实际 "+(took*1000).ToString("0")+"ms");
            StopRoll();
            if(!open)Expand(false);
            else{
                if(refitPending)RefreshFit();
            }
        };
        clip.BeginAnimation(RectangleGeometry.RectProperty,animation);
    }
}
}
