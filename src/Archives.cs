using System;
using System.IO;
using System.Linq;
using System.IO.Compression;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace DeskGrid {
static class Archives {
    // Modern Windows ships libarchive. Use its streaming reader only; never
    // pass archive paths or link instructions to a native disk extractor.
    const string Library="archiveint.dll";
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Library)] static extern IntPtr archive_read_new();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Library)] static extern int archive_read_support_filter_all(IntPtr a);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Library)] static extern int archive_read_support_format_all(IntPtr a);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Library,CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int archive_read_open_filename_w(IntPtr a,string name,UIntPtr block);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Library)] static extern int archive_read_next_header(IntPtr a,out IntPtr item);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Library)] static extern IntPtr archive_entry_pathname_w(IntPtr item);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Library)] static extern int archive_entry_filetype(IntPtr item);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Library)] static extern IntPtr archive_entry_hardlink_w(IntPtr item);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Library)] static extern long archive_read_data(IntPtr a,[Out] byte[] buffer,UIntPtr size);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport(Library)] static extern int archive_read_free(IntPtr a);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name,uint access,int share,IntPtr security,int creation,int flags,IntPtr template);
    static FileStream Zone(string path,bool write){
        var h=CreateFile(path+":Zone.Identifier",write?0x40000000U:0x80000000U,7,IntPtr.Zero,write?2:3,0,IntPtr.Zero);
        if(h.IsInvalid){h.Dispose();if(write)throw new IOException("无法保留下载文件的来源标记。");return null;}
        return new FileStream(h,write?FileAccess.Write:FileAccess.Read);
    }
    internal static bool Supported(string ext){
        if(ext==".zip")return true;
        return (ext==".7z"||ext==".rar"||ext==".tar"||ext==".gz"||ext==".tgz"||ext==".xz"||ext==".bz2")&&
            File.Exists(Path.Combine(Environment.SystemDirectory,Library));
    }
    internal sealed class Output {
        internal readonly string Folder;
        internal readonly byte[] Buffer=new byte[65536];
        readonly FileStream zone;
        long bytes;
        int count;
        internal Output(string folder,FileStream mark){Folder=folder;zone=mark;}
        internal void Write(string name,bool directory,Func<int> read){
            if(++count>50000)throw new IOException("压缩包项目过多，请使用专用解压工具。");
            if(string.IsNullOrEmpty(name))throw new IOException("压缩包内文件名无效。");
            name=name.Replace('/','\\');
            while(name.StartsWith(".\\",StringComparison.Ordinal))name=name.Substring(2);
            if(directory&&(name==""||name=="."))return;
            if(directory)name=name.TrimEnd('\\');
            foreach(string part in name.Split('\\'))NewItems.CheckedName(part,"");
            string path=Path.GetFullPath(Path.Combine(Folder,name));
            if(!path.StartsWith(Folder+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException("压缩包路径超出目标目录。");
            Directory.CreateDirectory(directory?path:Path.GetDirectoryName(path));
            if(directory)return;
            using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                int n;
                while((n=read())>0){
                    bytes+=n;
                    if(bytes>8L*1024*1024*1024)throw new IOException("解压内容超过 8 GB，请使用专用解压工具。");
                    f.Write(Buffer,0,n);
                }
                if(n<0)throw InvalidArchive();
            }
            if(zone!=null)using(var dest=Zone(path,true)){zone.Position=0;zone.CopyTo(dest);}
        }
    }
    static IOException InvalidArchive(){return new IOException("压缩包损坏、已加密或格式不受支持。");}
    static void NativeRead(string source,Output files){
        var a=archive_read_new();
        if(a==IntPtr.Zero)throw InvalidArchive();
        try{
            archive_read_support_filter_all(a);archive_read_support_format_all(a);
            if(archive_read_open_filename_w(a,source,(UIntPtr)65536)!=0)throw InvalidArchive();
            for(;;){
                IntPtr entry;
                int result=archive_read_next_header(a,out entry);
                if(result==1)break;
                if(result!=0)throw InvalidArchive();
                int kind=archive_entry_filetype(entry);
                if((kind!=32768&&kind!=16384)||archive_entry_hardlink_w(entry)!=IntPtr.Zero)
                    throw new IOException("不支持解压链接或特殊设备。");
                files.Write(Marshal.PtrToStringUni(archive_entry_pathname_w(entry)),kind==16384,
                    ()=>checked((int)archive_read_data(a,files.Buffer,(UIntPtr)files.Buffer.Length)));
            }
        }finally{archive_read_free(a);}
    }
    static void ZipRead(string source,Output files){
        using(var input=File.OpenRead(source))
        using(var archive=new ZipArchive(input,ZipArchiveMode.Read)){
            foreach(var e in archive.Entries){
                if((e.ExternalAttributes>>16&0xf000)==0xa000)throw new IOException("不支持解压符号链接。");
                using(var stream=e.Open())files.Write(e.FullName,e.FullName.EndsWith("/")||e.FullName.EndsWith("\\"),
                    ()=>stream.Read(files.Buffer,0,files.Buffer.Length));
            }
        }
    }
    internal static void Extract(string source,string folder,List<string> created){
#if VERIFY
        Recycle.CheckFixture(source);Recycle.CheckFixture(folder);
#endif
        if(!Directory.Exists(folder))throw new DirectoryNotFoundException();
        Stage(folder,created,delegate(string stage){
            using(var zone=Zone(source,false)){
                var output=new Output(stage,zone);
                if(Path.GetExtension(source).Equals(".zip",StringComparison.OrdinalIgnoreCase))ZipRead(source,output);
                else NativeRead(source,output);
            }
        });
    }
    internal static void Stage(string folder,List<string> created,Action<string> populate){
#if VERIFY
        Recycle.CheckFixture(folder);
#endif
        var stage=NewItems.Create(folder,".DeskGrid-"+Guid.NewGuid().ToString("N"),NewItems.Kinds[0]);
        try{
            populate(stage);
            foreach(var item in Directory.GetFileSystemEntries(stage)){
                bool dir=Directory.Exists(item);
                string suffix=dir?"":Path.GetExtension(item),name=Path.GetFileName(item);
                string stem=name.Substring(0,name.Length-suffix.Length);
                string dest=Path.Combine(folder,name);
                for(int i=2;File.Exists(dest)||Directory.Exists(dest);i++)
                    dest=Path.Combine(folder,stem+" ("+i+")"+suffix);
                if(dir)Directory.Move(item,dest);else File.Move(item,dest);
                created.Add(dest);
            }
        }finally{
            try{Directory.Delete(stage,true);}catch(Exception ex){Program.Log(ex);}
        }
    }
    internal static void Start(Board board,Shelf tab,string current,string source){
        var app=board.App;
        if(app.Closing||app.Copies!=0){board.Banner("正在处理文件，请稍后再试");return;}
        string folder;
        try{folder=NewItems.Destination(app,tab,current);}
        catch(Exception ex){Program.Log(ex);if(!Program.Test)UI.Error(ex.Message);return;}
        var created=new List<string>();
        app.Copies++;
        board.Banner("正在解压…");
        Task.Run(()=>Extract(source,folder,created)).ContinueWith(task=>{
            Exception error=task.IsFaulted?task.Exception.GetBaseException():null;
            UI.Later(delegate{
                app.Copies--;
                if(app.Closing)return;
                if(created.Count!=0&&tab.Folder==""&&app.S.Manual.Contains(tab)){app.S.Pin(tab,created,0);app.Save();}
                app.Scan();board.Refresh();
                if(error!=null){Program.Log(error);if(!Program.Test)UI.Error("解压未完成\n"+error.Message);}
                else board.Banner("解压完成，共 "+created.Count+" 个顶层项目");
            });
        });
    }
}
}
