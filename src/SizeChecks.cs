using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Path=System.IO.Path;

namespace DeskGrid {
static partial class Verification {
    static void WidthChecks(){
        var area=new Rect(0,0,1400,900);
        var frame=new Rect(110,260,320,40);
        var aligned=new Rect(110,60,421,40);
        var magnet=new WidthMagnet();
        Func<double,bool,WidthMatch> get=(w,on)=>magnet.Resolve(w,frame,false,new[]{aligned},area,40,0,12,on);
        Check(!get(380,true).Snapped&&get(381,true).Width==421,"width capture begins at the configured boundary without vertical overlap");
        Check(get(373,true).Width==421&&!get(369,true).Snapped,"width hysteresis avoids chatter and releases cleanly");
        Check(get(411,true).Snapped&&get(411,false).Width==411&&!get(411,false).Snapped,"bypass clears width latch");
        var shifted=new Rect(670,380,421.5,40);
        var result=magnet.Resolve(440,frame,false,new[]{shifted},area,40,0,12,true);
        Check(result.Equal&&result.Width==421.5,"offset groups can share a fractional width");
        var offset=new Rect(160,48,390,40);
        result=magnet.Resolve(439,frame,false,new[]{offset},area,40,0,12,true);
        Check(result.Snapped&&!result.Equal&&frame.Left+result.Width==offset.Right,"matching right edges independently of left edges");
        result=magnet.Resolve(421,new Rect(210,260,321,40),true,new[]{aligned},area,40,0,12,true);
        Check(result.Equal&&result.Width==421&&result.GuideX==110,"left resize holds the right edge");
        var side=new Rect(560,260,334,40);
        result=magnet.Resolve(440,frame,false,new[]{side},area,40,12,12,true);
        Check(result.Snapped&&frame.Left+result.Width==side.Left-12,"width resize honors gap to next group");
        Check(get(150,false).Width==254&&get(1900,false).Width==1290,"width remains within minimum size and desktop bounds");
        var remote=new Rect(-900,180,420,40);
        Check(!magnet.Resolve(425,frame,false,new[]{remote},area,40,0,12,true).Snapped,"width ignores targets outside this monitor");
    }
    static ScrollViewer Viewport(GroupView v){
        return Descend<ScrollViewer>(v).First(x=>x.Content is WrapPanel);
    }
    static bool LastRowFits(GroupView v,int items){
        var scroll=Viewport(v);
        var panel=(WrapPanel)scroll.Content;
        if(panel.Children.Count!=items||scroll.ScrollableHeight>.01||scroll.ComputedVerticalScrollBarVisibility==Visibility.Visible)return false;
        var last=(FrameworkElement)panel.Children[items-1];
        double gap=scroll.ViewportHeight-last.TranslatePoint(new Point(0,last.ActualHeight),scroll).Y;
        return gap>=8&&gap<=12;
    }
    static void SizeChecks(Hub h,string portal){
        WidthChecks();
        var old=h.S;Board d=h.Desk;
        var state=State.Initial(Win.Work);h.S=state;
        state.Groups.RemoveRange(2,3);state.Repair();
        var upper=state.Groups[0];var lower=state.Groups[1];
        upper.Hover=lower.Hover=true;upper.Locked=true;
        upper.X=lower.X=Win.Work.X+114;upper.Y=Win.Work.Y+74;lower.Y=upper.Y+40;
        upper.W=lower.W=421;lower.H=483;lower.Size=40;
        h.Bind();d.Chosen.Clear();
        GroupView v=null;
        Action<int> load=n=>{
            h.Bins[lower.Tab.Id]=h.Files.Take(n).ToList();
            if(v!=null){v.Refresh();Drain(65);}
        };
        Action open=()=>{
            d.Render();Drain(55);
            v=d.Layer.Children.OfType<GroupView>().Single(q=>q.Group==lower);
            v.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
            Drain(525);
        };
        load(1);open();
        Check(v.Height==144&&LastRowFits(v,1)&&lower.H==483,"auto-fit one icon without storing a new manual height");
        load(5);Check(v.Height==144&&LastRowFits(v,5),"last row fits exactly at five columns");
        load(6);Check(v.Height==232&&LastRowFits(v,6),"auto-fit adds one row for the sixth icon");
        lower.H=154;load(11);
        Check(v.Height==320&&LastRowFits(v,11)&&lower.H==154,"content-fit may exceed the previous manual height");
        lower.H=483;load(10);
        var searchButton=Descend<Button>(v).First(x=>Convert.ToString(x.ToolTip).StartsWith("搜索"));
        Click(searchButton);Drain(65);var search=Descend<TextBox>(v).First();
        double searchHeight=v.Height;
        Check(searchHeight>232&&LastRowFits(v,10),"auto-fit includes visible search controls");
        search.Text="no-such-item-98765";Drain(60);
        Check(v.Height<searchHeight&&v.Height>78&&Viewport(v).ScrollableHeight==0,"empty search fits its message without an oversized panel");
        Click(searchButton);Drain(70);
        Check(v.Height==232&&LastRowFits(v,10),"closing search restores content-fit height");
        lower.List=true;load(3);open();
        Check(v.Height==176&&LastRowFits(v,3),"list view fits rows using the small icon height");
        lower.List=false;lower.Size=60;load(4);open();
        Check(v.Height==272&&LastRowFits(v,4),"auto-fit respects custom icon sizes");
        lower.Size=40;lower.W=270;load(60);open();
        Check(v.OnScreen.Bottom<=Win.Work.Bottom&&Viewport(v).ScrollableHeight>0,"oversized folder stays above taskbar and scrolls");
        lower.W=421;lower.Y=Win.Work.Bottom-40;load(6);open();
        Check(v.OnScreen.Bottom==Win.Work.Bottom&&v.Height==232&&LastRowFits(v,6),"upward auto-fit preserves bottom title and last row");
        lower.Y=upper.Y+40;lower.W=332;load(10);open();
        Check(v.Height==408&&LastRowFits(v,10),"narrow group initially fits four rows");
        var grips=Descend<Thumb>(v).Where(x=>x.Cursor==Cursors.SizeWE&&x.Width==6).ToArray();
        Check(grips.Length==2&&!Descend<Thumb>(d.Layer.Children.OfType<GroupView>().First(q=>q.Group==upper)).Any(x=>x.Cursor==Cursors.SizeWE),"resize grips on both edges respect lock");
        var right=grips.Single(x=>x.HorizontalAlignment==HorizontalAlignment.Right);
        right.RaiseEvent(new DragStartedEventArgs(0,0){RoutedEvent=Thumb.DragStartedEvent});
        v.ResizeBy(new Vector(80,0),false);Drain(65);
        Check(v.WidthSnap.Snapped&&v.WidthSnap.Equal&&v.Width==upper.W&&v.OnScreen.Right==upper.X+upper.W&&lower.H==483,"live equal width with a locked, stacked title");
        Check(v.Height==232&&LastRowFits(v,10),"width reflow removes two rows immediately");
        Check(d.Layer.Children.OfType<Line>().Count(x=>!x.IsHitTestVisible)==2,"width guides mark both sources without blocking input");
        RenderGlass(d,"width-fit");
        v.ChangeBypass(true);Drain(40);Check(lower.W==412&&!d.Layer.Children.OfType<Line>().Any(),"Alt frees width during resize");
        v.ChangeBypass(false);Check(lower.W==421,"width snap returns without accumulating pointer drift");
        right.RaiseEvent(new DragCompletedEventArgs(80,0,false){RoutedEvent=Thumb.DragCompletedEvent});
        Check(lower.W==421&&!d.Moving&&d.Sizing==null&&!d.Layer.Children.OfType<Line>().Any(),"release commits width and removes guides");
        string path=Path.Combine(Root,"resize.json");Store.Save(state,path);
        var restored=Store.Read(path).Groups[1];
        Check(restored.W==421&&restored.H==483&&restored.Hover,"snapped width persists and original full height survives restart");
        lower.X=upper.X+89;lower.W=332;open();
        var left=Descend<Thumb>(v).First(x=>x.Width==6&&x.HorizontalAlignment==HorizontalAlignment.Left);
        left.RaiseEvent(new DragStartedEventArgs(0,0){RoutedEvent=Thumb.DragStartedEvent});
        v.ResizeBy(new Vector(-77,0),false);
        Check(lower.X==upper.X&&lower.W==421&&lower.X+lower.W==upper.X+upper.W,"left resize aligns both edges with the neighbor");
        v.CancelResize();
        Check(lower.X==upper.X+89&&lower.W==332&&lower.H==483&&!d.Moving&&!d.Layer.Children.OfType<Line>().Any(),"cancel resize restores original geometry and clears guides");
        state.Snap=false;lower.X=upper.X;lower.Hover=false;open();
        Check(v.Height==483,"disabled hover returns to the manual group height");
        var corner=Descend<Thumb>(v).Single(x=>x.Width==17&&x.Cursor==Cursors.SizeNWSE);
        corner.RaiseEvent(new DragStartedEventArgs(0,0){RoutedEvent=Thumb.DragStartedEvent});
        v.ResizeBy(new Vector(77,-80),false);Drain(40);
        Check(lower.W==409&&lower.H==403&&!v.WidthSnap.Snapped,"disabled snap preserves free corner resize");
        v.CancelResize();state.Snap=true;
        v.BeginResize(corner,false,true);v.ResizeBy(new Vector(77,-81),false);
        Check(lower.W==421&&lower.H==402&&v.WidthSnap.Snapped,"corner resize combines live width snap with manual height");
        v.CancelResize();
        lower.W=421;lower.Hover=true;lower.Tab.Folder=portal;open();Drain(240);
        Check(v.Height>144&&v.Height<220&&LastRowFits(v,5),"folder navigation and asynchronous content-fit use one icon row");
        h.S=old;h.Bind();d.Chosen.Clear();d.Render();Drain(90);
    }
}
}
