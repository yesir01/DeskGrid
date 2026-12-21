using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace DeskGrid {
static partial class Recycle {
    const string Preferred="Preferred DropEffect";
    internal static DataObject FileData(string[] paths,bool move){
        var data=new DataObject(DataFormats.FileDrop,paths);
        data.SetData(Preferred,new MemoryStream(BitConverter.GetBytes(move?2:1)),true);
        return data;
    }
    internal static bool IsMove(IDataObject data){
        try{
            object effect=data.GetData(Preferred,false)??data.GetData(Preferred,true);
            var bytes=effect as byte[];
            var stream=effect as Stream;
            if(stream!=null&&(!stream.CanSeek||stream.Length>=4)){
                long position=stream.CanSeek?stream.Position:0;
                try{
                    if(stream.CanSeek)stream.Position=0;
                    var buf=new byte[4];
                    for(int i=0;i<buf.Length;i++){
                        int value=stream.ReadByte();if(value<0)return false;
                        buf[i]=(byte)value;
                    }
                    bytes=buf;
                }finally{if(stream.CanSeek)stream.Position=position;}
            }
            return bytes!=null&&bytes.Length>=4&&BitConverter.ToInt32(bytes,0)==2;
        }catch{return false;}
    }
#if VERIFY
    internal static IDataObject TestClipboard;
    internal static void CheckFixture(string path){
        string home=Path.GetFullPath(Store.Home).TrimEnd('\\');
        string full=Path.GetFullPath(path).TrimEnd('\\');
        if(!full.StartsWith(home+"\\",StringComparison.OrdinalIgnoreCase))
            throw new IOException("验证路径超出测试目录。");
        string p=home;
        foreach(var segment in full.Substring(home.Length+1).Split('\\')){
            p=Path.Combine(p,segment);
            if((Directory.Exists(p)||File.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("验证目录不允许重解析点。");
        }
    }
    static void CheckTree(string path){
        CheckFixture(path);
        if(Directory.Exists(path))foreach(string child in Directory.EnumerateFileSystemEntries(path))CheckTree(child);
    }
#endif
    internal static bool CanMoveSource(string input,IEnumerable<string> roots){
        if(!Absolute(input))return false;
        string path=Path.GetFullPath(input).TrimEnd('\\');
        return path.Length>Path.GetPathRoot(path).TrimEnd('\\').Length&&path.IndexOf(':',2)<0&&!ProtectedPath(path,roots);
    }
    internal static void PutFiles(string[] paths,bool move,IEnumerable<string> roots){
        if(move&&paths.Any(p=>!CanMoveSource(p,roots)))throw new IOException("不能剪切桌面根目录、用户目录或程序所在目录。");
        if(paths.Length==0)return;
#if VERIFY
        TestClipboard=FileData(paths,move);
#else
        Clipboard.SetDataObject(FileData(paths,move),true);
#endif
    }
    static string[] ReadClipboard(out bool move){
        move=false;
        try{
#if VERIFY
            var data=TestClipboard;
#else
            var data=Clipboard.GetDataObject();
#endif
            if(data==null||(!data.GetDataPresent(DataFormats.FileDrop,true)&&!data.GetDataPresent(DataFormats.FileDrop,false)))return null;
            var paths=(data.GetData(DataFormats.FileDrop,true)??data.GetData(DataFormats.FileDrop,false)) as string[];
            if(paths==null||paths.Length==0)return null;
            foreach(var path in paths){
                if(!Absolute(path))return null;
#if VERIFY
                CheckFixture(path);
#endif
                if(!File.Exists(path)&&!Directory.Exists(path))return null;
            }
            move=IsMove(data);return paths;
        }catch{return null;}
    }
    static bool Absolute(string p){
        return !string.IsNullOrWhiteSpace(p)&&p.Length>=3&&
            ((char.IsLetter(p[0])&&p[1]==':'&&(p[2]=='\\'||p[2]=='/'))||
             (p.StartsWith(@"\\")&&p[2]!='?'&&p[2]!='.'));
    }
    internal static void AddPaste(ContextMenu menu,Board board,Shelf tab,string folder){
        var paste=UI.Item(menu,"粘贴",()=>UI.Try(()=>Paste(board,tab,folder)));
        bool move;
        paste.InputGestureText="Ctrl+V";paste.IsEnabled=ReadClipboard(out move)!=null;
    }
    static void ClearCutClipboard(){
#if VERIFY
        TestClipboard=null;
#else
        try{Clipboard.Clear();}catch{}
#endif
    }
    static bool IsDesktopDirectChild(string path,IEnumerable<string> roots){
        string parent=Path.GetDirectoryName(Path.GetFullPath(path).TrimEnd('\\'));
        return !string.IsNullOrEmpty(parent)&&roots.Any(r=>!string.IsNullOrEmpty(r)&&
            string.Equals(Path.GetFullPath(r).TrimEnd('\\'),parent.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase));
    }
    internal static void Paste(Board board,Shelf tab,string folder){
        bool move;
        var paths=ReadClipboard(out move);
        if(paths==null)return;
        var app=board.App;
        if(folder==null&&move&&tab!=null&&app.S.Manual.Contains(tab)){
            var normalized=paths.Select(p=>Path.GetFullPath(p).TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var local=normalized.Where(p=>IsDesktopDirectChild(p,app.Roots)&&CanMoveSource(p,app.Roots)).ToArray();
            var external=normalized.Except(local,StringComparer.OrdinalIgnoreCase).ToArray();
            if(local.Length>0){
                app.S.Pin(tab,local);
                app.Changed();
                if(external.Length==0){
                    ClearCutClipboard();
                    board.Banner("已移入「"+tab.Name+"」");
                    return;
                }
            }
            if(external.Length>0&&RunTransfer(board,external,app.Roots.First(),true,tab))ClearCutClipboard();
            return;
        }
        if(RunTransfer(board,paths,folder??app.Roots.First(),move,folder==null?tab:null)&&move)ClearCutClipboard();
    }
    internal static DragDropEffects DropEffect(string folder,string[] paths,DragDropKeyStates keys,DragDropEffects allowed){
        if(paths==null||paths.Length==0)return DragDropEffects.None;
        if((keys&DragDropKeyStates.ControlKey)!=0)return allowed&DragDropEffects.Copy;
        if((keys&DragDropKeyStates.ShiftKey)!=0)return allowed&DragDropEffects.Move;
        string root=Path.GetPathRoot(folder);
        if((allowed&DragDropEffects.Move)!=0&&paths.All(p=>Absolute(p)&&
            string.Equals(Path.GetPathRoot(p),root,StringComparison.OrdinalIgnoreCase)))return DragDropEffects.Move;
        return allowed&DragDropEffects.Copy;
    }
    internal static string[] TransferSources(string[] paths,string folder,bool move,IEnumerable<string> roots,out bool duplicate,bool unique=false){
        duplicate=false;
#if VERIFY
        CheckFixture(folder);
#endif
        if(!Directory.Exists(folder))throw new DirectoryNotFoundException("目标文件夹不可用。");
        var list=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var input in paths){
            if(!Absolute(input))throw new IOException("无效的文件路径。");
            var path=Path.GetFullPath(input).TrimEnd('\\');
#if VERIFY
            CheckFixture(path);
#endif
            if(path.Length<=Path.GetPathRoot(path).TrimEnd('\\').Length||path.IndexOf(':',2)>=0||
                (move&&ProtectedPath(path,roots)))
                throw new IOException("不能移动桌面根目录、用户目录或程序所在目录。");
            if(!File.Exists(path)&&!Directory.Exists(path))throw new IOException("项目已移动或不可用。\n"+path);
            var attr=File.GetAttributes(path);
            if(move&&(attr&FileAttributes.System)!=0&&(attr&FileAttributes.Directory)==0)throw new IOException("不能移动系统项目。");
            if(folder.StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase)||folder.Equals(path,StringComparison.OrdinalIgnoreCase))
                throw new IOException("不能将文件夹放入自身或其子文件夹。");
            var target=Path.Combine(folder,Path.GetFileName(path));
            if(path.Equals(target,StringComparison.OrdinalIgnoreCase)){
                if(move)continue;
                duplicate=true;
            }
#if VERIFY
            else if(!unique&&(File.Exists(target)||Directory.Exists(target)))throw new IOException("验证操作不能覆盖已有项目。");
#endif
            list.Add(path);
        }
        return list.Where(p=>!HasSelectedParent(p,list)).ToArray();
    }
    static bool HasSelectedParent(string path,HashSet<string> paths){
        for(string parent=Path.GetDirectoryName(path);!string.IsNullOrEmpty(parent);parent=Path.GetDirectoryName(parent))
            if(paths.Contains(parent))return true;
        return false;
    }
    // Finish on this STA before reporting a move to the OLE drag source.
    internal static bool RunTransfer(Board board,string[] paths,string folder,bool move,Shelf pin,bool unique=false){
        var app=board.App;
        if(app.Closing||app.Copies!=0||!Absolute(folder))return false;
        folder=Path.GetFullPath(folder);
        if(folder.Length>Path.GetPathRoot(folder).Length)folder=folder.TrimEnd('\\');
        bool duplicate;
        var sources=TransferSources(paths,folder,move,app.Roots,out duplicate,unique);
        if(sources.Length==0)return false;
        var results=new Guard(false);
        app.Copies++;
        try{
            bool done=Transfer(board.Handle,sources,folder,move,duplicate||unique,results);
            if(unique&&results.Created.Where(p=>string.Equals(Path.GetDirectoryName(p),folder,StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Count()<sources.Length)done=false;
            if(!done)board.Banner("操作取消或部分项目未完成");
            else board.Banner(move?"移动完成":"复制完成");
            return done&&results.Created.Count>0&&(!move||sources.All(Missing));
        }finally{
            app.Copies--;
            bool changed=move&&ForgetPins(app.S,sources.Where(Missing).ToArray());
            if(pin!=null&&app.S.Manual.Contains(pin)){
                var targets=results.Created.Where(p=>string.Equals(Path.GetDirectoryName(p),folder,
                    StringComparison.OrdinalIgnoreCase)).ToArray();
                if(targets.Length>0){app.S.Pin(pin,targets);changed=true;}
            }
            if(changed)app.Save();
            app.Scan();
        }
    }
}
}
