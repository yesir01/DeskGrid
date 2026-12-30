using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

namespace DeskGrid {
static class ShellMenu {
    internal static bool Requested(bool pressed,bool released){return pressed||released;}
    internal static bool Shift{get{return (Keyboard.Modifiers&ModifierKeys.Shift)!=0;}}
    [DllImport("user32.dll",SetLastError=true)]static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr hwnd,int flags);
    [DllImport("user32.dll")]static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")]static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")]static extern int GetMenuItemCount(IntPtr menu);
    [DllImport("user32.dll")]static extern bool EndMenu();
    [DllImport("user32.dll")]static extern int TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr owner,IntPtr param);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
    static extern void SHParseDisplayName(string path,IntPtr context,out IntPtr pidl,uint flags,out uint attributes);
    [DllImport("shell32.dll",ExactSpelling=true,PreserveSig=false)]
    static extern void SHCreateShellItemArrayFromIDLists(uint count,[In]IntPtr[] ids,out IShellItemArray array);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IShellItem item);

    // Delegate desktop backgrounds to Explorer, including its actual desktop
    // view, sort, display and personalization commands. Keep the icon list hidden.
    internal static IntPtr Position(int x,int y){return new IntPtr((y<<16)|(x&0xffff));}
    internal static bool Desktop(){
        IntPtr list=Win.IconList(),view=list==IntPtr.Zero?IntPtr.Zero:Win.GetParent(list);
        var pt=Forms.Cursor.Position;
        if(view==IntPtr.Zero||Win.Class(view)!="SHELLDLL_DefView")return false;
        // Explorer's XAML desktop menu dismisses when its owning top-level
        // window loses activation. Posting to a background DefView leaves
        // the popup stranded because the board never relinquished focus.
        IntPtr shell=GetAncestor(view,2);
        if(shell==IntPtr.Zero||!ActivateOwner(shell))return false;
        return PostMessage(view,0x7b,view,Position(pt.X,pt.Y));
    }
    static bool ActivateOwner(IntPtr window){
        return Win.GetForegroundWindow()==window||SetForegroundWindow(window);
    }

    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem {
        void BindToHandler(IntPtr ctx,ref Guid handler,ref Guid iid,out IContextMenu result);
    }
    [ComImport,Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemArray {
        void BindToHandler(IntPtr ctx,ref Guid handler,ref Guid iid,out IContextMenu result);
    }
    [ComImport,Guid("000214E4-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu {
        [PreserveSig]int QueryContextMenu(IntPtr menu,uint index,uint first,uint last,uint flags);
        [PreserveSig]int InvokeCommand(ref InvokeInfo info);
        [PreserveSig]int GetCommandString(UIntPtr id,uint flags,IntPtr reserved,IntPtr text,uint len);
    }
    [ComImport,Guid("000214F4-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu2 {
        void Query();void Invoke();void String();
        [PreserveSig]int HandleMenuMsg(uint msg,IntPtr w,IntPtr l);
    }
    [ComImport,Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu3 {
        void Query();void Invoke();void String();void HandleMenuMsg();
        [PreserveSig]int HandleMenuMsg2(uint msg,IntPtr w,IntPtr l,out IntPtr result);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct InvokeInfo {
        public int Size,Flags;
        public IntPtr Owner,Verb,Parameters;
        [MarshalAs(UnmanagedType.LPStr)]public string Directory;
        public int Show,HotKey;
        public IntPtr Icon,Title,VerbW,ParametersW;
        [MarshalAs(UnmanagedType.LPWStr)]public string DirectoryW;
        public IntPtr TitleW;
        public int X,Y;
    }
    static IContextMenu Bind(string[] paths,string folder){
        Guid iid=typeof(IContextMenu).GUID;
        IContextMenu context;
        if(paths==null){
            var id=typeof(IShellItem).GUID;
            IShellItem item;
            SHCreateItemFromParsingName(folder,IntPtr.Zero,ref id,out item);
            try{
                var view=new Guid("3981E226-F559-11D3-8E3A-00C04F6837D5");
                item.BindToHandler(IntPtr.Zero,ref view,ref iid,out context);
            }finally{Marshal.ReleaseComObject(item);}
        }else{
            var ids=new IntPtr[paths.Length];
            IShellItemArray items=null;
            try{
                for(int i=0;i<paths.Length;i++){
                    uint attributes;
                    SHParseDisplayName(paths[i],IntPtr.Zero,out ids[i],0,out attributes);
                }
                SHCreateShellItemArrayFromIDLists((uint)ids.Length,ids,out items);
                var ui=new Guid("3981E225-F559-11D3-8E3A-00C04F6837D5");
                items.BindToHandler(IntPtr.Zero,ref ui,ref iid,out context);
            }finally{
                if(items!=null)Marshal.ReleaseComObject(items);
                foreach(IntPtr id in ids)if(id!=IntPtr.Zero)Marshal.FreeCoTaskMem(id);
            }
        }
        return context;
    }
    internal static string[] MenuPaths(string[] paths,string primary){
        if(paths==null||paths.Length<2||
            !paths.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any())return paths;
        return new[]{paths.FirstOrDefault(p=>string.Equals(p,primary,StringComparison.OrdinalIgnoreCase))??paths[0]};
    }
    internal static int Show(IntPtr owner,string[] paths,string folder,bool inspect=false,string primary=null,Action<string> banner=null){
        var selection=MenuPaths(paths,primary);
        if(selection!=paths&&banner!=null)banner("所选项目位于不同文件夹，已为当前项打开系统菜单。");
        paths=selection;
        var point=Forms.Cursor.Position;
        var context=Bind(paths,folder);
        IntPtr menu=IntPtr.Zero;
        HwndSource source=null;
        HwndSourceHook hook=null;
        try{
            menu=CreatePopupMenu();
            if(menu==IntPtr.Zero)throw new InvalidOperationException("Windows 无法创建菜单。");
            // Extended verbs plus the item-view flag for files. Never set the
            // Shift flag on the chosen action just because the menu used Shift.
            int status=context.QueryContextMenu(menu,0,1,0x7fff,paths==null?0x100u:0x180u);
            Marshal.ThrowExceptionForHR(status);
            int count=GetMenuItemCount(menu);
            if(inspect)return count;
            if(count<1)throw new InvalidOperationException("Windows 没有返回可用的菜单项。");
            var three=context as IContextMenu3;
            var two=context as IContextMenu2;
            source=HwndSource.FromHwnd(owner);
            bool tracking=false;
            hook=delegate(IntPtr window,int msg,IntPtr w,IntPtr l,ref bool handled){
                // A native submenu is on our thread. Only an activation change
                // to a different application should cancel the whole chain.
                if(tracking&&msg==0x1c&&w==IntPtr.Zero)EndMenu();
                IntPtr result=IntPtr.Zero;
                if(msg==0x117||msg==0x120||((msg==0x2b||msg==0x2c)&&w==IntPtr.Zero)){
                    if(three!=null)handled=three.HandleMenuMsg2((uint)msg,w,l,out result)==0;
                    else if(two!=null&&msg!=0x120){
                        handled=two.HandleMenuMsg((uint)msg,w,l)==0;
                        if(handled&&msg!=0x117)result=new IntPtr(1);
                    }
                }
                return result;
            };
            source.AddHook(hook);
            if(!ActivateOwner(owner))return 0;
            int selected;
            var surface=source.RootVisual as System.Windows.UIElement;
            MouseButtonEventHandler outside=delegate{if(tracking)EndMenu();};
            if(surface!=null)surface.PreviewMouseDown+=outside;
            try{
                tracking=true;
                selected=TrackPopupMenuEx(menu,0x102,point.X,point.Y,owner,IntPtr.Zero);
            }finally{
                tracking=false;
                if(surface!=null)surface.PreviewMouseDown-=outside;
                PostMessage(owner,0,IntPtr.Zero,IntPtr.Zero);
            }
            if(!Program.Test&&selected>0&&selected<=0x7fff){
                IntPtr verb=new IntPtr(selected-1);
                string dir=paths==null?folder:Path.GetDirectoryName(paths[0]);
                var info=new InvokeInfo{Size=Marshal.SizeOf(typeof(InvokeInfo)),Flags=0x20004000,Owner=owner,
                    Verb=verb,VerbW=verb,Directory=dir,DirectoryW=dir,Show=1,X=point.X,Y=point.Y};
                int hr=context.InvokeCommand(ref info);
                if(hr!=unchecked((int)0x800704C7)&&hr!=unchecked((int)0x80004004))Marshal.ThrowExceptionForHR(hr);
            }
            return selected;
        }finally{
            if(source!=null&&hook!=null&&!source.IsDisposed)source.RemoveHook(hook);
            if(menu!=IntPtr.Zero)DestroyMenu(menu);
            Marshal.ReleaseComObject(context);
        }
    }
}
partial class Board {
    bool desktopShift;
    internal void NativeDesktop(){
        if(IsPeek)Peek(false);
        if(!ShellMenu.Desktop())Banner("无法打开 Windows 桌面菜单，请检查资源管理器。");
    }
}
partial class GroupView {
    bool pressedShift,nativeMenuOpen;
    bool NativeClick{get{return ShellMenu.Requested(pressedShift,ShellMenu.Shift);}}
    void NativeMenu(string[] paths,string primary=null){
        if(paths==null&&!Portal){board.NativeDesktop();return;}
        string folder=Portal?Folder:null;
        nativeMenuOpen=true;HoverMenu(true);
        try{
            if(ShellMenu.Show(board.Handle,paths,folder,false,primary,board.Banner)>0)app.Scan();
        }catch(Exception ex){
            board.Banner("无法使用 Windows 菜单  ·  "+ex.Message);
        }finally{nativeMenuOpen=false;HoverMenu(MenuOpen);}
    }
}
}
