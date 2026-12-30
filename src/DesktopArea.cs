using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using PixelRect=System.Drawing.Rectangle;

namespace DeskGrid {
// Native coordinates are always integral screen pixels. Convert only when
// crossing the boundary to WPF, including on screens left of the primary.
sealed class DesktopArea {
    [StructLayout(LayoutKind.Sequential)] internal struct Edges {
        public int L,T,R,B;
        public PixelRect Rect{get{return PixelRect.FromLTRB(L,T,R,B);}}
    }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo {
        public int Size;
        public Edges Screen,Work;
        public int Flags;
    }
    delegate bool MonitorProc(IntPtr h,IntPtr dc,IntPtr rect,IntPtr state);
    [DllImport("user32.dll")]static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,MonitorProc call,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetMonitorInfo(IntPtr h,ref MonitorInfo info);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    [DllImport("user32.dll")]internal static extern bool GetWindowRect(IntPtr hwnd,out Edges rect);
    [DllImport("user32.dll")]static extern int SetWindowRgn(IntPtr h,IntPtr region,bool paint);
    [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
    [DllImport("gdi32.dll")]static extern int CombineRgn(IntPtr result,IntPtr a,IntPtr b,int op);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
    public readonly PixelRect[] Parts;
    public readonly PixelRect Extent;
    public readonly string Signature;
    public static IEnumerable<PixelRect> Bars(){
        foreach(string cls in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
            IntPtr w=IntPtr.Zero;Edges r;
            while((w=FindWindowEx(IntPtr.Zero,w,cls,null))!=IntPtr.Zero)
                if(GetWindowRect(w,out r)&&r.R>r.L&&r.B>r.T)yield return r.Rect;
        }
    }
    internal static PixelRect Reserve(PixelRect screen,PixelRect work,IEnumerable<PixelRect> bars){
        int l=work.Left,t=work.Top,r=work.Right,b=work.Bottom;
        foreach(var bar in bars){
            // Reserve the bar's full thickness even when Explorer slides it
            // almost entirely out of view in auto-hide mode.
            if(!bar.IntersectsWith(screen))continue;
            if(bar.Width>=screen.Width*.65&&bar.Height<screen.Height/3){
                if(bar.Top<=screen.Top+2)t=Math.Max(t,screen.Top+bar.Height);
                else if(bar.Bottom>=screen.Bottom-2)b=Math.Min(b,screen.Bottom-bar.Height);
            }else if(bar.Height>=screen.Height*.65&&bar.Width<screen.Width/3){
                if(bar.Left<=screen.Left+2)l=Math.Max(l,screen.Left+bar.Width);
                else if(bar.Right>=screen.Right-2)r=Math.Min(r,screen.Right-bar.Width);
            }
        }
        // Keep a reveal strip if the shell has yet to recreate its auto-hide bar.
        if(work==screen){l=Math.Max(l,screen.Left+2);t=Math.Max(t,screen.Top+2);r=Math.Min(r,screen.Right-2);b=Math.Min(b,screen.Bottom-2);}
        return PixelRect.FromLTRB(l,t,r,b);
    }
    public DesktopArea(IEnumerable<PixelRect> parts){
        Parts=parts.Where(r=>r.Width>0&&r.Height>0).OrderBy(r=>r.X).ThenBy(r=>r.Y).ThenBy(r=>r.Width).ThenBy(r=>r.Height).ToArray();
        if(Parts.Length==0)throw new InvalidOperationException("没有可用的桌面工作区。");
        Extent=Parts.Aggregate(PixelRect.Union);
        Signature=Win.Scale.ToString("R",CultureInfo.InvariantCulture)+"|"+string.Join("|",Parts.Select(r=>
            string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3}",r.X,r.Y,r.Width,r.Height)));
    }
    public static DesktopArea Read(){
        var bars=Bars().ToArray();var parts=new List<PixelRect>();
        EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr h,IntPtr dc,IntPtr unused,IntPtr state){
            var data=new MonitorInfo{Size=Marshal.SizeOf(typeof(MonitorInfo))};
            if(GetMonitorInfo(h,ref data))parts.Add(Reserve(data.Screen.Rect,data.Work.Rect,bars));
            return true;
        },IntPtr.Zero);
        if(parts.Count==0){
            var primary=System.Windows.Forms.Screen.PrimaryScreen;
            if(primary!=null)parts.Add(primary.WorkingArea);
        }
        return new DesktopArea(parts);
    }
    public static Rect Logical(PixelRect p){
        double s=Win.Scale;return new Rect(p.Left/s,p.Top/s,p.Width/s,p.Height/s);
    }
    public Rect Closest(Point p){
        double x=p.X*Win.Scale,y=p.Y*Win.Scale;
        return Logical(Parts.OrderBy(a=>{
            double dx=Math.Max(0,Math.Max(a.Left-x,x-a.Right)),dy=Math.Max(0,Math.Max(a.Top-y,y-a.Bottom));
            return dx*dx+dy*dy;
        }).First());
    }
    public Geometry Clip(){
        var path=new GeometryGroup{FillRule=FillRule.Nonzero};
        foreach(var part in Parts){
            var local=part;local.Offset(-Extent.X,-Extent.Y);
            path.Children.Add(new RectangleGeometry(Logical(local)));
        }
        path.Freeze();return path;
    }
    public IntPtr Region(int x,int y){
        var union=CreateRectRgn(0,0,0,0);
        if(union==IntPtr.Zero)throw new InvalidOperationException("无法创建桌面区域。");
        try{
            foreach(var a in Parts){
                var piece=CreateRectRgn(a.Left-x,a.Top-y,a.Right-x,a.Bottom-y);
                if(piece==IntPtr.Zero)throw new InvalidOperationException("可用窗口区域不足。");
                try{if(CombineRgn(union,union,piece,2)==0)throw new InvalidOperationException("无法合并屏幕工作区。");}
                finally{DeleteObject(piece);}
            }
            return union;
        }catch{DeleteObject(union);throw;}
    }
    [DllImport("user32.dll")]static extern int GetWindowRgn(IntPtr hwnd,IntPtr region);
    [DllImport("gdi32.dll")]static extern bool EqualRgn(IntPtr a,IntPtr b);
    public void Apply(IntPtr h){
        if(h==IntPtr.Zero||Win.IsIconic(h))return;
        Edges actual;
        if(!GetWindowRect(h,out actual))return;
        Journal.Count("Area.Apply");
        if(actual.Rect!=Extent){
            Journal.Rate("area.move",5000,"Board","窗口位置 "+actual.Rect+" 与桌面区域 "+Extent+" 不一致，重新放置");
            Win.SetWindowPos(h,IntPtr.Zero,Extent.Left,Extent.Top,Extent.Width,Extent.Height,0x0014);
            if(!GetWindowRect(h,out actual))return;
        }
        var union=Region(actual.L,actual.T);
        // SetWindowRgn sends WM_WINDOWPOSCHANGED even when the shape is identical.
        // Read the real HWND region so external resets are still repaired.
        var current=CreateRectRgn(0,0,0,0);
        if(current!=IntPtr.Zero){
            try{
                if(GetWindowRgn(h,current)>0&&EqualRgn(current,union)){
                    DeleteObject(union);return;
                }
            }finally{DeleteObject(current);}
        }
        Journal.Count("Area.SetRegion");
        // Ownership transfers to the OS on success.
        if(SetWindowRgn(h,union,true)==0){DeleteObject(union);throw new InvalidOperationException("无法排除任务栏，桌面分区已停止。");}
    }
    public bool ContainsPixel(int x,int y){return Parts.Any(p=>p.Contains(x,y));}
}
}
