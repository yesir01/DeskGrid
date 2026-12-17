using System;
using System.Windows;
using System.Windows.Controls;

namespace DeskGrid {
partial class GroupView {
    bool refitPending,navigationAbove;
    double navigationFloor;
    internal void ContinueVisit(GroupView previous){
        if(head==null||!Hover||previous==null||!previous.expanded||previous.b!=b||previous.tab==tab)return;
        navigationAbove=previous.opensAbove;navigationFloor=previous.Height;
        Expand(true);
    }
    int TileColumns{
        get{return b.List?1:Math.Max(1,(int)Math.Floor((b.W-34)/Math.Max(74,b.Size+37)));}
    }
    double ContentsHeight(){
        double inside=Math.Max(1,Width-BorderThickness.Left-BorderThickness.Right);
        // Measure the actual panels, including navigation, search, tile labels
        // and margins. The collapsed ScrollViewer reports a zero viewport.
        var limit=new Size(inside,double.PositiveInfinity);
        tools.Measure(limit);wrap.Measure(limit);
        double pane=wrap.DesiredSize.Height;
        if(shown.Count>drawn&&wrap.Children.Count!=0){
            // Large folders create controls in batches. Count the remaining rows
            // without creating more icons just to decide the expansion direction.
            int rows=(shown.Count+TileColumns-1)/TileColumns;
            double cell=((FrameworkElement)wrap.Children[0]).DesiredSize.Height;
            pane=Math.Max(pane,rows*cell+wrap.Margin.Top+wrap.Margin.Bottom);
        }
        double total=BorderThickness.Top+head.Height+tools.DesiredSize.Height+pane+BorderThickness.Bottom;
        return Math.Ceiling(total*Win.Scale-.0001)/Win.Scale;
    }
    void FitContents(){
        refitPending=false;
        var work=board.Area.Closest(new Point(b.X+b.W/2,b.Y+20));
        double wanted=ContentsHeight();
        double below=work.Bottom-b.Y,above=b.Y+Box.HeaderHeight-work.Top;
        // Keep the clicked row inside the hit area even when the child
        // directory is empty or would normally open in the other direction.
        opensAbove=navigationFloor>0?navigationAbove:wanted>below&&above>below;
        wanted=Math.Max(navigationFloor,wanted);
        Height=Math.Min(wanted,opensAbove?above:below);
    }
    void RefreshFit(){
        if(!Hover||!expanded||wrap==null)return;
        if(InTransition){refitPending=true;return;}
        var old=Height;bool up=opensAbove;
        FitContents();
        if(old==Height&&up==opensAbove)return;
        if(!CacheFits(Width,Height))ReleasePane();
        TitleLayout();Canvas.SetTop(this,ScreenTop-board.Bounds.Y);UpdateMaterial();
    }
}
}
