using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeskGrid {
partial class GroupView {
    int cursorIndex=-1;
    bool NavigateItems(Key key,bool extend){
        if(shown.Count==0||Folded||search.IsKeyboardFocusWithin)return false;
        int next=cursorIndex;
        switch(key){
            case Key.Home:next=0;break;
            case Key.End:next=shown.Count-1;break;
            case Key.Left:next--;break;
            case Key.Right:next++;break;
            case Key.Up:if(next>=TileColumns)next-=TileColumns;break;
            case Key.Down:
                if(next<0)next=0;
                else if(next/TileColumns<(shown.Count-1)/TileColumns)next+=TileColumns;
                break;
            default:return false;
        }
        next=Math.Max(0,Math.Min(shown.Count-1,next));
        if(!extend||last<0)last=next;
        cursorIndex=next;
        selected.Clear();
        SelectRange(next);
        while(next>=drawn)More();
        Highlight();
        var tile=tiles[shown[next].Path];
        if(!tile.IsArrangeValid)scroll.UpdateLayout();
        if(IsKeyboardFocusWithin)tile.Focus();
        tile.BringIntoView();
        return true;
    }
    void SelectRange(int at){
        for(int i=Math.Min(last,at);i<=Math.Max(last,at);i++)selected.Add(shown[i].Path);
    }

    // Both endpoints use content coordinates. Only the overlay is clipped
    // to the viewport, so scrolling never moves the original anchor.
    HashSet<string> bandBase;
    Point bandStart,bandPoint;
    Border band;
    DispatcherTimer bandScroll;
    bool BlankContent(DependencyObject hit){
        for(var p=hit;p!=null;p=p is Visual?VisualTreeHelper.GetParent(p):LogicalTreeHelper.GetParent(p)){
            if(p is Thumb||p is ScrollBar||p is Border&&((Border)p).Tag is Entry)return false;
            if(p==scroll||p==wrap)return true;
        }
        return false;
    }
    void WireSelection(){
        scroll.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
            if(e.Handled||board.Moving||!BlankContent(e.OriginalSource as DependencyObject))return;
            e.Handled=true;Focus();
            if(CaptureMouse())BeginBand(e.GetPosition(body),(Keyboard.Modifiers&ModifierKeys.Control)!=0);
        };
        PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
            if(bandBase==null)return;
            e.Handled=true;
            if(e.LeftButton!=MouseButtonState.Pressed){EndBand(false);return;}
            TrackBand(e.GetPosition(body));
        };
        PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
            if(bandBase==null)return;
            e.Handled=true;TrackBand(e.GetPosition(body));EndBand(true);
        };
        LostMouseCapture+=delegate{if(!IsMouseCaptured)EndBand(false);};
        scroll.ScrollChanged+=delegate{if(band!=null)DrawBand();};
        PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(!search.IsKeyboardFocusWithin&&(Keyboard.Modifiers&~ModifierKeys.Shift)==0)
                e.Handled=NavigateItems(e.Key,(Keyboard.Modifiers&ModifierKeys.Shift)!=0);
        };
    }
    internal bool CancelBand(){
        if(bandBase==null)return false;
        EndBand(false);return true;
    }
    void BeginBand(Point p,bool add){
        bandBase=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(add)bandBase.UnionWith(selected);
        bandStart=new Point(p.X,p.Y+scroll.VerticalOffset);
        UpdateHeader();
    }
    void TrackBand(Point p){
        bandPoint=p;
        if(band==null){
            if((new Point(p.X,p.Y+scroll.VerticalOffset)-bandStart).Length<=4)return;
            band=new Border{IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Left,
                VerticalAlignment=VerticalAlignment.Top,Background=UI.Paint("#628AFF",.24),
                BorderBrush=UI.Paint("#93B9FF"),BorderThickness=new Thickness(1)};
            body.Children.Add(band);
            if(bandScroll==null)bandScroll=UI.Timer(65,delegate{
                if(bandPoint.Y<18)scroll.LineUp();
                else if(bandPoint.Y>body.ActualHeight-18)scroll.LineDown();
            });
        }
        if(p.Y<18||p.Y>body.ActualHeight-18)bandScroll.Start();else bandScroll.Stop();
        DrawBand();
    }
    void DrawBand(){
        Point end=new Point(Math.Max(0,Math.Min(scroll.ViewportWidth,bandPoint.X)),
            Math.Max(0,Math.Min(body.ActualHeight,bandPoint.Y))+scroll.VerticalOffset);
        var rect=new Rect(bandStart,end);
        rect.Offset(0,-scroll.VerticalOffset);
        selected.Clear();selected.UnionWith(bandBase);
        foreach(var pair in tiles){
            var tile=pair.Value;
            if(tile.IsArrangeValid&&rect.IntersectsWith(new Rect(tile.TranslatePoint(new Point(),body),tile.RenderSize)))
                selected.Add(pair.Key);
        }
        rect.Intersect(new Rect(0,0,scroll.ViewportWidth,body.ActualHeight));
        if(!rect.IsEmpty){
            band.Margin=new Thickness(rect.X,rect.Y,0,0);band.Width=rect.Width;band.Height=rect.Height;
        }
        last=cursorIndex=shown.FindIndex(t=>selected.Contains(t.Path));
        Highlight();
    }
    void EndBand(bool click){
        if(bandBase==null)return;
        bandBase=null;
        if(bandScroll!=null)bandScroll.Stop();
        if(band!=null){body.Children.Remove(band);band=null;}
        else if(click)ClearSelection();
        if(IsMouseCaptured)ReleaseMouseCapture();
        UpdateHeader();
    }
}
}
