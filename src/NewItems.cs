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

    internal static string Name(string input,Kind kind){
        string stem=input.Trim();
        if(kind.Ext.Length>0&&stem.EndsWith(kind.Ext,StringComparison.OrdinalIgnoreCase))
            stem=stem.Substring(0,stem.Length-kind.Ext.Length);
        if(string.IsNullOrWhiteSpace(stem))throw new ArgumentException("请输入名称。");
        if(stem.IndexOfAny(Path.GetInvalidFileNameChars())>=0||stem.EndsWith(".")||stem.EndsWith(" "))
            throw new ArgumentException("名称不能包含路径或 \\ / : * ? \" < > |，结尾不能是点或空格。");
        if(Reserved.IsMatch(stem.Split('.')[0].TrimEnd()))throw new ArgumentException("这是 Windows 保留名称，请换一个名称。");
        if(stem.Length+kind.Ext.Length>255)throw new ArgumentException("名称太长，请缩短后再试。");
        return stem+kind.Ext;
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
        const string exists="此位置已有同名文件或文件夹，请换一个名称。";
        if(File.Exists(path)||Directory.Exists(path))throw new IOException(exists);
        if(kind.Ext==""){
            // CreateDirectoryW, unlike Directory.CreateDirectory, fails if a
            // competing process has just created the same folder.
            if(!CreateDirectory(path,IntPtr.Zero)){
                int code=Marshal.GetLastWin32Error();
                if(code==183||code==80)throw new IOException(exists);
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
        LoginFrame.Queue();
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
