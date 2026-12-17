using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;

namespace DeskGrid {
// The magnetic range is a physical distance. Coordinates elsewhere in the app
// are WPF logical pixels, so remove the process's display scale exactly once.
static class SnapDistance {
    [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(System.Drawing.Point p,uint flags);
    [DllImport("shcore.dll")]static extern int GetDpiForMonitor(IntPtr monitor,int kind,out uint x,out uint y);
    public static double Units(uint dpi,double scale,int millimeters){
        double logical=dpi/scale;
        if(dpi<45||dpi>1100||logical<44||logical>250)logical=96;
        return Math.Round(logical*millimeters/25.4,2);
    }
    public static Vector At(Rect work,int mm){
        uint x=0,y=0;
        try{
            var mid=new System.Drawing.Point((int)((work.X+work.Width*.5)*Win.Scale),(int)((work.Y+work.Height*.5)*Win.Scale));
            IntPtr screen=MonitorFromPoint(mid,2);
            if(screen==IntPtr.Zero||GetDpiForMonitor(screen,2,out x,out y)!=0)x=y=0;
        }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        return new Vector(Units(x,Win.Scale,mm),Units(y,Win.Scale,mm));
    }
}
enum Edge { None, Left, Right, Top, Bottom }
struct SnapResult {
    public Point Position;
    public Edge Horizontal,Vertical;
    public Rect NeighborX,NeighborY;
}
class Magnet {
    struct Hit {
        public Edge Edge;
        public Rect Other;
        public double Delta,Score;
        public bool Held;
    }
    Hit latchX,latchY;
    public void Clear(){latchX=new Hit();latchY=new Hit();}
    static bool Fits(double start,double length,double min,double max){
        return start>=min-.001&&start+length<=max+.001;
    }
    static double Parallel(double near,double far,double limit,double start,double length,double min,double max){
        if(!Fits(start+near,length,min,max))near=double.PositiveInfinity;
        if(!Fits(start+far,length,min,max))far=double.PositiveInfinity;
        double d=Math.Abs(near)<=Math.Abs(far)?near:far;
        return Math.Abs(d)<=limit?d:0;
    }
    static void Offer(ref Hit best,Hit prior,Rect neighbor,Edge edge,double separation,
                      double parallelGap,double length,double thickness,double limit,double gap,
                      double start,double min,double max){
        bool held=prior.Edge==edge&&prior.Other==neighbor;
        // The extra release distance prevents bouncing when the pointer
        // hovers over the capture threshold. Do not attract deep overlaps.
        double allowance=held?Math.Max(limit*.20,4):0;
        if(separation>limit+allowance||separation<-Math.Min(limit,thickness*.47)-allowance)return;
        double delta=(edge==Edge.Left||edge==Edge.Top)?gap-separation:separation-gap;
        if(!Fits(start+delta,length,min,max))return;
        double score=Math.Abs(separation-gap)+(parallelGap>=0?limit+.25*parallelGap:0)-(held?limit*.30:0);
        if(best.Edge!=Edge.None&&best.Score<=score)return;
        best=new Hit{Edge=edge,Other=neighbor,Score=score,Delta=delta,Held=held};
    }
    static double Wall(double start,double length,double low,double high,int margin,double limit){
        double a=low+margin-start,b=high-margin-length-start;
        double offset=Math.Abs(a)<=Math.Abs(b)?a:b;
        return Math.Abs(offset)<=limit&&Fits(start+offset,length,low,high)?offset:0;
    }
    public SnapResult Resolve(Rect raw,IEnumerable<Rect> adjacent,Rect work,Vector reach,int gap,int margin,bool enabled){
        var output=new SnapResult{Position=raw.TopLeft};
        if(!enabled){Clear();return output;}
        Hit x=new Hit(),y=new Hit();
        foreach(Rect n in adjacent){
            if(!n.IntersectsWith(work))continue;
            double left=raw.Left-n.Right,right=n.Left-raw.Right,top=raw.Top-n.Bottom,bottom=n.Top-raw.Bottom;
            double gx=Math.Max(left,right),gy=Math.Max(top,bottom);
            // Require actual perpendicular overlap, except at a close corner.
            // This excludes a remote header just because its edge lines up.
            bool corner=gx>=0&&gy>=0&&gx<=reach.X&&gy<=reach.Y;
            if(gy<0||corner)Offer(ref x,latchX,n,left>=right?Edge.Left:Edge.Right,gx,gy,raw.Width,
                Math.Min(raw.Width,n.Width),reach.X,gap,raw.X,work.Left,work.Right);
            if(gx<0||corner)Offer(ref y,latchY,n,top>=bottom?Edge.Top:Edge.Bottom,gy,gx,raw.Height,
                Math.Min(raw.Height,n.Height),reach.Y,gap,raw.Y,work.Top,work.Bottom);
        }
        // Sliding along a short title should align its top, not jump to a
        // different row when the two corners just graze one another.
        if(x.Edge!=Edge.None&&y.Edge!=Edge.None&&x.Other==y.Other&&
           raw.IntersectsWith(x.Other)&&Rect.Intersect(raw,x.Other).Width>0&&Rect.Intersect(raw,x.Other).Height>0){
            if(x.Held||(!y.Held&&x.Score/reach.X<=y.Score/reach.Y))y=new Hit();else x=new Hit();
        }
        double dx=x.Delta,dy=y.Delta;
        if(x.Edge==Edge.None)dx=y.Edge==Edge.None?Wall(raw.X,raw.Width,work.Left,work.Right,margin,reach.X):
            Parallel(y.Other.Left-raw.Left,y.Other.Right-raw.Right,reach.X,raw.X,raw.Width,work.Left,work.Right);
        if(y.Edge==Edge.None)dy=x.Edge==Edge.None?Wall(raw.Y,raw.Height,work.Top,work.Bottom,margin,reach.Y):
            Parallel(x.Other.Top-raw.Top,x.Other.Bottom-raw.Bottom,reach.Y,raw.Y,raw.Height,work.Top,work.Bottom);
        latchX=x;latchY=y;
        output.Position=raw.TopLeft+new Vector(dx,dy);
        output.Horizontal=x.Edge;output.Vertical=y.Edge;output.NeighborX=x.Other;output.NeighborY=y.Other;
        return output;
    }
}
}
