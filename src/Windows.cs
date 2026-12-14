using System;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.IO;
using System.Threading;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using Forms=System.Windows.Forms;

namespace DeskGrid {
static partial class Win {
    public static string Exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int height,int flags);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h,int show);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr prev,string cls,string name);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr h,StringBuilder b,int n);
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback call,IntPtr param);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h,int index,int value);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc,int index);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path,uint attr,ref Info info,int cb,uint flags);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern bool SHObjectProperties(IntPtr owner,uint kind,string path,string page);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct Info {
        public IntPtr Icon;
        public int Index;
        public uint Attr;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)] public string Type;
    }
    delegate bool Callback(IntPtr hwnd,IntPtr arg);
    public static string Class(IntPtr h){StringBuilder b=new StringBuilder(128);GetClassName(h,b,128);return b.ToString();}
    public static IntPtr IconList(){
        IntPtr found=IntPtr.Zero;
        EnumWindows(delegate(IntPtr w,IntPtr p){
            string c=Class(w);
            if(c=="Progman"||c=="WorkerW"){
                IntPtr def=FindWindowEx(w,IntPtr.Zero,"SHELLDLL_DefView",null);
                if(def!=IntPtr.Zero)found=FindWindowEx(def,IntPtr.Zero,"SysListView32",null);
            }
            return found==IntPtr.Zero;
        },IntPtr.Zero);return found;
    }
    public static double Scale=ReadScale();
    static double ReadScale(){IntPtr dc=GetDC(IntPtr.Zero);int x=GetDeviceCaps(dc,88);ReleaseDC(IntPtr.Zero,dc);return x>0?x/96.0:1;}
    static Rect Dip(System.Drawing.Rectangle r){return new Rect(r.X/Scale,r.Y/Scale,r.Width/Scale,r.Height/Scale);}
    public static Rect Work{get{return Dip(Forms.Screen.PrimaryScreen.WorkingArea);}}
    public static Rect Virtual{get{return Dip(Forms.SystemInformation.VirtualScreen);}}
    public static Rect Near(Point p){return Dip(Forms.Screen.FromPoint(new System.Drawing.Point((int)(p.X*Scale),(int)(p.Y*Scale))).WorkingArea);}
    public static Rect AtCursor(){return Dip(Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea);}
    public static void Bottom(IntPtr h){
        if(h==IntPtr.Zero)return;
        if(IsIconic(h))ShowWindowAsync(h,4);
        SetWindowPos(h,new IntPtr(1),0,0,0,0,0x13);
    }
    public static void Open(string file){
        try{
            if(!Directory.Exists(file)&&!File.Exists(file))throw new FileNotFoundException("项目不存在或已移动",file);
            Process.Start(new ProcessStartInfo(file){UseShellExecute=true});
        }catch(Exception ex){UI.Error(ex.Message);}
    }
    public static void Locate(string path){
        try{Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+path+"\"");}
        catch(Exception ex){UI.Error(ex.Message);}
    }
    public static void Properties(string path){SHObjectProperties(IntPtr.Zero,2,path,null);}
    public static BitmapSource IconFor(Entry e){
        var info=new Info();
        try{
            if(SHGetFileInfo(e.Path,0,ref info,Marshal.SizeOf(info),0x100)==IntPtr.Zero||info.Icon==IntPtr.Zero)return null;
            BitmapSource source=Imaging.CreateBitmapSourceFromHIcon(info.Icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();return source;
        }catch{return null;}finally{if(info.Icon!=IntPtr.Zero)DestroyIcon(info.Icon);}
    }
    public static string PickFolder(){
        using(var dlg=new Forms.FolderBrowserDialog{Description="选择要在桌面上浏览的文件夹",ShowNewFolderButton=false}){
            return dlg.ShowDialog()==Forms.DialogResult.OK?dlg.SelectedPath:null;
        }
    }

}
class IconBank {
    readonly Dictionary<string,BitmapSource> cache=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,List<Action<BitmapSource>>> wait=new Dictionary<string,List<Action<BitmapSource>>>(StringComparer.OrdinalIgnoreCase);
    readonly BlockingCollection<Entry> jobs=new BlockingCollection<Entry>();
    internal bool Loading{get{return wait.Count>0;}}
    public IconBank(){
        Thread worker=new Thread(Loop){IsBackground=true,Name="Shell icons"};
        worker.SetApartmentState(ApartmentState.STA);worker.Start();
    }
    void Loop(){
        foreach(Entry e in jobs.GetConsumingEnumerable()){
            var icon=Win.IconFor(e);
            var app=Application.Current;if(app==null||app.Dispatcher.HasShutdownStarted)break;
            app.Dispatcher.BeginInvoke(new Action(delegate{Deliver(e,icon);}));
        }
    }
    string Key(Entry e){return e.Path+"|"+e.Modified.Ticks;}
    void Deliver(Entry e,BitmapSource icon){
        string key=Key(e);
        if(cache.Count>900)cache.Clear();
        if(icon!=null)cache[key]=icon;
        List<Action<BitmapSource>> actions;
        if(wait.TryGetValue(key,out actions)){
            wait.Remove(key);if(icon!=null)foreach(var a in actions)a(icon);
        }
    }
    public void Get(Entry e,Action<BitmapSource> next){
        string key=Key(e);
        BitmapSource icon;
        if(cache.TryGetValue(key,out icon)){next(icon);return;}
        List<Action<BitmapSource>> actions;
        if(wait.TryGetValue(key,out actions))actions.Add(next);
        else {wait[key]=new List<Action<BitmapSource>>{next};jobs.Add(e);}
    }
}
}
