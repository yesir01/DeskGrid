using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shapes;

namespace DeskGrid {
partial class Board {
    internal GroupView Sizing;
    readonly Line targetGuide=Guide();
    void WidthLine(Line line,double x,Rect span){
        line.X1=line.X2=x-Bounds.X;
        line.Y1=span.Top+4-Bounds.Y;line.Y2=span.Bottom-4-Bounds.Y;
        if(line.Parent==null)Layer.Children.Add(line);
    }
    internal void ShowWidthGuide(Rect current,bool left,WidthMatch match){
        if(!match.Snapped){ClearWidthGuide();return;}
        double x=left?current.Left:current.Right;
        WidthLine(verticalGuide,x,current);
        if(!match.Target.IsEmpty)WidthLine(targetGuide,match.GuideX,match.Target);
        else Layer.Children.Remove(targetGuide);
    }
    internal void ClearWidthGuide(){
        Layer.Children.Remove(verticalGuide);Layer.Children.Remove(targetGuide);
    }
    internal void SnapHeight(Box b,Rect work,bool enabled){
        if(!enabled)return;
        double bottom=b.Y+b.H,limit=SnapDistance.At(work,S.SnapMillimeters).Y,delta=double.PositiveInfinity;
        Action<double> offer=value=>{
            if(Math.Abs(value-bottom)<Math.Abs(delta)&&value>=b.Y+154&&value<=work.Bottom)delta=value-bottom;
        };
        offer(work.Bottom);
        foreach(var view in Layer.Children.OfType<GroupView>().Where(v=>v.Group!=b)){
            Rect other=view.OnScreen;
            if(other.Left<b.X+b.W&&other.Right>b.X){
                offer(other.Top-(S.TouchEdges?0:S.Gap));offer(other.Bottom);
            }
        }
        if(Math.Abs(delta)<=limit)b.H+=delta;
    }
}

partial class GroupView {
    Thumb sizingGrip;
    bool leftEdge,cornerGrip,freeSize;
    Rect startFrame,resizeWork;
    double originalHeight,widthReach;
    WidthMagnet widthMagnet;
    Rect[] targets;
    Vector movement;
    internal WidthMatch WidthSnap;
    bool FreeResize{get{return (Keyboard.Modifiers&ModifierKeys.Alt)!=0;}}
    void WireResize(Thumb handle,bool left,bool corner){
        Point origin=new Point();
        handle.DragStarted+=delegate{
            origin=Mouse.GetPosition(board.Layer);
            BeginResize(handle,left,corner);
        };
        handle.DragDelta+=delegate{
            // Measure from the initial mouse position in board coordinates.
            // Snapping or reflowing the grip never changes this reference.
            ResizeBy(Mouse.GetPosition(board.Layer)-origin,FreeResize);
        };
        handle.DragCompleted+=delegate(object sender,DragCompletedEventArgs e){
            if(board.Sizing!=this)return;
            if(!e.Canceled&&freeSize!=FreeResize)ResizeBy(movement,FreeResize);
            FinishResize(e.Canceled);
        };
    }
    void AddGrips(Grid all){
        if(b.Locked||app.S.Lock)return;
        foreach(bool left in new[]{true,false}){
            var side=new Thumb{Width=6,Opacity=0,Cursor=Cursors.SizeWE,
                HorizontalAlignment=left?HorizontalAlignment.Left:HorizontalAlignment.Right,
                VerticalAlignment=VerticalAlignment.Stretch,Margin=new Thickness(0,3,0,3)};
            WireResize(side,left,false);all.Children.Add(side);
        }
        WireResize(grip,false,true);all.Children.Add(dots);all.Children.Add(grip);
    }
    internal void BeginResize(Thumb handle,bool left,bool corner){
        if(b.Locked||app.S.Lock||board.Moving||board.DraggingGroups)return;
        if(InTransition)Expand(true);
        ReleasePane();
        CancelHoverClose();
        board.Moving=true;board.Sizing=this;sizingGrip=handle;
        leftEdge=left;cornerGrip=corner;movement=new Vector();freeSize=FreeResize;
        startFrame=OnScreen;originalHeight=b.H;
        resizeWork=board.Area.Closest(new Point(b.X+b.W*.5,b.Y+20));
        widthReach=SnapDistance.At(resizeWork,app.S.SnapMillimeters).X;
        targets=board.Layer.Children.OfType<GroupView>().Where(v=>v!=this).Select(v=>v.OnScreen).ToArray();
        widthMagnet=new WidthMagnet();WidthSnap=new WidthMatch();
    }
    internal void ResizeBy(Vector distance,bool bypass){
        if(board.Sizing!=this)return;
        movement=distance;freeSize=bypass;
        double raw=startFrame.Width+(leftEdge?-distance.X:distance.X);
        var s=app.S;
        WidthSnap=widthMagnet.Resolve(raw,startFrame,leftEdge,targets,resizeWork,widthReach,
            s.TouchEdges?0:s.Gap,0,s.Snap&&!bypass&&Math.Abs(distance.X)>.01);
        b.X=leftEdge?startFrame.Right-WidthSnap.Width:startFrame.Left;
        b.W=WidthSnap.Width;
        if(cornerGrip&&!Hover&&!Folded)
            b.H=Math.Min(resizeWork.Bottom-b.Y,Math.Max(154,originalHeight+distance.Y));
        ApplyResize();
        board.ShowWidthGuide(OnScreen,leftEdge,WidthSnap);
    }
    void ApplyResize(){
        Width=b.W;Canvas.SetLeft(this,b.X-board.Bounds.X);
        UpdateTiles();
        foreach(var label in titleLabels)label.MaxWidth=Math.Max(60,Math.Min(b.W-190,b.Tabs.Count>1?125:440));
        if(Hover&&expanded){FitContents();TitleLayout();}
        else if(!Folded)Height=b.H;
        Canvas.SetTop(this,ScreenTop-board.Bounds.Y);UpdateMaterial();
    }
    internal void ChangeBypass(bool bypass){ResizeBy(movement,bypass);}
    internal void CancelResize(){
        if(sizingGrip!=null&&sizingGrip.IsDragging)sizingGrip.CancelDrag();
        if(board.Sizing==this)FinishResize(true);
    }
    internal void FinishResize(bool cancel){
        if(board.Sizing!=this)return;
        if(cancel){
            b.X=startFrame.Left;b.W=startFrame.Width;b.H=originalHeight;
        }else{
            if(cornerGrip&&!Hover&&!Folded&&Math.Abs(movement.Y)>.01)
                board.SnapHeight(b,resizeWork,app.S.Snap&&!freeSize);
            b.Fit(resizeWork,app.S.AllHover);
        }
        board.ClearWidthGuide();
        board.Sizing=null;sizingGrip=null;targets=null;widthMagnet=null;
        ApplyResize();
        board.Moving=false;
        if(!cancel){
            // Resizing mutates this view in place. Its new dimensions are now
            // the baseline for a subsequent layout change or restoration.
            signature=Snapshot();
            app.Save();if(app.Settings!=null)app.Settings.Rebuild();
        }
        if(Hover&&expanded&&!IsMouseOver)ScheduleHoverClose();
    }
}
}

