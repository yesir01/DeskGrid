using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskGrid {
// Blend with a tiny in-memory wallpaper sample. No screenshots or files are written.
static class Material {
    public static void Reset(){Frost.Reset();}
    public static Color Blend(Color tint,Color sample,double fraction){
        return Color.FromRgb((byte)(tint.R*(1-fraction)+sample.R*fraction),(byte)(tint.G*(1-fraction)+sample.G*fraction),(byte)(tint.B*(1-fraction)+sample.B*fraction));
    }
    static Color At(BitmapSource img,double x,double y,Rect work){
        if(img==null)return Color.FromRgb(88,110,164);
        int cx=(int)((x-work.Left)*img.PixelWidth/work.Width);
        int cy=(int)((y-work.Top)*img.PixelHeight/work.Height);
        int left=Math.Max(0,Math.Min(img.PixelWidth-1,cx-4)),top=Math.Max(0,Math.Min(img.PixelHeight-1,cy-4));
        int width=Math.Min(img.PixelWidth-left,9),height=Math.Min(img.PixelHeight-top,9);
        var px=new byte[width*height*4];img.CopyPixels(new Int32Rect(left,top,width,height),px,4*width,0);
        int r=0,g=0,b=0;
        for(int j=0;j<px.Length;j+=4){b+=px[j];g+=px[j+1];r+=px[j+2];}
        return Color.FromRgb((byte)(r/(width*height)),(byte)(g/(width*height)),(byte)(b/(width*height)));
    }
    public static Brush Background(Box box,double actualHeight=0,double? top=null,Frost.LivePane live=null){
        if(box.Glass&&!SystemParameters.HighContrast){
            try{return live==null?Frost.Pane(box,actualHeight,top):live.Get(box,actualHeight,top??box.Y);}
            catch(Exception ex){Program.Log(ex);}
        }
        if(!box.Wallpaper)return UI.Paint(box.Color,box.Opacity/100);
        Color baseColor=UI.Paint(box.Color).Color;
        Rect work;
        var img=Frost.SampleFor(box,out work);
        double y=top??box.Y;
        double sampleY=box.Hover?box.Y:y;
        Color start=Blend(baseColor,At(img,box.X,sampleY,work),.42);
        Color end=Blend(baseColor,At(img,box.X+box.W,sampleY+(!box.Hover&&actualHeight>0?actualHeight:box.H),work),.26);
        var brush=new LinearGradientBrush(start,end,32){Opacity=box.Opacity/100};
        if(box.Hover&&actualHeight>0)brush.RelativeTransform=Frost.LightAnchor(box,new Rect(box.X,y,box.W,actualHeight));
        brush.Freeze();return brush;
    }
}
}
