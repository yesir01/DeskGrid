using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace DeskGrid {
static class NewItems {
    internal sealed class Kind {
        internal readonly string Label,Ext,Glyph,Color;
        internal Kind(string label,string ext,string glyph,string color){
            Label=label;Ext=ext;Glyph=glyph;Color=color;
        }
        internal string DefaultName{get{return "新建"+Label;}}
    }
    internal static readonly Kind[] Kinds={
        new Kind("文件夹","","\uE8B7","#C98A0A"),
        new Kind("文本文档",".txt","\uE8A5","#426D9E"),
        new Kind("Excel 工作簿",".xlsx","\uE80A","#187345"),
        new Kind("Word 文档",".docx","\uE8A5","#235EBC"),
        new Kind("PowerPoint 演示文稿",".pptx","\uE7F4","#CA502D"),
        new Kind("CSV 表格",".csv","\uE80A","#218060"),
        new Kind("Markdown 文档",".md","\uE943","#545B9E")
    };
    static readonly Regex Reserved=new Regex(@"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³]|CONIN\$|CONOUT\$)$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    [DllImport("kernel32.dll",EntryPoint="CreateDirectoryW",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern bool CreateDirectory(string path,IntPtr security);
    [DllImport("kernel32.dll",EntryPoint="MoveFileW",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern bool MoveFile(string source,string destination);
    const string Exists="此位置已有同名文件或文件夹，请换一个名称。";

    internal static string Name(string input,Kind kind){
        string stem=input.Trim();
        if(kind.Ext.Length>0&&stem.EndsWith(kind.Ext,StringComparison.OrdinalIgnoreCase))
            stem=stem.Substring(0,stem.Length-kind.Ext.Length);
        return CheckedName(stem,kind.Ext);
    }
    internal static string CheckedName(string stem,string suffix){
        if(string.IsNullOrWhiteSpace(stem))throw new ArgumentException("请输入名称。");
        if(stem.IndexOfAny(Path.GetInvalidFileNameChars())>=0||stem.EndsWith(".")||stem.EndsWith(" "))
            throw new ArgumentException("名称不能包含路径或 \\ / : * ? \" < > |，结尾不能是点或空格。");
        if(Reserved.IsMatch(stem.Split('.')[0].TrimEnd()))throw new ArgumentException("这是 Windows 保留名称，请换一个名称。");
        if(stem.Length+suffix.Length>255)throw new ArgumentException("名称太长，请缩短后再试。");
        return stem+suffix;
    }
    static string RenameSource(Hub app,Entry entry){
        string source=Path.GetFullPath(entry.Path).TrimEnd('\\');
        if(Path.GetDirectoryName(source)==null||Recycle.ProtectedPath(source,app.Roots))
            throw new IOException("不能重命名桌面根目录、用户目录或程序所在目录。");
        FileAttributes attr;
        try{attr=File.GetAttributes(source);}
        catch(FileNotFoundException){throw new IOException("找不到原文件，可能已被移动或被压缩软件清理。请刷新分组，或从压缩包重新拖入。");}
        catch(DirectoryNotFoundException){throw new IOException("原目录已不存在或暂时无法访问，请检查所在目录并刷新分组。");}
        catch(UnauthorizedAccessException){throw new IOException("没有读取此项目的权限，请检查所在文件夹的访问权限。");}
        if((attr&FileAttributes.System)!=0&&(attr&FileAttributes.Directory)==0)throw new IOException("不能重命名系统项目。");
        if(((attr&FileAttributes.Directory)!=0)!=entry.Dir)throw new IOException("项目已更改，请刷新后重试。");
        return source;
    }
    internal static string Rename(Hub app,Entry entry,string input){
        try{return RenameCore(app,entry,input);}
        catch(Exception ex){
            Journal.Warn("Rename","未完成 类型="+ex.GetType().Name+" HRESULT=0x"+ex.HResult.ToString("X8")+" 目录="+entry.Dir+" 名称长度="+(input??"").Length+" 原因="+ex.Message);
            throw;
        }
    }
    static string RenameCore(Hub app,Entry entry,string input){
        string source=RenameSource(app,entry);
        bool shortcut=entry.Ext==".lnk"||entry.Ext==".url";
        string suffix=shortcut?Path.GetExtension(entry.Name):"";
        if(shortcut&&input!=entry.Title&&input.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))
            input=input.Substring(0,input.Length-suffix.Length);
        string name=CheckedName(input,suffix);
        if(!entry.Dir&&!shortcut&&Path.GetFileNameWithoutExtension(name).Trim().Length==0)
            throw new ArgumentException("请输入扩展名前的文件名。");
        string target=Path.Combine(Path.GetDirectoryName(source),name);
        if(source==target)return source;

        if(!source.Equals(target,StringComparison.OrdinalIgnoreCase)&&(File.Exists(target)||Directory.Exists(target)))
            throw new IOException(Exists);
        // MoveFileW supports case-only directory renames and never replaces a competing target.
        if(!MoveFile(source,target)){
            int code=Marshal.GetLastWin32Error();
            if(code==183||code==80)throw new IOException(Exists);
            string reason;
            switch(code){
                case 2:case 3:reason="找不到原项目。请刷新分组，临时文件可能已被清理。";break;
                case 5:reason="访问被拒绝。请检查修改权限，并关闭正在使用该项目的程序。";break;
                case 32:case 33:reason="文件或文件夹正在被占用，请关闭使用它的程序后重试。";break;
                case 206:reason="完整路径过长，请缩短名称。";break;
                default:reason=new Win32Exception(code).Message;break;
            }
            throw new IOException(reason+"（Windows 错误 "+code+"）",new Win32Exception(code));
        }
        try{app.AfterRename(source,target,entry.Dir);}
        catch(Exception ex){Journal.Error("Rename.Refresh",ex);throw new IOException("磁盘上的名称已改为 "+name+"，但分组刷新失败，请按 F5 刷新。",ex);}
        Journal.Info("Rename","已完成 目录="+entry.Dir+" 仅大小写="+source.Equals(target,StringComparison.OrdinalIgnoreCase));
        return target;
    }
    internal static void AskRename(Hub app,Entry entry){
        if(app.Closing||!app.Running)return;
        string source;
        try{source=RenameSource(app,entry);}catch(Exception ex){Journal.Warn("Rename",ex.Message);throw;}
        var name=new TextBox{Text=entry.Title,MaxLength=255};
        var error=UI.Text("",12,"#AE2A2A");error.TextWrapping=TextWrapping.Wrap;error.Visibility=Visibility.Collapsed;
        name.TextChanged+=delegate{error.Visibility=Visibility.Collapsed;};
        name.Loaded+=delegate{
            name.Focus();
            int length=entry.Dir||entry.Title!=entry.Name?entry.Title.Length:Path.GetFileNameWithoutExtension(entry.Name).Length;
            name.Select(0,length>0?length:entry.Title.Length);
        };
        var fields=UI.Stack(name,error.Margin(0,6,0,0),UI.Para(Path.GetDirectoryName(source)).Margin(0,10,0,0));
        UI.Dialog(entry.Dir?"重命名文件夹":"重命名文件",fields,delegate{
            try{Rename(app,entry,name.Text);return true;}
            catch(Exception ex){error.Text=ex.Message;error.Visibility=Visibility.Visible;name.Focus();return false;}
        },app.Settings,450,"重命名");
    }
    internal static string Destination(Hub app,Shelf tab,string current){
        string directory=tab!=null&&tab.Folder!=""?current:app.Roots.FirstOrDefault();
        if(string.IsNullOrWhiteSpace(directory)||!Path.IsPathRooted(directory)||!Directory.Exists(directory))
            throw new DirectoryNotFoundException("目标目录不可用，请确认该文件夹仍然存在。");
        return Path.GetFullPath(directory);
    }
    internal static string Suggest(string directory,Kind kind){
        for(int n=1;n<10000;n++){
            string stem=kind.DefaultName+(n==1?"":" ("+n+")");
            string path=Path.Combine(directory,stem+kind.Ext);
            if(!File.Exists(path)&&!Directory.Exists(path))return stem;
        }
        return kind.DefaultName+" "+DateTime.Now.ToString("yyyyMMdd-HHmmss");
    }
    internal static string Create(string directory,string input,Kind kind){
        string path=Path.Combine(directory,Name(input,kind));
        if(File.Exists(path)||Directory.Exists(path))throw new IOException(Exists);
        if(kind.Ext==""){
            // CreateDirectoryW, unlike Directory.CreateDirectory, fails if a
            // competing process has just created the same folder.
            if(!CreateDirectory(path,IntPtr.Zero)){
                int code=Marshal.GetLastWin32Error();
                if(code==183||code==80)throw new IOException(Exists);
                throw new Win32Exception(code);
            }
        }else{
            byte[] data=BlankOffice.Build(kind.Ext);
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                stream.Write(data,0,data.Length);
            }
        }
        return path;
    }
    internal static void Register(Hub app,Shelf tab,string path){
        if(tab!=null&&tab.Folder==""&&app.S.Manual.Contains(tab)){
            app.S.Pin(tab,new[]{path},0);
            app.Save();
        }
        app.Scan();
    }
    internal static MenuItem Add(ContextMenu menu,Board board,Shelf tab,string current){
        var sub=UI.Item(menu,"新建",null,null,"\uE710");
        foreach(var kind in Kinds){
            var item=UI.Item(sub,kind.Label,()=>UI.Later(()=>UI.Try(()=>Ask(board,tab,current,kind))));
            item.Icon=UI.Glyph(kind.Glyph,15,kind.Color);
            item.InputGestureText=kind.Ext;
            if(kind.Ext=="")UI.Sep(sub);
        }
        return sub;
    }
    static void Ask(Board board,Shelf tab,string current,Kind kind){
        var app=board.App;
        if(app.Closing||!app.Running)return;
        string directory=Destination(app,tab,current);
        string path=null;
        bool pin=tab!=null&&tab.Folder=="";
        var name=new TextBox{Text=Suggest(directory,kind),MaxLength=255};
        var suffix=UI.Text(kind.Ext,13,UI.Blue,true).Margin(10,0,0,0);
        var row=UI.Dock(null,name,kind.Ext==""?null:suffix);
        var dest=UI.Para(directory);
        dest.ToolTip=directory;
        var error=UI.Text("",12,"#AE2A2A");
        error.TextWrapping=TextWrapping.Wrap;error.Visibility=Visibility.Collapsed;
        name.Loaded+=delegate{name.Focus();name.SelectAll();};
        name.TextChanged+=delegate{error.Visibility=Visibility.Collapsed;};
        var help=UI.Para(pin?"创建后固定到「"+tab.Name+"」":tab==null?"创建在桌面，按现有规则自动归类。":"创建在当前打开的文件夹中。");
        var fields=UI.Stack(row,error.Margin(0,6,0,0),help.Margin(0,10,0,0),dest);
        bool ok=UI.Dialog("新建"+kind.Label,fields,delegate{
            try{path=Create(directory,name.Text,kind);return true;}
            catch(Exception ex){
                error.Text=ex.Message;error.Visibility=Visibility.Visible;name.Focus();return false;
            }
        },null,450,"创建");
        if(!ok||path==null)return;
        Register(app,tab,path);
        board.Banner("已创建 "+Path.GetFileName(path)+(pin?"  ·  "+tab.Name:""));
    }
}
}
