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
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
    [DllImport("kernel32.dll")] static extern bool K32GetProcessMemoryInfo(IntPtr process,ref ProcessMemoryCountersEx counters,uint size);
    [DllImport("user32.dll")] internal static extern uint GetGuiResources(IntPtr process,uint flags);
    // GetCurrentProcess returns a pseudo-handle. It never needs to be closed.
    internal static readonly IntPtr CurrentProcessHandle=GetCurrentProcess();
    internal static readonly uint CurrentProcessId=GetCurrentProcessId();
    [StructLayout(LayoutKind.Sequential)] struct ProcessMemoryCountersEx {
        public uint Size,PageFaultCount;
        public UIntPtr PeakWorkingSetSize,WorkingSetSize,QuotaPeakPagedPoolUsage,QuotaPagedPoolUsage,
            QuotaPeakNonPagedPoolUsage,QuotaNonPagedPoolUsage,PagefileUsage,PeakPagefileUsage,PrivateUsage;
    }
    static readonly uint counterSize=(uint)Marshal.SizeOf(typeof(ProcessMemoryCountersEx));
    internal static bool TryReadProcessMemory(out long privateBytes,out long workingSetBytes){
        var counters=new ProcessMemoryCountersEx{Size=counterSize};
        try{
            if(K32GetProcessMemoryInfo(CurrentProcessHandle,ref counters,counterSize)){
                privateBytes=(long)counters.PrivateUsage.ToUInt64();
                workingSetBytes=(long)counters.WorkingSetSize.ToUInt64();
                return true;
            }
        }catch(EntryPointNotFoundException){}
        try{
            using(var process=Process.GetCurrentProcess()){
                privateBytes=process.PrivateMemorySize64;
                workingSetBytes=process.WorkingSet64;
                return true;
            }
        }catch{privateBytes=workingSetBytes=0;return false;}
    }
    [DllImport("user32.dll",SetLastError=true)] internal static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient,ref Guid setting,uint flags);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool UnregisterPowerSettingNotification(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern bool GetUserObjectInformationW(IntPtr obj,int index,StringBuilder buffer,uint size,out uint needed);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    internal static bool IsInteractiveDesktopActive(){
        var desk=OpenInputDesktop(0,false,0x0001); // DESKTOP_READOBJECTS only
        if(desk==IntPtr.Zero)return false;
        try{
            var name=new StringBuilder(32);
            uint needed;
            return GetUserObjectInformationW(desk,2,name,(uint)name.Capacity*2,out needed)&&
                string.Equals(name.ToString(),"Default",StringComparison.OrdinalIgnoreCase);
        }finally{CloseDesktop(desk);}
    }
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
    public static void RefreshScale(int dpi=0){
        Scale=dpi>0?dpi/96.0:ReadScale();
    }
    static double ReadScale(){
        IntPtr dc=GetDC(IntPtr.Zero);
        if(dc==IntPtr.Zero)return Scale>0?Scale:1;
        try{
            int x=GetDeviceCaps(dc,88);
            return x>0?x/96.0:1;
        }finally{ReleaseDC(IntPtr.Zero,dc);}
    }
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
    [ComImport,Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink {}
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW {
        [PreserveSig]int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int capacity,IntPtr data,uint flags);
        void GetIDList(out IntPtr pidl);
        void SetIDList(IntPtr pidl);
        void GetDescription(IntPtr text,int capacity);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)]string text);
        void GetWorkingDirectory(IntPtr path,int capacity);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string path);
        void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder args,int capacity);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)]string args);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder file,int capacity,out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)]string file,int index);
        void SetRelativePath(IntPtr path,uint reserved);
        void Resolve(IntPtr hwnd,uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)]string path);
    }
    const int LinkLimit=2048;
    static readonly Dictionary<string,string> links=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    static readonly Queue<string> linkKeys=new Queue<string>();
    internal static bool TryLinkTarget(string path,DateTime modified,out string target){
        lock(links)return links.TryGetValue(path+"|"+modified.Ticks,out target);
    }
    internal static string LinkTarget(string path,DateTime modified){
        string key=path+"|"+modified.Ticks,target;
        lock(links)if(links.TryGetValue(key,out target))return target;
        // Never hold the cache lock over COM or disk I/O. Read the stored path only.
        object link=null;
        target=path;
        try{
            link=new ShellLink();
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(path,0);
            var buffer=new StringBuilder(32768);
            if(((IShellLinkW)link).GetPath(buffer,buffer.Capacity,IntPtr.Zero,4)==0&&buffer.Length!=0)
                target=buffer.ToString();
        }catch(COMException){}catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        finally{if(link!=null)Marshal.ReleaseComObject(link);}
        lock(links){
            string existing;
            if(links.TryGetValue(key,out existing))return existing;
            if(linkKeys.Count>=LinkLimit)links.Remove(linkKeys.Dequeue());
            linkKeys.Enqueue(key);links[key]=target;
        }
        return target;
    }
    [ComImport,Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IImageList {
        // Keep the native vtable order through GetIcon.
        void Add(IntPtr image,IntPtr mask,out int index);
        void ReplaceIcon(int index,IntPtr icon,out int result);
        void SetOverlayImage(int index,int overlay);
        void Replace(int index,IntPtr image,IntPtr mask);
        void AddMasked(IntPtr image,uint color,out int index);
        void Draw(IntPtr parameters);
        void Remove(int index);
        [PreserveSig]int GetIcon(int index,uint flags,out IntPtr icon);
    }
    [DllImport("shell32.dll")]static extern int SHGetImageList(int kind,ref Guid iid,out IImageList images);
    internal static int IconTier(double size){return size>56?4:size>36?2:0;}
    static BitmapSource BitmapIcon(IntPtr handle){
        if(handle==IntPtr.Zero)return null;
        var source=Imaging.CreateBitmapSourceFromHIcon(handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
        source.Freeze();return source;
    }
    static BitmapSource LargeIcon(string path,int tier){
        IImageList images=null;IntPtr handle=IntPtr.Zero;
        try{
            var info=new Info();
            if(SHGetFileInfo(path,0,ref info,Marshal.SizeOf(info),0x4000)==IntPtr.Zero)return null;
            Guid iid=typeof(IImageList).GUID;
            if(SHGetImageList(tier,ref iid,out images)!=0||images==null)return null;
            return images.GetIcon(info.Index,1,out handle)==0?BitmapIcon(handle):null;
        }catch{return null;}
        finally{
            if(handle!=IntPtr.Zero)DestroyIcon(handle);
            if(images!=null)Marshal.ReleaseComObject(images);
        }
    }
    public static BitmapSource IconFor(Entry e,double size=32){
        int tier=IconTier(size);
        if(tier!=0){
            var large=LargeIcon(e.Path,tier);
            if(large!=null)return large;
        }
        var info=new Info();
        try{
            if(SHGetFileInfo(e.Path,0,ref info,Marshal.SizeOf(info),0x100)==IntPtr.Zero)return null;
            return BitmapIcon(info.Icon);
        }catch{return null;}finally{if(info.Icon!=IntPtr.Zero)DestroyIcon(info.Icon);}
    }
    public static string PickFolder(){
        using(var dlg=new Forms.FolderBrowserDialog{Description="选择要在桌面上浏览的文件夹",ShowNewFolderButton=false}){
            return dlg.ShowDialog()==Forms.DialogResult.OK?dlg.SelectedPath:null;
        }
    }

}
sealed partial class IconBank {
    const int Limit=128,Trim=32;
    sealed class Cached {
        internal string Key;
        internal BitmapSource Icon;
        internal DateTime Expires;
    }
    sealed class Client {
        internal Action<BitmapSource> Next;
        internal Func<bool> Cancel;
        internal bool Stale{get{return Cancel!=null&&Cancel();}}
    }
    sealed class Job {
        internal Entry File;
        internal double Size;
        internal string Key;
        internal readonly ConcurrentQueue<Client> Clients=new ConcurrentQueue<Client>();
    }
    // Cache, recency and wait are owned by the dispatcher. Only job clients
    // cross threads. Cancellation predicates must read thread-safe state.
    readonly LinkedList<Cached> recency=new LinkedList<Cached>();
    readonly Dictionary<string,LinkedListNode<Cached>> cache=new Dictionary<string,LinkedListNode<Cached>>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Job> wait=new Dictionary<string,Job>(StringComparer.OrdinalIgnoreCase);
    readonly BlockingCollection<Job> jobs=new BlockingCollection<Job>();
    readonly Func<Entry,double,BitmapSource> extract=Win.IconFor;
    internal bool Loading{get{return wait.Count>0;}}
    internal int CachedCount{get{return cache.Count;}}
    internal int PendingCount{get{return wait.Count;}}
    public IconBank(){
        Thread worker=new Thread(Loop){IsBackground=true,Name="Shell icons"};
        worker.SetApartmentState(ApartmentState.STA);worker.Start();
    }
    internal void Stop(){jobs.CompleteAdding();wait.Clear();ClearCache();}
    internal void ClearCache(){cache.Clear();recency.Clear();}
    internal void TrimExpired(){
        var now=DateTime.UtcNow;
        var node=recency.First;
        while(node!=null){
            var next=node.Next;
            if(node.Value.Icon==null&&node.Value.Expires<=now){
                cache.Remove(node.Value.Key);
                recency.Remove(node);
            }
            node=next;
        }
    }
    // Copy the scaled pixels so a cached icon cannot retain its 256px shell bitmap.
    internal static BitmapSource CompactIcon(BitmapSource icon){
        if(icon==null||icon.PixelWidth<=128)return icon;
        try{
            double scale=128.0/icon.PixelWidth;
            var small=new TransformedBitmap(icon,new ScaleTransform(scale,scale));
            return Frost.FreezeCompact(small);
        }catch(Exception){return icon;}
    }
    void Loop(){
        foreach(Job job in jobs.GetConsumingEnumerable()){
            if(jobs.IsAddingCompleted)break;
            bool skip=job.Clients.All(c=>c.Stale);
            var icon=skip?null:CompactIcon(extract(job.File,job.Size));
            if(!skip)Journal.Count("Icon.Extract");
            var app=Application.Current;if(app==null||app.Dispatcher.HasShutdownStarted)break;
            app.Dispatcher.BeginInvoke(new Action(delegate{Deliver(job,icon,skip);}));
        }
    }
    static string Key(Entry e,double size){return e.Path+"|"+e.Modified.Ticks+"|"+Win.IconTier(size);}
    void Remember(string key,BitmapSource icon){
        var entry=new Cached{Key=key,Icon=icon,Expires=icon==null?DateTime.UtcNow.AddSeconds(60):DateTime.MaxValue};
        cache.Add(key,recency.AddLast(entry));
        if(cache.Count<=Limit)return;
        for(int i=0;i<Trim;i++){
            cache.Remove(recency.First.Value.Key);recency.RemoveFirst();
        }
    }
    bool Lookup(string key,out BitmapSource icon){
        icon=null;
        LinkedListNode<Cached> node;
        if(!cache.TryGetValue(key,out node))return false;
        recency.Remove(node);
        icon=node.Value.Icon;
        if(icon==null&&node.Value.Expires<=DateTime.UtcNow){cache.Remove(key);return false;}
        recency.AddLast(node);return true;
    }
    void Deliver(Job job,BitmapSource icon,bool skipped){
        if(jobs.IsAddingCompleted)return;
        // A new live client can join after the worker's cancellation snapshot.
        if(skipped&&job.Clients.Any(c=>!c.Stale)){jobs.Add(job);return;}
        wait.Remove(job.Key);
        if(skipped)return;
        Remember(job.Key,icon);
        if(icon!=null)foreach(var c in job.Clients)if(!c.Stale)c.Next(icon);
    }
    public void Get(Entry e,Action<BitmapSource> next,double size=32,Func<bool> cancel=null){
        if(jobs.IsAddingCompleted)return;
        string key=Key(e,size);
        BitmapSource icon;
        if(Lookup(key,out icon)){
            if(icon!=null&&(cancel==null||!cancel()))next(icon);
            return;
        }
        Job job;
        var client=new Client{Next=next,Cancel=cancel};
        if(wait.TryGetValue(key,out job)){job.Clients.Enqueue(client);return;}
        job=new Job{Key=key,File=e,Size=size};
        job.Clients.Enqueue(client);wait.Add(key,job);jobs.Add(job);
    }
}
}
