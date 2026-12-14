using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace DeskGrid {
// Blend with a tiny in-memory wallpaper sample. No screenshots or files are written.
static class Material {
    static BitmapSource small;
    static DateTime next;
    static string stamp;
    public static void Reset(){Frost.Reset();stamp=null;small=null;next=DateTime.MinValue;}
    static void Update(){
        if(Program.Test||DateTime.UtcNow<next)return;
        next=DateTime.UtcNow.AddSeconds(15);
        try{
            string path=Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop","WallPaper","") as string;
            if(string.IsNullOrEmpty(path)||path.StartsWith(@"\\")||!File.Exists(path)){small=null;stamp=null;return;}
            string id=path+File.GetLastWriteTimeUtc(path).Ticks;
            if(stamp==id)return;
            var pic=new BitmapImage();
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                pic.BeginInit();pic.DecodePixelWidth=48;pic.CacheOption=BitmapCacheOption.OnLoad;pic.StreamSource=file;pic.EndInit();
            }
            if(pic.PixelHeight>4096)throw new InvalidDataException();
            var data=new FormatConvertedBitmap(pic,PixelFormats.Bgra32,null,0);data.Freeze();small=data;stamp=id;
        }catch{small=null;stamp=null;}
    }
    public static Color Blend(Color tint,Color sample,double fraction){
        return Color.FromRgb((byte)(tint.R*(1-fraction)+sample.R*fraction),(byte)(tint.G*(1-fraction)+sample.G*fraction),(byte)(tint.B*(1-fraction)+sample.B*fraction));
    }
    static Color At(double x,double y,Rect work){
        var img=small;
        if(img==null)return Color.FromRgb(88,110,164);
        double fit=Math.Max(work.Width/img.PixelWidth,work.Height/img.PixelHeight);
        int cx=(int)((x-work.Left-work.Width/2)/fit+img.PixelWidth/2);
        int cy=(int)((y-work.Top-work.Height/2)/fit+img.PixelHeight/2);
        int left=Math.Max(0,Math.Min(img.PixelWidth-1,cx-4)),top=Math.Max(0,Math.Min(img.PixelHeight-1,cy-4));
        int width=Math.Min(img.PixelWidth-left,9),height=Math.Min(img.PixelHeight-top,9);
        var px=new byte[width*height*4];img.CopyPixels(new Int32Rect(left,top,width,height),px,4*width,0);
        int r=0,g=0,b=0;
        for(int j=0;j<px.Length;j+=4){b+=px[j];g+=px[j+1];r+=px[j+2];}
        return Color.FromRgb((byte)(r/(width*height)),(byte)(g/(width*height)),(byte)(b/(width*height)));
    }
    public static Brush Background(Box box,double actualHeight=0,double? top=null){
        if(box.Glass&&!SystemParameters.HighContrast){
            try{return Frost.Pane(box,actualHeight,top);}
            catch(Exception ex){Program.Log(ex);}
        }
        if(!box.Wallpaper)return UI.Paint(box.Color,box.Opacity/100);
        Update();
        Color baseColor=UI.Paint(box.Color).Color;
        var work=Win.Near(new Point(box.X+box.W/2,box.Y+box.H/2));
        Color start=Blend(baseColor,At(box.X,box.Y,work),.42);
        Color end=Blend(baseColor,At(box.X+box.W,box.Y+box.H,work),.26);
        var brush=new LinearGradientBrush(start,end,32){Opacity=box.Opacity/100};brush.Freeze();return brush;
    }
}

static class PortalCopy {
    public static string[] Plan(string folder,string[] files){
        if(!Directory.Exists(folder))throw new DirectoryNotFoundException("目标文件夹不可用。");
        string[] targets=new string[files.Length];
        var unique=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<files.Length;i++){
            var file=files[i];
            if(!File.Exists(file))throw new IOException("只支持复制普通文件。复制文件夹请使用资源管理器。");
            string target=Path.Combine(folder,Path.GetFileName(file));
            if(File.Exists(target)||Directory.Exists(target)||!unique.Add(target))throw new IOException("目标中有重名项目，未开始复制。\n"+target);
            targets[i]=target;
        }
        return targets;
    }
    public static void Execute(string[] files,string[] targets){
        for(int i=0;i<files.Length;i++)File.Copy(files[i],targets[i],false);
    }
}
}
