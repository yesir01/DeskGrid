using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows.Controls;

namespace DeskGrid {
static partial class Win {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct StockIcon {
        public int Size;
        public IntPtr Icon;
        public int SystemIndex,Index;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Path;
    }
    [DllImport("shell32.dll")]static extern int SHGetStockIconInfo(int id,uint flags,ref StockIcon info);
    [DllImport("shell32.dll")]static extern int SHGetNameFromIDList(IntPtr pidl,uint format,[MarshalAs(UnmanagedType.LPWStr)]out string name);
#if !VERIFY
    [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
    static extern int SHEmptyRecycleBinW(IntPtr owner,string root,uint flags);
#endif
    internal static void EmptyRecycle(IntPtr owner){
#if !VERIFY
        int hr=SHEmptyRecycleBinW(owner,null,0);
        if(hr!=unchecked((int)0x800704C7))Marshal.ThrowExceptionForHR(hr);
#endif
    }
    const string RecycleShell="shell:RecycleBinFolder",RecycleId="::{645FF040-5081-101B-9F08-00AA002F954E}";
    internal static bool RecycleName(string text){
        if(string.IsNullOrEmpty(text))return false;
        string value=text.Trim().Trim('"').TrimEnd('\\');
        return value.Equals(RecycleShell,StringComparison.OrdinalIgnoreCase)||
            value.Equals(RecycleId,StringComparison.OrdinalIgnoreCase)||value.Equals("shell:"+RecycleId,StringComparison.OrdinalIgnoreCase);
    }
    internal static bool IsRecycle(Entry entry){
        if(RecycleName(entry.Path)||RecycleName(entry.Destination))return true;
        if(entry.Ext!=".lnk"||entry.Path.StartsWith(@"\\"))return false;
        object link=null;IntPtr pidl=IntPtr.Zero;
        try{
#if VERIFY
            Recycle.CheckFixture(entry.Path);
#endif
            link=new ShellLink();
            ((IPersistFile)link).Load(entry.Path,0);
            var shell=(IShellLinkW)link;
            var args=new StringBuilder(32768);
            shell.GetArguments(args,args.Capacity);
            if(args.ToString().Split(' ', ',').Any(RecycleName))return true;
            if(shell.GetPath(args,args.Capacity,IntPtr.Zero,4)==0&&RecycleName(args.ToString()))return true;
            shell.GetIDList(out pidl);
            string name;
            return pidl!=IntPtr.Zero&&SHGetNameFromIDList(pidl,0x80028000,out name)==0&&RecycleName(name);
        }catch(COMException){return false;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        finally{
            if(pidl!=IntPtr.Zero)Marshal.FreeCoTaskMem(pidl);
            if(link!=null)Marshal.ReleaseComObject(link);
        }
    }
    internal static void SystemMenu(ContextMenu menu,Board board,Shelf tab){
        var system=UI.Item(menu,"添加系统入口");
        foreach(var spec in new[]{
            Tuple.Create("此电脑","shell:MyComputerFolder",94),
            Tuple.Create("回收站",RecycleShell,31),
            Tuple.Create("控制面板","shell:ControlPanelFolder",106),
            Tuple.Create("个人文件夹","\""+Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)+"\"",96)
        }){
            UI.Item(system,spec.Item1,()=>UI.Try(delegate{
                var app=board.App;
                string path=Path.Combine(app.Roots.First(),spec.Item1+".lnk");
#if VERIFY
                Recycle.CheckFixture(path);
#endif
                if(!File.Exists(path))WriteSystemLink(path,spec.Item2,spec.Item3);
                if(tab!=null){app.S.Pin(tab,new[]{path});app.Save();}
                app.Scan();board.Banner("已添加 "+spec.Item1);
            }));
        }
    }
    static void WriteSystemLink(string path,string args,int icon){
        object link=new ShellLink();
        string temp=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N")+".lnk");
        try{
            var shell=(IShellLinkW)link;
            shell.SetPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"));
            shell.SetArguments(args);
            var info=new StockIcon{Size=Marshal.SizeOf(typeof(StockIcon))};
            if(SHGetStockIconInfo(icon,0,ref info)==0)shell.SetIconLocation(info.Path,info.Index);
            ((IPersistFile)link).Save(temp,true);
            try{File.Move(temp,path);}catch(IOException){if(!File.Exists(path))throw;}
        }finally{
            Marshal.ReleaseComObject(link);
            if(File.Exists(temp))File.Delete(temp);
        }
    }
}
}
