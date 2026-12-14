using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace DeskGrid {
static class Frost {
    // DWM provides the settings window backdrop. The desktop uses blurred
    // wallpaper pixels only, so unrelated application content is never sampled.
    [StructLayout(LayoutKind.Sequential)] struct Margins{public int L,R,T,B;}
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int val,int size);
    [DllImport("dwmapi.dll")]static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
    public static bool Acrylic(Window w){
        if(SystemParameters.HighContrast)return false;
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
    static BitmapSource source,noise;
    static DateTime next;
    static string stamp,mode="10";
    static Color desktop=Colors.Black;
    static readonly Dictionary<string,BitmapSource> cache=new Dictionary<string,BitmapSource>();
    static readonly Dictionary<string,BitmapSource> surfaces=new Dictionary<string,BitmapSource>();
    public static void Reset(){next=DateTime.MinValue;stamp=null;source=null;cache.Clear();surfaces.Clear();}
    internal static void UseFixture(BitmapSource bitmap){
        if(!Program.Test)throw new InvalidOperationException();
        Reset();source=bitmap;mode="10";
    }
    static void Update(){
        if(Program.Test||DateTime.UtcNow<next)return;
        next=DateTime.UtcNow.AddSeconds(15);
        try{
            var bg=System.Drawing.SystemColors.Desktop;desktop=Color.FromRgb(bg.R,bg.G,bg.B);
            const string key=@"HKEY_CURRENT_USER\Control Panel\Desktop";
            string path=Registry.GetValue(key,"WallPaper","") as string;
            string style=Convert.ToString(Registry.GetValue(key,"WallpaperStyle","10"));
            if(Convert.ToString(Registry.GetValue(key,"TileWallpaper","0"))=="1")style="tile";
            if(string.IsNullOrWhiteSpace(path)||path.StartsWith(@"\\")||!File.Exists(path)){
                if(source!=null){source=null;cache.Clear();surfaces.Clear();stamp=null;}
                return;
            }
            string id=path+"|"+File.GetLastWriteTimeUtc(path).Ticks+"|"+style;
            if(stamp==id)return;
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                var pic=new BitmapImage();
                pic.BeginInit();pic.DecodePixelWidth=720;pic.CacheOption=BitmapCacheOption.OnLoad;
                pic.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;pic.StreamSource=file;pic.EndInit();
                if(pic.PixelHeight>8192)throw new InvalidDataException();
                pic.Freeze();source=pic;
            }
            mode=style;stamp=id;cache.Clear();surfaces.Clear();
        }catch{source=null;cache.Clear();surfaces.Clear();stamp=null;}
    }
    static Rect Monitor(Box b){
        var pt=new System.Drawing.Point((int)((b.X+b.W*.5)*Win.Scale),(int)((b.Y+20)*Win.Scale));
        return mode=="22"?Win.Virtual:DesktopArea.Logical(Forms.Screen.FromPoint(pt).Bounds);
    }
    // Make a reduced-resolution copy of the wallpaper in screen coordinates.
    static BitmapSource Surface(Rect screen){
        double scale=Math.Min(.4,720/Math.Max(screen.Width,screen.Height));
        int w=Math.Max(1,(int)Math.Round(screen.Width*scale)),h=Math.Max(1,(int)Math.Round(screen.Height*scale));
        string key=w+"x"+h;
        BitmapSource found;
        if(surfaces.TryGetValue(key,out found))return found;
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen()){
            var bounds=new Rect(0,0,w,h);
            dc.DrawRectangle(new SolidColorBrush(desktop),null,bounds);
            if(source!=null){
                double zoom=mode=="6"?Math.Min((double)w/source.PixelWidth,(double)h/source.PixelHeight):
                    Math.Max((double)w/source.PixelWidth,(double)h/source.PixelHeight);
                double a=source.PixelWidth*zoom,b=source.PixelHeight*zoom;
                var dest=mode=="2"?bounds:new Rect((w-a)/2,(h-b)/2,a,b);
                dc.DrawImage(source,dest);
            }
        }
        var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        image.Render(v);image.Freeze();surfaces[key]=image;
        return image;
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
    internal static BitmapSource Blur(BitmapSource input,int radius){
        int w=input.PixelWidth,h=input.PixelHeight,stride=w*4;
        var a=new byte[h*stride];var b=new byte[a.Length];
        input.CopyPixels(a,stride,0);
        for(int pass=0;pass<3;pass++){
            Pass(a,b,w,h,4,stride,radius);Pass(b,a,h,w,stride,4,radius);
        }
        var result=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,a,stride);result.Freeze();return result;
    }
    static BitmapSource Blurred(Rect screen,int amount){
        var input=Surface(screen);
        int radius=Math.Max(1,(int)Math.Round(amount*input.PixelWidth/screen.Width));
        string key=input.PixelWidth+"x"+input.PixelHeight+"|"+radius;
        BitmapSource v;
        if(!cache.TryGetValue(key,out v)){
            v=Blur(input,radius);
            if(cache.Count>=12)cache.Remove(cache.Keys.First());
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
    static ImageBrush Crop(BitmapSource image,Rect screen,Rect box){
        return new ImageBrush(image){ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
            Viewbox=new Rect((box.X-screen.X)/screen.Width,(box.Y-screen.Y)/screen.Height,box.Width/screen.Width,box.Height/screen.Height),
            Stretch=Stretch.Fill};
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
    static void SolidLight(DrawingContext dc,Rect bounds,Box box){
        double spread=.42+box.Blur/66.0;
        var haze=new LinearGradientBrush(Color.FromRgb(77,93,120),Color.FromRgb(31,39,58),68);
        haze.Opacity=.82;dc.DrawRectangle(haze,null,bounds);
        var glow=new RadialGradientBrush(Color.FromArgb(128,179,207,249),Color.FromArgb(0,182,217,255)){
            Center=new Point(.14,-.18),GradientOrigin=new Point(.14,-.18),RadiusX=spread,RadiusY=.86*spread};
        dc.DrawRectangle(glow,null,bounds);
        var reflection=new RadialGradientBrush(Color.FromArgb(90,185,164,234),Color.FromArgb(0,182,152,243)){
            Center=new Point(1,1.1),GradientOrigin=new Point(1,1.1),RadiusX=.65*spread,RadiusY=spread};
        dc.DrawRectangle(reflection,null,bounds);
    }
    public static bool UsesWallpaper{get{Update();return source!=null;}}
    public static Brush Pane(Box box,double actualHeight,double? top){
        Update();
        var screen=Monitor(box);
        var rect=new Rect(box.X,top??box.Y,box.W,actualHeight>0?actualHeight:box.H);
        var local=new Rect(0,0,rect.Width,rect.Height);
        double opacity=box.Opacity/100;
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            if(source!=null)dc.DrawRectangle(Crop(Blurred(screen,box.Blur),screen,rect),null,local);
            else SolidLight(dc,local,box);
            // Keep icons and text on the separate sharp foreground layer.
            dc.DrawRectangle(UI.Paint(box.Color,(box.Light?.4:.21)+.43*opacity),null,local);
            if(!box.Light)dc.DrawRectangle(UI.Paint("#070E21",.10),null,local);
            var sheen=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(.65,1)};
            sheen.GradientStops.Add(new GradientStop(Color.FromArgb(box.Light?(byte)76:(byte)32,255,255,255),0));
            sheen.GradientStops.Add(new GradientStop(Color.FromArgb(5,247,251,255),.47));
            sheen.GradientStops.Add(new GradientStop(Color.FromArgb(23,9,18,48),1));
            dc.DrawRectangle(sheen,null,local);
            var grain=new ImageBrush(Grain()){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,72,72),Opacity=.032,Stretch=Stretch.Fill};
            dc.DrawRectangle(grain,null,local);
        }
        var brush=new DrawingBrush(group){Stretch=Stretch.Fill,Opacity=source==null?Math.Min(1,opacity*1.17):1-Math.Pow(1-opacity,2.35)};
        brush.Freeze();return brush;
    }
    public static Brush Preview(Rect screen,Rect area){
        Update();if(source==null)return new SolidColorBrush(desktop);
        return Crop(Surface(screen),screen,area);
    }
}
}
