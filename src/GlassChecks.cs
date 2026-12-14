using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Web.Script.Serialization;

namespace DeskGrid {
static partial class Verification {
    // An artificial backdrop keeps the test independent of the user's wallpaper.
    static BitmapSource Sample(){
        const int w=960,h=600;
        var v=new DrawingVisual();
        using(var dc=v.RenderOpen()){
            var gradient=new LinearGradientBrush{StartPoint=new Point(.18,0),EndPoint=new Point(.70,1)};
            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(14,56,116),0));
            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(102,142,227),.45));
            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(250,184,184),.85));
            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(255,202,162),1));
            dc.DrawRectangle(gradient,null,new Rect(0,0,w,h));
            dc.DrawEllipse(UI.Paint("#FFF1C2"),null,new Point(706,274),95,95);
            string[] ridges={"M0,330 Q120,175 245,332 Q358,420 497,332 Q637,250 720,370 Q830,257 960,301 L960,600 0,600 Z",
                "M0,386 C190,310 220,465 410,373 Q521,309 628,377 Q749,452 960,342 L960,600 0,600 Z",
                "M0,488 C250,308 310,554 497,454 Q690,338 960,427 L960,600 0,600 Z",
                "M0,530 C167,478 336,560 479,506 Q810,382 960,522 L960,600 0,600 Z"};
            string[] colors={"#A69AC9","#767ABD","#424F94","#212F6B"};
            for(int i=0;i<ridges.Length;i++)dc.DrawGeometry(UI.Paint(colors[i]),null,Geometry.Parse(ridges[i]));
        }
        var img=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        img.Render(v);img.Freeze();return img;
    }
    static void VerifyGlass(State original){
        string json=new JavaScriptSerializer().Serialize(original);
        string old=json.Replace("\"Glass\":true,","").Replace("\"Blur\":24,","");
        string name=Path.Combine(Root,"pre-1.1.json");
        File.WriteAllText(name,old);
        var loaded=Store.Read(name);
        Check(!old.Contains("\"Glass\"")&&!old.Contains("\"Blur\"")&&loaded.Groups.All(b=>b.Glass&&b.Blur==24),"legacy layouts default to frosted glass");
        Check(loaded.Groups.Zip(original.Groups,(oldBox,b)=>oldBox.X==b.X&&oldBox.Y==b.Y&&oldBox.W==b.W&&oldBox.H==b.H&&oldBox.Color==b.Color&&oldBox.Tab.Id==b.Tab.Id).All(v=>v),"legacy coordinates, colors and tab ids preserved");
        loaded.Groups[0].Glass=false;loaded.Groups[1].Blur=39;
        Store.Save(loaded,name);
        var back=Store.Read(name);
        Check(!back.Groups[0].Glass&&back.Groups[1].Blur==39,"per-group material persists");
        var line=new byte[64*16*4];
        for(int i=0;i<line.Length;i+=4)line[i]=line[i+1]=line[i+2]=(byte)(i%256>=128?255:0);
        var image=BitmapSource.Create(64,16,96,96,PixelFormats.Bgr32,null,line,256);
        var low=Frost.Blur(image,2);var high=Frost.Blur(image,7);
        byte[] a=new byte[line.Length],b2=new byte[line.Length];
        low.CopyPixels(a,256,0);high.CopyPixels(b2,256,0);
        Check(a[0]==0&&a[31*4]>0&&a[31*4]<128&&a[32*4]>127&&a[32*4]<255&&a[63*4]==255,"blur softens sharp boundaries with edge clamping");
        Check(b2[26*4]>a[26*4]&&b2[37*4]<a[37*4],"greater radius widens the transition");
        Frost.UseFixture(null);
        var basic=Material.Background(loaded.Groups[1]) as DrawingBrush;
        Check(!Frost.UsesWallpaper&&basic!=null&&basic.Opacity>.5&&basic.Opacity<1,"frosted lighting works without a wallpaper file");
        Frost.UseFixture(Sample());
        var test=Material.Background(loaded.Groups[1]) as DrawingBrush;
        Check(test!=null&&test.IsFrozen&&test.Drawing!=null,"frosted pane uses cached blurred wallpaper, tint and grain");
    }
    static void RenderGlass(Board board,string name="frosted"){
        var layer=board.Layer;var old=layer.Background;
        try{
            var screen=DesktopArea.Logical(System.Windows.Forms.Screen.PrimaryScreen.Bounds);
            layer.Background=Frost.Preview(screen,board.Bounds);layer.UpdateLayout();
            Render(layer,name,(int)board.Width,(int)board.Height);
        }finally{layer.Background=old;}
    }
}
}
