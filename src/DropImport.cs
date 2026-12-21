using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using OleData=System.Runtime.InteropServices.ComTypes.IDataObject;

namespace DeskGrid {
static partial class Recycle {
    internal static bool VirtualDrop(IDataObject data){
        return data.GetDataPresent("FileGroupDescriptorW",false)||data.GetDataPresent("FileGroupDescriptor",false)||
               data.GetDataPresent("Shell IDList Array",false);
    }
    internal static bool CanDrop(IDataObject data){
        try{return data.GetDataPresent(DataFormats.FileDrop)||VirtualDrop(data);}catch{return false;}
    }
    internal static bool ImportFiles(Board board,Shelf tab,string[] paths,bool replacePin=false){
        var app=board.App;
        if(app.Closing||app.Copies!=0)throw new IOException("正在处理其他文件，请稍后再试。");
        var folder=NewItems.Destination(app,tab,null);
        var local=paths.Where(p=>IsDesktopDirectChild(p,app.Roots)).ToArray();
        var external=paths.Except(local,StringComparer.OrdinalIgnoreCase).ToArray();
        if(local.Any(Missing))throw new IOException("桌面项目已移动或删除，请刷新后再试。");
        if(external.Length>0){
            if(!RunTransfer(board,external,folder,false,tab,true))throw new IOException("复制取消或仅部分完成。已复制的项目保留在桌面，原引用未移除。");
            if(replacePin){tab.Unpin(external);app.Save();app.Scan();}
        }
        if(local.Length>0){app.S.Pin(tab,local);app.Changed();}
        board.Banner(external.Length>0?"已复制到桌面并固定到分组":"已固定桌面项目");
        return local.Length+external.Length>0;
    }
    // Keep the drag source alive through PerformOperations. Let the shell
    // resolve ZIP namespace items and virtual streams before returning COPY.
    internal static void CopyVirtual(IntPtr owner,OleData data,string stage){
#if VERIFY
        CheckFixture(stage);
#endif
        var op=Operation();
        try{
            op.SetOwnerWindow(owner);
#if VERIFY
            op.SetOperationFlags(0x100000|0x400|0x10|4|8|0x2000);
#else
            op.SetOperationFlags(0x100000|8|0x2000);
#endif
            IntPtr dest=ShellItem(stage);
            try{
                IntPtr src=Marshal.GetComInterfaceForObject(data,typeof(OleData));
                try{op.CopyItems(src,dest);}finally{Marshal.Release(src);}
                op.PerformOperations();
                bool aborted;op.GetAnyOperationsAborted(out aborted);
                if(aborted)throw new IOException("已取消复制或部分项目未能解压。");
            }finally{Marshal.Release(dest);}
        }finally{Marshal.ReleaseComObject(op);}
    }
    internal static void ImportVirtual(Board board,Shelf tab,string current,OleData data){
        var app=board.App;
        if(app.Closing||app.Copies!=0)throw new IOException("正在处理其他文件，请稍后再试。");
        if(data==null)throw new IOException("拖放源没有提供可读取的内容，请先解压再拖入。");
        string folder=NewItems.Destination(app,tab,current);
        var created=new List<string>();
        app.Copies++;
        try{
            Archives.Stage(folder,created,delegate(string stage){
                var formats=data as IDataObject;
                if(formats!=null&&!formats.GetDataPresent("Shell IDList Array",false))
                    VirtualFiles.Extract(data,stage,formats.GetDataPresent("FileGroupDescriptorW",false));
                else CopyVirtual(board.Handle,data,stage);
                if(!Directory.EnumerateFileSystemEntries(stage).Any())throw new IOException("未读到压缩包内容，请先解压再拖入。");
            });
            board.Banner("已复制 "+created.Count+" 个项目到"+(tab.Folder==""?"桌面":"当前目录"));
        }finally{
            app.Copies--;
            if(created.Count>0&&app.S.Manual.Contains(tab)){app.S.Pin(tab,created);app.Save();}
            app.Scan();
        }
    }
}
}
