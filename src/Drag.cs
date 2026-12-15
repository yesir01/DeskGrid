using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;

namespace DeskGrid {
partial class Board {
    internal const double MoveThreshold=4;
    readonly Magnet magnet=new Magnet();
    bool leavingContact;
    readonly List<Rect> anchors=new List<Rect>();
    readonly Dictionary<Box,GroupView> dragged=new Dictionary<Box,GroupView>();
    readonly Dictionary<Box,Point> beforeMove=new Dictionary<Box,Point>();
    readonly Line verticalGuide=Guide(),horizontalGuide=Guide();
    Rect calibrated=Rect.Empty;
    Vector range,lastDelta;
    public bool DraggingGroups{get{return origins.Count!=0;}}
    internal SnapResult LastSnap;
    static Line Guide(){
        var line=new Line{Stroke=UI.Paint("#7BFFF1"),StrokeThickness=2,StrokeStartLineCap=PenLineCap.Round,
            StrokeEndLineCap=PenLineCap.Round,IsHitTestVisible=false,SnapsToDevicePixels=true};
        Panel.SetZIndex(line,1000);return line;
    }
    void PaintGuide(Line line,Edge direction,Rect group,Rect adjacent){
        if(direction==Edge.None){Layer.Children.Remove(line);return;}
        bool vertical=direction==Edge.Left||direction==Edge.Right;
        double a=vertical?Math.Max(group.Top,adjacent.Top):Math.Max(group.Left,adjacent.Left);
        double b=vertical?Math.Min(group.Bottom,adjacent.Bottom):Math.Min(group.Right,adjacent.Right);
        if(b-a<14){Layer.Children.Remove(line);return;}
        double pad=Math.Min(12,(b-a)/5);
        if(vertical){
            line.X1=line.X2=(direction==Edge.Left?group.Left:group.Right)-Bounds.X;
            line.Y1=a+pad-Bounds.Y;line.Y2=b-pad-Bounds.Y;
        }else{
            line.Y1=line.Y2=(direction==Edge.Top?group.Top:group.Bottom)-Bounds.Y;
            line.X1=a+pad-Bounds.X;line.X2=b-pad-Bounds.X;
        }
        if(line.Parent==null)Layer.Children.Add(line);
    }
    internal void BeginMove(Box active){
        if(active.Locked||S.Lock)return;
        if(DraggingGroups)AbortMove();
        if(!Chosen.Contains(active)){Chosen.Clear();ShowSelection();}
        var views=Layer.Children.OfType<GroupView>().ToList();
        foreach(var view in views){
            var b=view.Group;
            if(b!=active&&(!Chosen.Contains(b)||b.Locked))continue;
            beforeMove[b]=new Point(b.X,b.Y);
            origins[b]=beforeMove[b];
            dragged[b]=view;
        }
        if(origins.Count==0)return;
        Moving=true;lastDelta=new Vector();leavingContact=origins.Count==1;
        foreach(var view in views){
            view.HoldForDrag();
            if(!origins.ContainsKey(view.Group))anchors.Add(view.OnScreen);
        }
    }
    internal void MovingBy(Vector delta){MovingBy(delta,(Keyboard.Modifiers&ModifierKeys.Alt)!=0);}
    internal void MovingBy(Vector delta,bool bypass){
        if(!DraggingGroups)return;
        lastDelta=delta;
        foreach(var item in dragged){
            Box b=item.Key;GroupView view=item.Value;
            var raw=new Rect(origins[b]+delta,new Size(b.W,view.Height));
            Rect work=Area.Closest(new Point(raw.X+raw.Width/2,raw.Y+20));
            if(work!=calibrated){
                range=SnapDistance.At(work,S.SnapMillimeters);calibrated=work;magnet.Clear();
            }
            LastSnap=magnet.Resolve(raw,anchors,work,range,S.TouchEdges?0:S.Gap,S.Gap,
                !bypass&&S.Snap&&origins.Count==1);
            // A title already docked on both axes must move when pulled.
            // Resume ordinary attraction once the pointer exits the starting area.
            var origin=origins[b];
            if(Math.Abs(delta.X)>range.X||Math.Abs(delta.Y)>range.Y)leavingContact=false;
            if(leavingContact&&LastSnap.Position==origin&&delta.Length>=MoveThreshold){
                if(Math.Abs(delta.X)>=MoveThreshold){
                    LastSnap.Position.X=raw.X;LastSnap.Horizontal=Edge.None;
                }
                if(Math.Abs(delta.Y)>=MoveThreshold){
                    LastSnap.Position.Y=raw.Y;LastSnap.Vertical=Edge.None;
                }
                magnet.Clear();
            }
            var next=LastSnap.Position;
            Panel.SetZIndex(view,70);
            if(next.X!=b.X||next.Y!=b.Y){
                b.X=next.X;b.Y=next.Y;Place(view,b);view.UpdateMaterial();
            }
            PaintGuide(verticalGuide,LastSnap.Horizontal,view.OnScreen,LastSnap.NeighborX);
            PaintGuide(horizontalGuide,LastSnap.Vertical,view.OnScreen,LastSnap.NeighborY);
        }
    }
    void ClearDrag(){
        Layer.Children.Remove(verticalGuide);Layer.Children.Remove(horizontalGuide);
        foreach(var view in dragged.Values)Panel.SetZIndex(view,0);
        anchors.Clear();origins.Clear();dragged.Clear();beforeMove.Clear();
        magnet.Clear();LastSnap=new SnapResult();calibrated=Rect.Empty;leavingContact=false;Moving=false;
    }
    internal void AbortMove(){
        if(!DraggingGroups)return;
        foreach(var p in beforeMove){p.Key.X=p.Value.X;p.Key.Y=p.Value.Y;}
        ClearDrag();
        foreach(var v in Layer.Children.OfType<GroupView>()){
            Place(v,v.Group);Panel.SetZIndex(v,0);v.ResumeHover();v.UpdateMaterial();
        }
    }
    internal void FinishMove(Box active){
        if(!DraggingGroups)return;
        foreach(var q in origins.Keys){
            q.Fit(Area.Closest(new Point(q.X+q.W/2,q.Y+20)),S.AllHover);
            S.Groups.Remove(q);S.Groups.Add(q);
        }
        ClearDrag();App.Changed();
    }

}
}
