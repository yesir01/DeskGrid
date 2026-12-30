using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace DeskGrid {
static partial class Frost {
    // DWM provides the settings window backdrop. The desktop uses blurred
    // wallpaper pixels only, so unrelated application content is never sampled.
    [StructLayout(LayoutKind.Sequential)] struct Margins{public int L,R,T,B;}
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int val,int size);
    [DllImport("dwmapi.dll")]static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
    public static bool Acrylic(Window w){
        if(SystemParameters.HighContrast)return false;
        // Mixing DWM Acrylic (DwmExtendFrameIntoClientArea(-1)) with a full-screen
        // WS_EX_LAYERED WPF Board in the same MediaContext triggers continuous WM_PAINT
        // storms and GDI DIBSection accumulation on Windows 11.
        if(Application.Current!=null&&Application.Current.Windows.OfType<Board>().Any(b=>b.AllowsTransparency))return false;
        try{
            IntPtr hwnd=new WindowInteropHelper(w).Handle;
            var src=HwndSource.FromHwnd(hwnd);
            if(src==null||src.CompositionTarget==null)return false;
            int type=3;
            if(DwmSetWindowAttribute(hwnd,38,ref type,4)!=0)return false;
            var margins=new Margins{L=-1,R=-1,T=-1,B=-1};
            if(DwmExtendFrameIntoClientArea(hwnd,ref margins)!=0)return false;
            w.Background=Brushes.Transparent;
            src.CompositionTarget.BackgroundColor=Colors.Transparent;
            return true;
        }catch{return false;}
    }
    static BitmapSource noise;
    static readonly Dictionary<Tuple<Rect,int>,BitmapSource> cache=new Dictionary<Tuple<Rect,int>,BitmapSource>();
    static readonly Dictionary<Rect,BitmapSource> surfaces=new Dictionary<Rect,BitmapSource>();
    static BitmapSource Surface(Rect screen){
        BitmapSource found;
        if(surfaces.TryGetValue(screen,out found))return found;
        double scale=Math.Min(.35,480/Math.Max(screen.Width,screen.Height));
        int w=Math.Max(1,(int)Math.Round(screen.Width*scale)),h=Math.Max(1,(int)Math.Round(screen.Height*scale));
        var picture=ForScreen(screen);
        var result=Surface(picture.Image,picture.Pixels,mode,desktop,w,h,scale/Win.Scale);
        surfaces[screen]=result;return result;
    }
    // Native pixel dimensions are independent of WPF DPI metadata and decode size.
    internal static BitmapSource Surface(BitmapSource image,Size pixels,Position position,Color background,
        int w,int h,double pixelScale){
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen()){
            var bounds=new Rect(0,0,w,h);
            dc.DrawRectangle(new SolidColorBrush(background),null,bounds);
            if(position==Position.Tile){
                var tile=new ImageBrush(image){TileMode=TileMode.Tile,Stretch=Stretch.Fill,
                    ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,pixels.Width*pixelScale,pixels.Height*pixelScale)};
                dc.DrawRectangle(tile,null,bounds);
            }else{
                double zoom=position==Position.Center?pixelScale:position==Position.Fit?
                    Math.Min(w/pixels.Width,h/pixels.Height):Math.Max(w/pixels.Width,h/pixels.Height);
                double a=pixels.Width*zoom,b=pixels.Height*zoom;
                dc.DrawImage(image,position==Position.Stretch?bounds:new Rect((w-a)/2,(h-b)/2,a,b));
            }
        }
        var result=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        Journal.Count("Frost.Surface");
        result.Render(v);return FreezeCompact(result);
    }
    // Keep only the pixels in long-lived caches, not the render target or source chain.
    internal static BitmapSource FreezeCompact(BitmapSource source){
        if(source==null)return null;
        if(source.Format!=PixelFormats.Pbgra32)source=new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0);
        int w=source.PixelWidth,h=source.PixelHeight,stride=checked(w*4);
        var pixels=new byte[checked(stride*h)];
        source.CopyPixels(pixels,stride,0);
        var result=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels,stride);
        result.Freeze();return result;
    }
    // Three horizontal/vertical box passes approximate a Gaussian. Sliding
    // sums and clamped edges keep cost independent of the chosen blur radius.
    static void Pass(byte[] src,byte[] dst,int length,int lines,int step,int pitch,int radius){
        int n=2*radius+1;
        for(int line=0;line<lines;line++){
            int start=line*pitch;
            for(int c=0;c<3;c++){
                int pos=start+c,sum=0;
                for(int k=-radius;k<=radius;k++)sum+=src[pos+Math.Min(length-1,Math.Max(0,k))*step];
                for(int i=0;i<length;i++){
                    dst[pos+i*step]=(byte)((sum+radius)/n);
                    sum+=src[pos+Math.Min(length-1,i+radius+1)*step]-src[pos+Math.Max(0,i-radius)*step];
                }
            }
        }
    }
    [ThreadStatic] static byte[] scratchA,scratchB;
    const int MaxScratch=2*1024*1024;
    internal static void ReleaseScratch(){scratchA=scratchB=null;}
    internal static BitmapSource Blur(BitmapSource input,int radius){
        int w=input.PixelWidth,h=input.PixelHeight,stride=w*4,len=h*stride;
        byte[] a,b;
        if(len<=MaxScratch){
            if(scratchA==null||scratchA.Length<len)scratchA=new byte[Math.Max(len,262144)];
            if(scratchB==null||scratchB.Length<len)scratchB=new byte[scratchA.Length];
            a=scratchA;b=scratchB;
        }else{
            a=new byte[len];b=new byte[len];
        }
        input.CopyPixels(new Int32Rect(0,0,w,h),a,stride,0);
        for(int pass=0;pass<3;pass++){
            Pass(a,b,w,h,4,stride,radius);Pass(b,a,h,w,stride,4,radius);
        }
        var result=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,a,stride);result.Freeze();return result;
    }
    static BitmapSource Blurred(Rect screen,int amount){
        var input=Surface(screen);
        int radius=Math.Max(1,(int)Math.Round(amount*input.PixelWidth/screen.Width));
        var key=Tuple.Create(screen,radius);
        BitmapSource v;
        if(!cache.TryGetValue(key,out v)){
            Journal.Count("Frost.Blur");
            v=Blur(input,radius);
            if(cache.Count>=6)cache.Remove(cache.Keys.First());
            cache[key]=v;
        }
        return v;
    }
    static BitmapSource Grain(){
        if(noise!=null)return noise;
        var data=new byte[96*96];new Random(2887).NextBytes(data);
        noise=BitmapSource.Create(96,96,96,96,PixelFormats.Gray8,null,data,96);
        noise.Freeze();return noise;
    }
    static Rect Viewbox(Rect screen,Rect box){
        return new Rect((box.X-screen.X)/screen.Width,(box.Y-screen.Y)/screen.Height,box.Width/screen.Width,box.Height/screen.Height);
    }
    static ImageBrush Crop(BitmapSource image,Rect screen,Rect box){
        return new ImageBrush(image){ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
            Viewbox=Viewbox(screen,box),Stretch=Stretch.Fill};
    }
    public static Brush Rim(){
        var rim=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(.76,1)};
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(165,255,255,255),0));
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(62,243,248,255),.38));
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(31,217,230,255),.72));
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(97,255,255,255),1));
        rim.Freeze();return rim;
    }
    // A solid desktop has no image detail to blur. Keep the desktop itself
    // transparent and draw gentle light diffusion only inside each pane.
    static void SolidLight(DrawingContext dc,Rect bounds,Box box,Transform anchor){
        double spread=.42+box.Blur/66.0;
        var haze=new LinearGradientBrush(Color.FromRgb(77,93,120),Color.FromRgb(31,39,58),68);
        haze.RelativeTransform=anchor;haze.Opacity=.82;dc.DrawRectangle(haze,null,bounds);
        var glow=new RadialGradientBrush(Color.FromArgb(128,179,207,249),Color.FromArgb(0,182,217,255)){
            Center=new Point(.14,-.18),GradientOrigin=new Point(.14,-.18),RadiusX=spread,RadiusY=.86*spread};
        glow.RelativeTransform=anchor;dc.DrawRectangle(glow,null,bounds);
        var reflection=new RadialGradientBrush(Color.FromArgb(90,185,164,234),Color.FromArgb(0,182,152,243)){
            Center=new Point(1,1.1),GradientOrigin=new Point(1,1.1),RadiusX=.65*spread,RadiusY=spread};
        reflection.RelativeTransform=anchor;dc.DrawRectangle(reflection,null,bounds);
    }
    public static Brush Pane(Box box,double actualHeight,double? top){
        Update();
        var rect=new Rect(box.X,top??box.Y,box.W,actualHeight>0?actualHeight:box.H);
        ImageBrush crop;
        var brush=BuildPane(box,rect,Monitor(box),out crop);
        brush.Freeze();return brush;
    }
    // Each live view owns its crop. All views share frozen wallpaper pixels.
    internal sealed class LivePane {
        DrawingBrush brush;
        ImageBrush crop;
        int version;
        Rect last,screen;
        double opacity,anchorY,anchorHeight;
        int blur;
        bool light;
        string color;
        internal Brush Get(Box box,double height,double top){
            Update();
            var rect=new Rect(box.X,top,box.W,height);
            var monitor=Monitor(box);
            if(brush==null||anchorY!=box.Y-top||anchorHeight!=box.H||version!=revision||last.Size!=rect.Size||opacity!=box.Opacity||
                blur!=box.Blur||light!=box.Light||color!=box.Color||screen!=monitor){
                screen=monitor;anchorY=box.Y-top;anchorHeight=box.H;
                brush=BuildPane(box,rect,screen,out crop);
                if(crop==null)brush.Freeze();
                version=revision;opacity=box.Opacity;blur=box.Blur;light=box.Light;color=box.Color;
            }else if(crop!=null&&last!=rect)crop.Viewbox=Viewbox(screen,rect);
            last=rect;return brush;
        }
    }
    internal static Transform LightAnchor(Box box,Rect rect){
        if(!box.Hover||rect.Height<=0)return Transform.Identity;
        double span=Math.Max(240,box.H);
        return new MatrixTransform(1,0,0,span/rect.Height,0,(box.Y-rect.Top-span*.2)/rect.Height);
    }
    static DrawingBrush BuildPane(Box box,Rect rect,Rect screen,out ImageBrush crop){
        Journal.Count("Frost.BuildPane");
        crop=ForScreen(screen)==null?null:Crop(Blurred(screen,box.Blur),screen,rect);
        var local=new Rect(0,0,rect.Width,rect.Height);
        double opacity=box.Opacity/100;
        // Anchor decorative gradients to the title instead of squeezing the
        // full pane lighting into 40 DIPs when a hover pane rolls up.
        var anchor=LightAnchor(box,rect);
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            if(crop!=null)dc.DrawRectangle(crop,null,local);
            else SolidLight(dc,local,box,anchor);
            // Keep icons and text on the separate sharp foreground layer.
            dc.DrawRectangle(UI.Paint(box.Color,(box.Light?.4:.21)+.43*opacity),null,local);
            if(!box.Light)dc.DrawRectangle(UI.Paint("#070E21",.10),null,local);
            var sheen=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(.65,1)};
            sheen.GradientStops.Add(new GradientStop(Color.FromArgb(box.Light?(byte)76:(byte)32,255,255,255),0));
            sheen.GradientStops.Add(new GradientStop(Color.FromArgb(5,247,251,255),.47));
            sheen.GradientStops.Add(new GradientStop(Color.FromArgb(23,9,18,48),1));
            sheen.RelativeTransform=anchor;dc.DrawRectangle(sheen,null,local);
            var grain=new ImageBrush(Grain()){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,72,72),Opacity=.032,Stretch=Stretch.Fill};
            dc.DrawRectangle(grain,null,local);
        }
        return new DrawingBrush(group){Stretch=Stretch.Fill,Opacity=crop==null?Math.Min(1,opacity*1.17):1-Math.Pow(1-opacity,2.35)};
    }
    public static Brush Preview(Rect screen,Rect area){
        Update();if(ForScreen(screen)==null)return new SolidColorBrush(desktop);
        return Crop(Surface(screen),screen,area);
    }
}
}
