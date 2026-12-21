using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Linq;
using System.Windows;
using OleData=System.Runtime.InteropServices.ComTypes.IDataObject;
namespace DeskGrid {
static partial class Verification {
    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ZipShellItem {
        void BindToHandler(IntPtr ctx,ref Guid handler,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out OleData data);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid iid,out ZipShellItem item);
    static void Deliver(Hub h,Shelf tab,IDataObject data){
        var box=h.S.Groups.First(g=>g.Tab==tab);
        var view=new GroupView(h.Desk,box);
        var args=(DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs),
            System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,null,
            new object[]{data,DragDropKeyStates.None,DragDropEffects.Copy|DragDropEffects.Link,view,new Point(4,4)},null);
        args.RoutedEvent=DragDrop.DropEvent;
        view.RaiseEvent(args);
        Check(args.Handled&&args.Effects==DragDropEffects.Copy,"actual WPF drop handler returns COPY");
    }
    static void ImportZipItem(Hub h,Shelf tab,string path){
        Guid iid=typeof(ZipShellItem).GUID,handler=new Guid("B8C0BD9F-ED24-455C-83E6-D5390C4FE8C4"),ole=typeof(OleData).GUID;
        ZipShellItem item;SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item);
        try{
            OleData data;item.BindToHandler(IntPtr.Zero,ref handler,ref ole,out data);
            try{
                var wrapped=new DataObject(data);
                Journal.Info("ZipTest",string.Join(",",wrapped.GetFormats(false)));
                Check(Recycle.VirtualDrop(wrapped),"Windows ZIP advertises virtual items");
                Deliver(h,tab,wrapped);
            }finally{Marshal.ReleaseComObject(data);}
        }finally{Marshal.ReleaseComObject(item);}
    }
    static void DropChecks(){
        string root=Directory.CreateDirectory(Path.Combine(Root,"drop")).FullName;
        string desktop=Directory.CreateDirectory(Path.Combine(root,"desktop")).FullName;
        var h=new Hub{S=State.Initial(Win.Work),Roots=new[]{desktop}};
        h.Desk=new Board(h){Opacity=0};
        try{
            var tab=h.S.Groups[2].Tab;
            string zip=Path.Combine(root,"测试.zip");
            using(var z=new ZipArchive(File.Create(zip),ZipArchiveMode.Create)){
                foreach(string name in new[]{"tables.sql","目录/内部/数据.txt","目录/空目录/"}){
                    var e=z.CreateEntry(name);
                    if(!name.EndsWith("/"))using(var w=new StreamWriter(e.Open()))w.Write("original");
                }
            }
            ImportZipItem(h,tab,Path.Combine(zip,"tables.sql"));
            ImportZipItem(h,tab,Path.Combine(zip,"目录"));
            Check(tab.Pins.Count==2&&File.ReadAllText(Path.Combine(desktop,"tables.sql"))=="original"&&
                File.ReadAllText(Path.Combine(desktop,@"目录\内部\数据.txt"))=="original"&&
                Directory.Exists(Path.Combine(desktop,@"目录\空目录"))&&File.Exists(zip),"ZIP file and folder copied with contents, empty folder and source preserved");
            var original=Path.Combine(desktop,"tables.sql");
            ImportZipItem(h,tab,Path.Combine(zip,"tables.sql"));
            Check(File.Exists(Path.Combine(desktop,"tables (2).sql"))&&tab.Pins.Contains(Path.Combine(desktop,"tables (2).sql")),"ZIP collision preserves both files");
            string outside=Directory.CreateDirectory(Path.Combine(root,"external")).FullName;
            string file=Path.Combine(outside,"tables.sql"),folder=Path.Combine(outside,"bundle");
            File.WriteAllText(file,"external");AddFiles(folder,new[]{"leaf.txt"});
            h.S.Pin(tab,new[]{file});
            Check(Recycle.ImportFiles(h.Desk,tab,new[]{file,folder},true),"external files and folders copied to desktop");
            string local=tab.Pins.Single(p=>File.Exists(p)&&File.ReadAllText(p)=="external");
            Check(Path.GetDirectoryName(local)==desktop&&File.ReadAllText(original)=="original"&&File.Exists(file)&&
                !tab.Pins.Contains(file)&&File.Exists(Path.Combine(desktop,@"bundle\leaf.txt"))&&File.Exists(Path.Combine(folder,"leaf.txt")),
                "same-name copy protects source and existing file, pins actual copy");
            int n=Directory.GetFileSystemEntries(desktop).Length;
            Check(Recycle.ImportFiles(h.Desk,tab,new[]{local})&&Directory.GetFileSystemEntries(desktop).Length==n,"desktop drag does not duplicate");
            var e1=new Entry(local);bool locked=false;
            using(var stream=File.Open(local,FileMode.Open,FileAccess.Read,FileShare.Read)){
                try{NewItems.Rename(h,e1,"新名字.sql");}catch(IOException ex){locked=ex.Message.Contains("占用")||ex.Message.Contains("拒绝");}
            }
            Check(locked&&File.Exists(local),"locked rename explains sharing failure and preserves source");
            string renamed=NewItems.Rename(h,e1,"新名字.sql");
            Check(File.Exists(renamed)&&tab.Pins.Contains(renamed)&&File.Exists(file),"retry after unlock renames only desktop copy");
            bool missing=false;try{NewItems.Rename(h,e1,"test.sql");}catch(IOException ex){missing=ex.Message.Contains("找不到");}
            Check(missing,"stale file rename explains missing source");
            var portal=h.S.Groups[0].Tab;
            portal.Folder=Path.Combine(desktop,"目录");
            h.Desk.Folders[portal.Id]=Path.Combine(portal.Folder,"内部");
            h.Desk.Back[portal.Id]=new System.Collections.Generic.Stack<string>(new[]{portal.Folder});
            string changed=NewItems.Rename(h,new Entry(portal.Folder),"新目录");
            Check(portal.Folder==changed&&h.Desk.Folders[portal.Id]==Path.Combine(changed,"内部")&&h.Desk.Back[portal.Id].Peek()==changed&&
                tab.Pins.Contains(changed),"directory rename remaps portal, navigation history and pinned root");
            var packet=new DataObject();
            var header=new byte[596];
            BitConverter.GetBytes(1).CopyTo(header,0);
            BitConverter.GetBytes(0x44).CopyTo(header,4);
            BitConverter.GetBytes(128).CopyTo(header,40);
            BitConverter.GetBytes(6).CopyTo(header,72);
            System.Text.Encoding.Unicode.GetBytes("virtual.txt").CopyTo(header,76);
            packet.SetData("FileGroupDescriptorW",new MemoryStream(header),false);
            packet.SetData("FileContents",new MemoryStream(System.Text.Encoding.ASCII.GetBytes("stream")),false);
            Deliver(h,tab,packet);
            Check(File.ReadAllText(Path.Combine(desktop,"virtual.txt"))=="stream","stream-only virtual file");
            string scratch=Path.Combine(outside,"sample.sql");
            File.WriteAllText(scratch,"temp");
            Deliver(h,tab,new DataObject(DataFormats.FileDrop,new[]{scratch}));
            File.Delete(scratch);
            Check(File.ReadAllText(Path.Combine(desktop,"sample.sql"))=="temp"&&tab.Pins.Contains(Path.Combine(desktop,"sample.sql")),"dragged files survive source temp cleanup");
            Array.Clear(header,76,520);
            System.Text.Encoding.Unicode.GetBytes(@"..\escape.txt").CopyTo(header,76);
            var invalid=new DataObject();
            invalid.SetData("FileGroupDescriptorW",new MemoryStream(header),false);
            invalid.SetData("FileContents",new MemoryStream(new byte[6]),false);
            bool blocked=false;
            try{Recycle.ImportVirtual(h.Desk,tab,null,(OleData)invalid);}catch(ArgumentException){blocked=true;}catch(IOException){blocked=true;}
            Check(blocked&&!File.Exists(Path.Combine(desktop,"escape.txt"))&&Directory.GetDirectories(desktop,".DeskGrid-*").Length==0,"unsafe virtual path rejected and staging cleaned");
        }finally{h.Cleanup();h.Desk.Close();}
    }
}}
