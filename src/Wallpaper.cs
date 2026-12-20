using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace DeskGrid {
static partial class Frost {
    internal enum Position { Center,Tile,Stretch,Fit,Fill,Span }
    [ComImport,Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")]
    class DesktopWallpaper {}
    [ComImport,Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper {
        void SetWallpaper(IntPtr monitor,IntPtr path);
        void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)]string monitor,[MarshalAs(UnmanagedType.LPWStr)]out string path);
        void GetMonitorDevicePathAt(uint i,[MarshalAs(UnmanagedType.LPWStr)]out string monitor);
        void GetMonitorDevicePathCount(out uint count);
        void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)]string monitor,out DesktopArea.Edges rect);
        void SetBackgroundColor(uint rgb);
        void GetBackgroundColor(out uint rgb);
        void SetPosition(Position position);
        void GetPosition(out Position position);
    }
    sealed class Picture {
        internal BitmapSource Image;
        internal Size Pixels;
        internal string Stamp;
    }
#if VERIFY
    static Picture fixture;
#endif
    static Dictionary<Rect,Picture> monitors=new Dictionary<Rect,Picture>();
    static DateTime next;
    static Position mode=Position.Fill;
    static Color desktop=Colors.Black;
    static int revision;
    static void Invalidate(){
        Journal.Count("Frost.Invalidate");
        revision++;cache.Clear();surfaces.Clear();
    }
    internal static string CacheSummary{
        get{return "显示器壁纸 "+monitors.Count+" 采样 "+surfaces.Count+" 模糊 "+cache.Count+" 版本 "+revision;}
    }
    public static void Reset(){
        Journal.Rate("frost.reset",2000,"Frost","重置壁纸与毛玻璃缓存");
        next=DateTime.MinValue;monitors.Clear();Invalidate();
#if VERIFY
        fixture=null;
#endif
    }
#if VERIFY
    internal static void UseFixture(BitmapSource bitmap){
        if(!Program.Test)throw new InvalidOperationException();
        Reset();mode=Position.Fill;
        if(bitmap!=null)fixture=new Picture{Image=bitmap,Pixels=new Size(bitmap.PixelWidth,bitmap.PixelHeight)};
    }
#endif
    static Position RegistryMode(string style,bool tiled){
        if(tiled)return Position.Tile;
        switch(style){
            case "0":return Position.Center;
            case "2":return Position.Stretch;
            case "6":return Position.Fit;
            case "22":return Position.Span;
            default:return Position.Fill;
        }
    }
    static List<Tuple<Rect,string>> ReadMonitors(ref Position position,ref Color background){
        var paths=new List<Tuple<Rect,string>>();
        IDesktopWallpaper shell=null;
        try{
            shell=(IDesktopWallpaper)new DesktopWallpaper();
            shell.GetPosition(out position);
            uint rgb;shell.GetBackgroundColor(out rgb);
            background=Color.FromRgb((byte)rgb,(byte)(rgb>>8),(byte)(rgb>>16));
            uint count;shell.GetMonitorDevicePathCount(out count);
            for(uint i=0;i<count;i++){
                try{
                    string monitor,path;DesktopArea.Edges bounds;
                    shell.GetMonitorDevicePathAt(i,out monitor);
                    shell.GetMonitorRECT(monitor,out bounds);
                    if(bounds.R<=bounds.L||bounds.B<=bounds.T)continue;
                    shell.GetWallpaper(monitor,out path);
                    paths.Add(Tuple.Create(DesktopArea.Logical(bounds.Rect),path));
                }catch(COMException){}catch(UnauthorizedAccessException){} // A monitor can disappear during enumeration.
            }
        }catch(COMException){}catch(InvalidCastException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}
        finally{if(shell!=null)Marshal.ReleaseComObject(shell);}
        return paths;
    }
    static Picture ReadPicture(string path,string stamp){
        Journal.Info("Frost","读取壁纸 "+path);
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            var frame=BitmapDecoder.Create(file,BitmapCreateOptions.DelayCreation|BitmapCreateOptions.IgnoreColorProfile,
                BitmapCacheOption.None).Frames[0];
            var pixels=new Size(frame.PixelWidth,frame.PixelHeight);
            file.Position=0;
            var pic=new BitmapImage();
            pic.BeginInit();
            if(pixels.Width>=pixels.Height)pic.DecodePixelWidth=(int)Math.Min(480,pixels.Width);
            else pic.DecodePixelHeight=(int)Math.Min(480,pixels.Height);
            pic.CacheOption=BitmapCacheOption.OnLoad;
            pic.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;pic.StreamSource=file;pic.EndInit();
            pic.Freeze();
            return new Picture{Image=pic,Pixels=pixels,Stamp=stamp};
        }
    }
    static Picture Resolve(string primary,string transcoded,string registered,IEnumerable<Picture> loaded){
        foreach(string path in new[]{primary,transcoded,registered}){
            if(string.IsNullOrWhiteSpace(path)||path.StartsWith(@"\\"))continue;
            try{
#if VERIFY
                Recycle.CheckFixture(path);
#endif
                if(!File.Exists(path))continue;
                string stamp=path+"|"+File.GetLastWriteTimeUtc(path).Ticks;
                var hit=loaded.FirstOrDefault(p=>p.Stamp==stamp);
                return hit??ReadPicture(path,stamp);
            }catch(Exception){ /* Spotlight and slideshow files can be mid-write. */ }
        }
        return null;
    }
    static void SetMonitors(IEnumerable<Rect> screens,List<Tuple<Rect,string>> reported,string transcoded,
        string registered,Position position,Color background){
        var orderedScreens=screens.OrderBy(s=>s.X).ThenBy(s=>s.Y).ToList();
        var orderedReported=reported.OrderBy(p=>p.Item1.X).ThenBy(p=>p.Item1.Y).ToList();
        var exact=new Dictionary<Rect,string>();
        foreach(var item in orderedReported)exact[item.Item1]=item.Item2;
        var fresh=new Dictionary<Rect,Picture>();
        for(int i=0;i<orderedScreens.Count;i++){
            var screen=orderedScreens[i];
            string path;
            if(!exact.TryGetValue(screen,out path)&&orderedReported.Count==orderedScreens.Count)
                path=orderedReported[i].Item2;
            var pic=Resolve(path,transcoded,registered,monitors.Values.Concat(fresh.Values));
            if(pic!=null)fresh[screen]=pic;
        }
        if(mode==position&&desktop==background&&fresh.Count==monitors.Count&&
            fresh.All(p=>monitors.ContainsKey(p.Key)&&monitors[p.Key]==p.Value))return;
        mode=position;desktop=background;monitors=fresh;Invalidate();
    }
    internal static void Recheck(){
        next=DateTime.MinValue;
        Update();
    }
    internal static void Update(){
        if(Program.Test||DateTime.UtcNow<next)return;
        next=DateTime.UtcNow.AddSeconds(15);
        var bg=System.Drawing.SystemColors.Desktop;
        var background=Color.FromRgb(bg.R,bg.G,bg.B);
        var position=Position.Fill;
        string registered=null;
        try{
            const string key=@"HKEY_CURRENT_USER\Control Panel\Desktop";
            registered=Registry.GetValue(key,"WallPaper","") as string;
            position=RegistryMode(Convert.ToString(Registry.GetValue(key,"WallpaperStyle","10")),
                Convert.ToString(Registry.GetValue(key,"TileWallpaper","0"))=="1");
        }catch(System.Security.SecurityException){}catch(IOException){}catch(UnauthorizedAccessException){}
        var paths=ReadMonitors(ref position,ref background);
        string transcoded=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Windows\Themes\TranscodedWallpaper");
        SetMonitors(Forms.Screen.AllScreens.Select(s=>DesktopArea.Logical(s.Bounds)),paths,transcoded,registered,position,background);
    }
    static Picture ForScreen(Rect screen){
#if VERIFY
        if(fixture!=null)return fixture;
#endif
        if(mode==Position.Span)return monitors.Values.FirstOrDefault();
        Picture found;return monitors.TryGetValue(screen,out found)?found:null;
    }
    static Rect Monitor(Box b){
        if(mode==Position.Span)return Win.Virtual;
        var pt=new System.Drawing.Point((int)((b.X+b.W*.5)*Win.Scale),(int)((b.Y+20)*Win.Scale));
        return DesktopArea.Logical(Forms.Screen.FromPoint(pt).Bounds);
    }
    public static bool UsesWallpaper{
        get{
#if VERIFY
            if(fixture!=null)return true;
#endif
            Update();return monitors.Count!=0;
        }
    }
    internal static BitmapSource SampleFor(Box b,out Rect screen){
        Update();screen=Monitor(b);
        return ForScreen(screen)==null?null:Surface(screen);
    }
    internal static int Revision{get{return revision;}}
}
}
