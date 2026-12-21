using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Linq;
using PixelRect=System.Drawing.Rectangle;
using PixelPoint=System.Drawing.Point;

namespace DeskGrid {
static partial class Verification {
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(PixelPoint p);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr window,int flags);
    [DllImport("user32.dll")]static extern int GetWindowRgn(IntPtr w,IntPtr r);
    [DllImport("gdi32.dll")]static extern bool PtInRegion(IntPtr r,int x,int y);
    [DllImport("gdi32.dll")]static extern bool RectInRegion(IntPtr r,ref DesktopArea.Edges bounds);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
    static List<PixelPoint> TaskbarPoints(){
        var pts=new List<PixelPoint>();
        foreach(var r in DesktopArea.Bars()){
            foreach(int k in new[]{2,10,24,38,50,62,76,90,98}){
                var p=r.Width>=r.Height?new PixelPoint(r.Left+r.Width*k/100,r.Top+r.Height/2):new PixelPoint(r.Left+r.Width/2,r.Top+r.Height*k/100);
                string cls=Win.Class(GetAncestor(WindowFromPoint(p),2));
                if(cls=="Shell_TrayWnd"||cls=="Shell_SecondaryTrayWnd")pts.Add(p);
            }
        }
        return pts;
    }
    static void CheckTaskbar(Board d,string phase,List<PixelPoint> pts){
        DesktopArea.Edges actual;
        Check(DesktopArea.GetWindowRect(d.Handle,out actual)&&actual.Rect==d.Area.Extent,phase+" physical HWND = "+actual.Rect);
        int positionCount=d.PositionEvents;
        d.Area.Apply(d.Handle);
        Check(d.PositionEvents==positionCount,phase+" unchanged native region skips reposition");
        bool safe=true;
        IntPtr reg=d.Area.Region(actual.L,actual.T);
        try{
            int shape=GetWindowRgn(d.Handle,reg);
            safe=shape>=2&&PtInRegion(reg,d.Area.Parts[0].Left-actual.L+10,d.Area.Parts[0].Top-actual.T+10);
            foreach(var bar in DesktopArea.Bars()){
                var b=new DesktopArea.Edges{L=bar.Left-actual.L,T=bar.Top-actual.T,R=bar.Right-actual.L,B=bar.Bottom-actual.T};
                safe&=!RectInRegion(reg,ref b);
            }
        }finally{DeleteObject(reg);}
        Check(safe,phase+" native input region excludes every shell taskbar");
        int hits=0,ignored=0;
        foreach(var p in pts){
            var top=GetAncestor(WindowFromPoint(p),2);
            var cls=Win.Class(top);
            if(top!=d.Handle&&(cls=="Shell_TrayWnd"||cls=="Shell_SecondaryTrayWnd"))hits++;
            var xy=new IntPtr(unchecked((p.Y<<16)|(p.X&65535)));
            if(SendMessage(d.Handle,0x84,IntPtr.Zero,xy)==new IntPtr(-1))ignored++;
        }
        if(pts.Count>0){
            Check(hits==pts.Count,phase+" WindowFromPoint routes "+hits+"/"+pts.Count+" samples to Explorer taskbar");
            Check(ignored==pts.Count,phase+" rejects "+ignored+"/"+pts.Count+" taskbar WM_NCHITTEST messages");
        }else report.Add("SKIP    No exposed taskbar to sample");
    }
    static void VerifyInput(Board d,List<PixelPoint> pts){
        foreach(var bar in DesktopArea.Bars())report.Add("Shell taskbar in pixels   "+bar+"   old virtual screen overlapped = "+System.Windows.Forms.SystemInformation.VirtualScreen.IntersectsWith(bar));
        CheckTaskbar(d,"Enabled",pts);
        var group=d.Layer.Children.OfType<GroupView>().First();
        var icon=Descend<Button>(group).First(btn=>Convert.ToString(btn.ToolTip)=="展开或收起");
        var dot=icon.TranslatePoint(new Point(icon.ActualWidth/2,icon.ActualHeight/2),d);
        var hit=d.InputHitTest(dot) as DependencyObject;
        Check(hit!=null&&(hit==icon||icon.IsAncestorOf(hit)),"WPF hit test reaches group button inside working area");
        IntPtr shell=Win.IconList();
        Window witness=null;
        if(shell!=IntPtr.Zero)shell=Win.GetParent(Win.GetParent(shell));
        else{
            witness=new Window{Width=40,Height=40};HideTestWindow(witness);d.Lower();
        }
        Win.SetWindowPos(d.Handle,IntPtr.Zero,0,0,0,0,0x13);Drain(40);
        int desktop=ZRank(shell),board=ZRank(d.Handle);
        IntPtr appWindow=witness==null?IntPtr.Zero:new System.Windows.Interop.WindowInteropHelper(witness).Handle;
        if(witness!=null)Check(d.IndependentSurface&&ZRank(appWindow)>=0&&board>ZRank(appWindow),"pre-Explorer fallback stays below an application after attempted raise");
        else Check(d.IndependentSurface&&board>=0&&board<desktop&&desktop-board<=8,"independent desktop stays above Explorer and below applications after attempted raise");
        d.Peek(true);Drain(80);CheckTaskbar(d,"Peek",pts);
        Check(d.IndependentSurface&&d.Topmost&&GetAncestor(d.Handle,2)==d.Handle,"peek keeps a separate presentation surface");
        d.Draw();Drain(80);CheckTaskbar(d,"Draw",pts);
        d.Peek(false);Drain(100);CheckTaskbar(d,"Restored",pts);
        if(witness!=null){
            Check(d.IndependentSurface&&ZRank(appWindow)>=0&&ZRank(d.Handle)>ZRank(appWindow),"return from peek restores pre-Explorer bottom placement");
            witness.Close();
        }else Check(d.IndependentSurface&&ZRank(d.Handle)<ZRank(shell),"return from peek restores independent desktop ordering");
        Check(!d.Topmost&&(Win.GetWindowLong(d.Handle,-20)&8)==0&&!d.IsMouseCaptureWithin,"exit Peek releases topmost and mouse capture");
        var left=new PixelRect(-1920,0,1920,1040);
        var right=new PixelRect(0,72,2560,1368);
        var screens=new DesktopArea(new[]{left,right});
        var region=screens.Region(-1920,0);
        try{
            Check(!PtInRegion(region,20,1050)&&PtInRegion(region,20,980)&&!PtInRegion(region,1940,10)&&PtInRegion(region,1940,100),
                "disjoint work areas clip top and bottom taskbars on offset monitors");
        }finally{DeleteObject(region);}
        var full=new PixelRect(0,0,1920,1080);
        Check(DesktopArea.Reserve(full,full,new[]{new PixelRect(0,1078,1920,48)}).Bottom==1032,"auto-hide bar keeps its full activation strip");
        Check(DesktopArea.Reserve(full,full,new[]{new PixelRect(0,0,64,1080)}).Left==64
            &&DesktopArea.Reserve(full,full,new[]{new PixelRect(1856,0,64,1080)}).Right==1856,"vertical taskbars both edges");
    }
}
}
