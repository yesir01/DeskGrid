using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DeskGrid {
// A short-lived, click-through first paint. Only DeskGrid's own group visuals
// ever enter the cache. Never copy pixels from the screen or other windows.
static class LoginFrame {
    internal static string Cache{get{return Path.Combine(Store.Home,"login-view.bin");}}
    const int Format=0x17444731,MaxBytes=40*1024*1024;
    static readonly object gate=new object();
    static int revision;
    static bool pending;
    internal static bool Pending{get{return pending;}}
    internal const int DelaySeconds=18;
    static DateTime due;
    static readonly List<IntPtr> windows=new List<IntPtr>();
    internal static bool Active{get{return windows.Count!=0;}}
    internal static void Forget(){
        if(Program.Test)return;
        pending=false;
        lock(gate){
            revision++;
            try{File.Delete(Cache);}catch(Exception ex){Program.Log(ex);}
        }
    }
    internal static void Queue(){
        if(Program.Test)return;
        pending=true;due=DateTime.UtcNow.AddSeconds(DelaySeconds);
    }
    internal static bool Eligible(Board b){
        return b!=null&&!b.S.Private&&!b.S.StartPeek&&b.S.HideNative&&!b.Hidden&&!b.Drawing&&!b.IsPeek&&
            !b.S.Visible.Any(g=>g.Private)&&b.S.Visible.Any()&&b.S.Visible.Count()<=64;
    }
    internal static void TrySave(Hub app,bool ending=false){
        if(Program.Test||!pending)return;
        var b=app.Desk;
        if(!ending){
            if(b!=null&&(b.Moving||b.Sizing!=null||b.IsMouseCaptureWithin||
                b.Layer.Children.OfType<GroupView>().Any(v=>v.InTransition||v.HoverOpen||v.IsMouseOver))){
                Queue();return;
            }
            if(DateTime.UtcNow<due)return;
        }
        if(!app.DirectEnabled||!Eligible(b)){Forget();return;}
        due=DateTime.UtcNow.AddSeconds(3);
        if(app.ReadingInitial||!b.DisplayReady||b.Moving||b.Sizing!=null||b.Chosen.Count!=0||
           b.Queries.Values.Any(q=>!string.IsNullOrEmpty(q))||b.Folders.Count>0||app.Icons.Loading||
           b.Layer.Children.OfType<GroupView>().Any(v=>v.InTransition||v.HoverOpen))return;
        pending=false;
        try{
            if(!File.Exists(Store.FileName))return;
            int version;
            lock(gate)version=++revision;
            byte[] bytes=Render(b);
            if(bytes==null)return;
            if(ending)WriteFrame(bytes,version);
            else Task.Run(()=>WriteFrame(bytes,version));
        }catch(Exception ex){Program.Log(ex);}
    }
    static void WriteFrame(byte[] bytes,int version){
        try{
            var encrypted=Encode(bytes);
            string temp=Cache+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllBytes(temp,encrypted);
                lock(gate){
                    if(revision!=version)return;
                    if(File.Exists(Cache))File.Replace(temp,Cache,null);
                    else File.Move(temp,Cache);
                }
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }catch(Exception ex){Program.Log(ex);}
    }
    static byte[] Fingerprint(){
        using(var hash=SHA256.Create())using(var source=File.OpenRead(Store.FileName)){
            if(source.Length>16777216)throw new InvalidDataException();
            return hash.ComputeHash(source);
        }
    }
    static int[] Screen(){
        return new[]{Win.GetSystemMetrics(76),Win.GetSystemMetrics(77),Win.GetSystemMetrics(78),
            Win.GetSystemMetrics(79),Win.GetSystemMetrics(80),(int)Math.Round(Win.Scale*96)};
    }
    internal static byte[] Render(Board b){
        if(!Eligible(b))return null;
        var views=b.Layer.Children.OfType<GroupView>().OrderBy(v=>System.Windows.Controls.Panel.GetZIndex(v)).ToList();
        if(views.Count!=b.S.Visible.Count())return null;
        // A high-DPI layout can be several megabytes. Size it once, then copy
        // each pane straight into the final frame. Do not grow/clone the stream.
        var fingerprint=Fingerprint();var screen=Screen();double scale=Win.Scale;
        int length=8+fingerprint.Length+screen.Length*sizeof(int);
        var tiles=new List<Int32Rect>(views.Count);
        foreach(var v in views){
            Rect box=v.OnScreen;
            int x=(int)Math.Round(box.X*scale),y=(int)Math.Round(box.Y*scale);
            int w=(int)Math.Round(v.ActualWidth*scale),h=(int)Math.Round(v.ActualHeight*scale);
            if(w<=0||h<=0||w>16384||h>16384||length+16+4L*w*h>MaxBytes)return null;
            length+=16+4*w*h;
            tiles.Add(new Int32Rect(x,y,w,h));
        }
        var frame=new byte[length];
        using(var stream=new MemoryStream(frame))using(var writer=new BinaryWriter(stream)){
            writer.Write(Format);writer.Write(fingerprint);
            foreach(int n in screen)writer.Write(n);
            writer.Write(views.Count);
            for(int i=0;i<views.Count;i++){
                var v=views[i];var tile=tiles[i];int w=tile.Width,h=tile.Height;
                var drawing=new DrawingVisual();
                using(var dc=drawing.RenderOpen()){
                    var area=new Rect(0,0,v.ActualWidth,v.ActualHeight);
                    var brush=new VisualBrush(v){AutoLayoutContent=false,Stretch=Stretch.Fill};
                    dc.DrawRectangle(brush,null,area);
                }
                var image=new RenderTargetBitmap(w,h,96*scale,96*scale,PixelFormats.Pbgra32);
                image.Render(drawing);
                writer.Write(tile.X);writer.Write(tile.Y);writer.Write(w);writer.Write(h);
                image.CopyPixels(frame,w*4,(int)stream.Position);
                stream.Position+=4*w*h;
            }
            return frame;
        }
    }
    internal static byte[] Encode(byte[] raw){
        using(var output=new MemoryStream()){
            using(var zip=new DeflateStream(output,CompressionLevel.Fastest,true))zip.Write(raw,0,raw.Length);
            return ProtectedData.Protect(output.ToArray(),null,DataProtectionScope.CurrentUser);
        }
    }
    internal static int Read(byte[] encrypted,bool show){
        byte[] data=ProtectedData.Unprotect(encrypted,null,DataProtectionScope.CurrentUser);
        using(var input=new MemoryStream(data))using(var zip=new DeflateStream(input,CompressionMode.Decompress))
        using(var reader=new BinaryReader(zip)){
            if(reader.ReadInt32()!=Format||!reader.ReadBytes(32).SequenceEqual(Fingerprint()))return 0;
            int[] geometry=Screen();
            foreach(var n in geometry)if(reader.ReadInt32()!=n)return 0;
            int count=reader.ReadInt32(),remaining=MaxBytes;
            if(count<1||count>64)return 0;
            for(int i=0;i<count;i++){
                int x=reader.ReadInt32(),y=reader.ReadInt32(),w=reader.ReadInt32(),h=reader.ReadInt32();
                if(w<=0||h<=0||w>16384||h>16384||4L*w*h>remaining||
                   x<geometry[0]||y<geometry[1]||(long)x+w>geometry[0]+geometry[2]||(long)y+h>geometry[1]+geometry[3]){
                    if(Program.Test)throw new InvalidDataException("bounds "+x+","+y+" "+w+"x"+h+" "+string.Join(",",geometry));
                    return 0;
                }
                int size=w*h*4;remaining-=size;
                byte[] pixels=reader.ReadBytes(size);
                if(pixels.Length!=size||pixels[(h/2*w+w/2)*4+3]==0){
                    if(Program.Test)throw new InvalidDataException("tile "+i+" pixels "+pixels.Length+"/"+size+" occupied "+pixels.Count(p=>p!=0)+" W/H "+w+"/"+h);
                    return 0;
                }
                if(show&&!Paint(x,y,w,h,pixels))return 0;
            }
            return count;
        }
    }
    internal static void Present(){
        if(Program.Test||!Win.DirectDesktop||!File.Exists(Cache)||!File.Exists(Store.FileName))return;
        try{
            if(new FileInfo(Cache).Length>MaxBytes+65536||Read(File.ReadAllBytes(Cache),true)==0)Close();
        }catch(Exception ex){Close();Program.Log(ex);}
    }
    internal static void Close(){
        foreach(var h in windows)DestroyWindow(h);
        windows.Clear();
    }

    [StructLayout(LayoutKind.Sequential)]struct Pair{public int X,Y;}
    [StructLayout(LayoutKind.Sequential)]struct BitmapInfo{
        public int Size,Width,Height;
        public short Planes,Bits;
        public int Compression,ImageSize,XPels,YPels,Used,Important;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowEx(int style,string cls,string name,int flags,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32.dll")]static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,int which);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,int which);
    [DllImport("user32.dll")]static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dest,ref Pair at,ref Pair size,IntPtr src,ref Pair origin,int key,ref int blend,int flags);
    [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,int type,out IntPtr bits,IntPtr section,int offset);
    [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
    static bool Paint(int x,int y,int w,int h,byte[] pixels){
        // No activation, taskbar button or input surface, even on a slow disk.
        const int exStyle=0x08000000|0x80000|0x80|0x20;
        IntPtr zero=IntPtr.Zero;
        IntPtr window=CreateWindowEx(exStyle,"STATIC","DeskGrid Login",int.MinValue,x,y,w,h,zero,zero,zero,zero);
        if(window==zero)return false;
        windows.Add(window);
        var at=new Pair{X=x,Y=y};var size=new Pair{X=w,Y=h};var origin=new Pair();
        var info=new BitmapInfo{Size=40,Width=w,Height=-h,Planes=1,Bits=32};
        IntPtr dc=CreateCompatibleDC(zero),bits,bitmap=zero,old=zero;
        if(dc==zero)return false;
        try{
            bitmap=CreateDIBSection(dc,ref info,0,out bits,zero,0);
            if(bitmap==zero||bits==zero)return false;
            Marshal.Copy(pixels,0,bits,pixels.Length);old=SelectObject(dc,bitmap);
            int blend=0x01ff0000;
            if(!UpdateLayeredWindow(window,zero,ref at,ref size,dc,ref origin,0,ref blend,2))return false;
            IntPtr list=Win.IconList(),shell=list==zero?zero:GetAncestor(list,2);
            IntPtr after=shell==zero?new IntPtr(1):GetWindow(shell,3);
            if(after==window)after=GetWindow(window,3);
            if(after!=zero&&(Win.GetWindowLong(after,-20)&8)!=0)after=zero;
            return Win.SetWindowPos(window,after,0,0,0,0,0x0053|0x0200);
        }finally{
            if(old!=zero)SelectObject(dc,old);
            if(bitmap!=zero)DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }
}
}
