using System;
using System.Collections.Generic;
using System.Windows;

namespace DeskGrid {
struct WidthMatch {
    public double Width,GuideX;
    public Rect Target;
    public bool Snapped,Equal;
}
sealed class WidthMagnet {
    WidthMatch last;
    double best;
    void Offer(ref WidthMatch result,Rect target,double guide,double width,double raw,
               double max,double range,double cost,bool equal){
        if(width<254||width>max)return;
        bool held=last.Snapped&&last.Target==target&&Math.Abs(last.Width-width)<.001;
        double distance=Math.Abs(raw-width);
        if(distance>range*(held?1.25:1))return;
        double score=distance+cost-(held?range*.2:0);
        if(score>=best)return;
        best=score;
        result=new WidthMatch{Width=width,GuideX=guide,Target=target,Snapped=true,Equal=equal};
    }
    public WidthMatch Resolve(double raw,Rect box,bool left,IEnumerable<Rect> neighbors,
                              Rect work,double reach,int gap,int margin,bool enabled){
        double fixedX=left?box.Right:box.Left;
        double max=left?fixedX-work.Left:work.Right-fixedX;
        var result=new WidthMatch{Width=Math.Min(max,Math.Max(254,raw))};
        if(!enabled){last=new WidthMatch();return result;}
        best=double.MaxValue;
        double sign=left?-1:1;
        foreach(Rect other in neighbors){
            if(!work.IntersectsWith(other))continue;
            double same=left?other.Left:other.Right,opposite=left?other.Right:other.Left;
            double offset=Math.Abs(opposite-fixedX);
            bool column=offset<=reach;
            bool across=other.Bottom>box.Top&&other.Top<box.Bottom;
            // An equal width does not require vertical overlap. A folded stack
            // can have the target header entirely above the one being resized.
            Offer(ref result,other,same,other.Width,raw,max,reach,column?0:reach*.22,true);
            if(offset>.001&&Math.Min(other.Right,box.Right)>Math.Max(other.Left,box.Left)){
                Offer(ref result,other,same,sign*(same-fixedX),raw,max,reach,reach*.07,false);
            }
            if(across){
                double contact=opposite-sign*gap;
                Offer(ref result,other,opposite,sign*(contact-fixedX),raw,max,reach,0,false);
            }
        }
        double wall=left?work.Left+margin:work.Right-margin;
        Offer(ref result,Rect.Empty,wall,sign*(wall-fixedX),raw,max,reach,0,false);
        return last=result;
    }
}
}
