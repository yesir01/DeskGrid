using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DeskGrid {
// Use a Shell operation with recycling requested explicitly. Never retry with
// File.Delete, Directory.Delete, or a permanent Shell operation.
static partial class Recycle {
    [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation {
        void Advise(IntPtr sink,out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage(IntPtr message);
        void SetProgressDialog(IntPtr progress);
        void SetProperties(IntPtr properties);
        void SetOwnerWindow(IntPtr window);
        void ApplyPropertiesToItem(IntPtr item);
        void ApplyPropertiesToItems(IntPtr items);
        void RenameItem(IntPtr item,IntPtr name,IntPtr sink);
        void RenameItems(IntPtr items,IntPtr name);
        void MoveItem(IntPtr item,IntPtr folder,IntPtr name,[MarshalAs(UnmanagedType.Interface)] IProgress sink);
        void MoveItems(IntPtr items,IntPtr folder);
        void CopyItem(IntPtr item,IntPtr folder,IntPtr name,[MarshalAs(UnmanagedType.Interface)] IProgress sink);
        void CopyItems(IntPtr items,IntPtr folder);
        void DeleteItem(IntPtr item,[MarshalAs(UnmanagedType.Interface)] IProgress sink);
        void DeleteItems(IntPtr items);
        void NewItem(IntPtr folder,uint attr,IntPtr name,IntPtr template,IntPtr sink);
        void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
    }
    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem {
        void BindToHandler(IntPtr context,IntPtr handler,IntPtr iid,IntPtr result);
        void GetParent(out IntPtr parent);
        void GetDisplayName(uint format,[MarshalAs(UnmanagedType.LPWStr)]out string path);
    }
    [ComVisible(true),Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IProgress {
        void StartOperations();
        void FinishOperations(int hr);
        void PreRenameItem(uint f,IntPtr a,IntPtr b);
        void PostRenameItem(uint f,IntPtr a,IntPtr b,int hr,IntPtr c);
        void PreMoveItem(uint f,IntPtr a,IntPtr b,IntPtr c);
        void PostMoveItem(uint f,IntPtr a,IntPtr b,IntPtr c,int hr,IShellItem created);
        void PreCopyItem(uint f,IntPtr a,IntPtr b,IntPtr c);
        void PostCopyItem(uint f,IntPtr a,IntPtr b,IntPtr c,int hr,IShellItem created);
        [PreserveSig]int PreDeleteItem(uint flags,IntPtr item);
        void PostDeleteItem(uint flags,IntPtr item,int hr,IntPtr created);
        void PreNewItem(uint flags,IntPtr dir,IntPtr name);
        void PostNewItem(uint flags,IntPtr dir,IntPtr name,IntPtr template,uint attr,int hr,IntPtr result);
        void UpdateProgress(uint total,uint done);
        void ResetTimer();
        void PauseTimer();
        void ResumeTimer();
    }
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class Guard:IProgress {
        readonly bool recycleOnly;
        internal bool Refused;
        internal readonly List<string> Created=new List<string>();
        public Guard(bool recycleOnly=true){this.recycleOnly=recycleOnly;}
        void Record(int hr,IShellItem created){
            if(hr<0||created==null)return;
            try{
                string path;
                created.GetDisplayName(0x80058000,out path); // SIGDN_FILESYSPATH, including collision renames
                if(!string.IsNullOrEmpty(path))Created.Add(path);
            }catch(COMException){}
        }
        public int PreDeleteItem(uint flags,IntPtr item){
            if(!recycleOnly||(flags&0x80)!=0)return 0; // TSF_DELETE_RECYCLE_IF_POSSIBLE
            Refused=true;return unchecked((int)0x80004004);
        }
        public void PostDeleteItem(uint f,IntPtr a,int hr,IntPtr b){}
        public void StartOperations(){}
        public void FinishOperations(int hr){}
        public void PreRenameItem(uint f,IntPtr a,IntPtr b){}
        public void PostRenameItem(uint f,IntPtr a,IntPtr b,int hr,IntPtr c){}
        public void PreMoveItem(uint f,IntPtr a,IntPtr b,IntPtr c){}
        public void PostMoveItem(uint f,IntPtr a,IntPtr b,IntPtr c,int hr,IShellItem created){Record(hr,created);}
        public void PreCopyItem(uint f,IntPtr a,IntPtr b,IntPtr c){}
        public void PostCopyItem(uint f,IntPtr a,IntPtr b,IntPtr c,int hr,IShellItem created){Record(hr,created);}
        public void PreNewItem(uint f,IntPtr a,IntPtr b){}
        public void PostNewItem(uint f,IntPtr a,IntPtr b,IntPtr c,uint attr,int hr,IntPtr d){}
        public void UpdateProgress(uint total,uint done){}
        public void ResetTimer(){}
        public void PauseTimer(){}
        public void ResumeTimer(){}
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid iid,out IntPtr item);
    internal static bool ProtectedPath(string path,IEnumerable<string> roots){
        return roots.Concat(new[]{Store.Home,Win.Exe,Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)}).Any(p=>!string.IsNullOrEmpty(p)&&
            (p.Equals(path,StringComparison.OrdinalIgnoreCase)||p.StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase)));
    }
    internal static string[] Plan(IEnumerable<string> paths,IEnumerable<string> roots){
        var list=new List<string>();
        foreach(var input in paths){
            if(string.IsNullOrWhiteSpace(input)||!Path.IsPathRooted(input)||input.StartsWith(@"\\"))
                throw new IOException("仅支持移到本机回收站，已取消操作。");
            var path=Path.GetFullPath(input).TrimEnd('\\');
            var root=Path.GetPathRoot(path);
            if(path.Length<4||path.IndexOf(':',2)>=0||new DriveInfo(root).DriveType!=DriveType.Fixed)
                throw new IOException("此位置不支持安全回收，已取消操作。");
            if(ProtectedPath(path,roots))
                throw new IOException("不能删除桌面根目录、用户目录或程序所在目录。");
            var attr=File.GetAttributes(path);
            if((attr&FileAttributes.System)!=0)throw new IOException("无法回收系统项目。");
            if(!list.Contains(path,StringComparer.OrdinalIgnoreCase))list.Add(path);
        }
        return list.Where(p=>!list.Any(q=>p.StartsWith(q+"\\",StringComparison.OrdinalIgnoreCase))).ToArray();
    }
    static IFileOperation Operation(){
        return (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
    }
    static IntPtr ShellItem(string path){
        IntPtr item;
        Guid iid=typeof(IShellItem).GUID;
        SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item);
        return item;
    }
    internal static bool Transfer(IntPtr owner,string[] paths,string folder,bool move,bool duplicate,Guard results){
#if VERIFY
        CheckFixture(folder);
        foreach(var path in paths)CheckTree(path);
#endif
        var op=Operation();
        try{
            op.SetOwnerWindow(owner);
            const uint renameCollision=8,noConnected=0x2000;
#if VERIFY
            const uint flags=0x100000|0x400|0x10|4|renameCollision; // isolated, silent, fail on error, no Explorer undo records
#else
            const uint flags=0x20000000; // FOFX_ADDUNDORECORD
#endif
            op.SetOperationFlags(flags|noConnected|(duplicate?renameCollision:0));
            IntPtr dest=ShellItem(folder);
            try{
                foreach(string path in paths){
                    IntPtr item=ShellItem(path);
                    try{
                        if(move)op.MoveItem(item,dest,IntPtr.Zero,results);
                        else op.CopyItem(item,dest,IntPtr.Zero,results);
                    }finally{Marshal.Release(item);}
                }
            }finally{Marshal.Release(dest);}
            op.PerformOperations();
            bool aborted;op.GetAnyOperationsAborted(out aborted);
            return !aborted;
        }finally{Marshal.ReleaseComObject(op);}
    }
    internal static void Move(IntPtr owner,string[] paths){
        if(paths.Length==0)return;
        if(Program.Test&&paths.Any(p=>!p.StartsWith(Store.Home+"\\",StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException();
        var op=Operation();
        var guard=new Guard();
        try{
            op.SetOwnerWindow(owner);
            const uint recycle=0x80000,undo=0x20000000,stopOnError=0x100000,noErrors=0x400,warnPermanent=0x4000;
            op.SetOperationFlags(recycle|undo|stopOnError|noErrors|warnPermanent|0x10|4);
            foreach(var path in paths){
                IntPtr item=ShellItem(path);
                try{op.DeleteItem(item,guard);}finally{Marshal.Release(item);}
            }
            op.PerformOperations();
            bool aborted;op.GetAnyOperationsAborted(out aborted);
            if(guard.Refused||aborted||paths.Any(p=>Directory.Exists(p)||File.Exists(p)))
                throw new IOException("部分项目未移入回收站。请检查文件占用、权限与回收站设置。");
        }finally{Marshal.ReleaseComObject(op);}
    }
    internal static bool ForgetPins(State state,string[] removed){
        bool changed=false;
        foreach(var shelf in state.Manual)foreach(var list in new[]{shelf.Pins,shelf.Order})
            changed|=list.RemoveAll(p=>removed.Any(q=>string.Equals(q,p,StringComparison.OrdinalIgnoreCase)||
                p.StartsWith(q+"\\",StringComparison.OrdinalIgnoreCase)))>0;
        return changed;
    }
    internal static bool Missing(string path){
        try{File.GetAttributes(path);return false;}
        catch(FileNotFoundException){return true;}
        catch(DirectoryNotFoundException){return true;}
        catch{return false;}
    }
    internal static void Ask(Board board,string[] selection){
        var app=board.App;
        if(selection.Length==0||!app.Running||app.Closing)return;
        var paths=Plan(selection,app.Roots);
        var list=new ListBox{MaxHeight=205,MinHeight=42,BorderBrush=UI.Paint(UI.Line),Margin=new Thickness(0,9,0,9)};
        foreach(string p in paths){
            var label=UI.Para(p);label.Width=390;label.ToolTip=p;list.Items.Add(label);
        }
        string note=paths.Any(Directory.Exists)?"文件夹中的内容也会一起移入回收站。":"删除快捷方式不会删除它指向的文件。";
        var panel=UI.Stack(UI.Para("将从原位置移走以下项目，已固定的引用也会移除。"),list,UI.Para(note));
        if(!UI.Dialog("将 "+paths.Length+" 个项目移入回收站？",panel,()=>true,null,510,"移入回收站"))return;
        Plan(paths,app.Roots);
        try{
            Move(board.Handle,paths);
            board.Banner("已移入回收站  ·  "+paths.Length+" 个项目");
        }finally{
            var removed=paths.Where(Missing).ToArray();
            if(ForgetPins(app.S,removed))app.Save();
            app.Scan();
        }
    }
}
partial class GroupView {
    bool IsExternalPin(string path){
        return !Portal&&tab.Pins.Contains(path,StringComparer.OrdinalIgnoreCase)&&
            !app.Roots.Any(root=>string.Equals(root.TrimEnd(Path.DirectorySeparatorChar),Path.GetDirectoryName(path),StringComparison.OrdinalIgnoreCase));
    }
    void DeleteSelected(string[] paths){
        var source=tab;
        bool external=paths.Any(IsExternalPin);
        if(external&&!paths.All(IsExternalPin)){
            board.Banner("请分开选择桌面项目和外部固定项，以免误删原文件。");return;
        }
        UI.Later(()=>UI.Try(delegate{
            if(!external){Recycle.Ask(board,paths);return;}
            if(!app.Running||app.Closing||!app.S.Manual.Contains(source))return;
            var panel=UI.Stack(UI.Para("这些项目来自桌面以外的位置。只取消固定，不删除原文件。"),
                UI.Para(string.Join(Environment.NewLine,paths.Take(6))));
            if(!UI.Dialog("从分组移除 "+paths.Length+" 个项目？",panel,()=>true,null,510,"移除"))return;
            source.Unpin(paths);app.Changed();
        }));
    }
}
}
