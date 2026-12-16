using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DeskGrid {
partial class GroupView {
    internal const int RollMs=300;
    RectangleGeometry revealClip;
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
        return x>0&&y>0&&x<=4096&&y<=4096&&x*y<=3000000;
    }
    void CachePane(){
        if(!CacheFits(Width,Height)){ReleasePane();return;}
        if(CacheMode==null)
            CacheMode=new BitmapCache{SnapsToDevicePixels=true};
    }
    void ReleasePane(){
        CacheMode=null;
    }
    void StopRoll(){
        if(revealClip==null)return;
        var old=revealClip;revealClip=null;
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
        StopRoll();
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
        if(travel<.1){if(!open)Expand(false);else if(refitPending)RefreshFit();return;}
        CachePane();
        var clip=new RectangleGeometry(Slice(start));
        revealClip=clip;Clip=clip;
        // Let the compositor pace the animation, without a fixed-rate timer.
        double ms=reverse?RollDuration(travel,Height-Box.HeaderHeight):RollMs;
        var animation=new RectAnimation(Slice(start),Slice(end),TimeSpan.FromMilliseconds(ms)){
            EasingFunction=rollEase
        };
        animation.Completed+=delegate{
            if(revealClip!=clip)return;
            StopRoll();
            if(!open)Expand(false);
            else{
                if(!Hover)ReleasePane();
                if(refitPending)RefreshFit();
            }
        };
        clip.BeginAnimation(RectangleGeometry.RectProperty,animation);
    }
}
}
