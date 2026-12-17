using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Input;

namespace DeskGrid {
static partial class Verification {
    static void ArchiveChecks(Hub h,string data){
        string source=Path.Combine(Root,"sample.zip"),dir=Path.Combine(Root,"解压测试");
        Directory.CreateDirectory(dir);
        using(var file=File.Create(source))
        using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
            foreach(var path in new[]{"子目录/测试.txt","文件.txt"})
                using(var w=new StreamWriter(zip.CreateEntry(path).Open()))w.Write("OK");
        }
        var created=new List<string>();
        File.WriteAllText(Path.Combine(dir,"文件.txt"),"original");
        Archives.Extract(source,dir,created);
        Check(created.Count==2&&File.ReadAllText(Path.Combine(dir,"文件.txt"))=="original"&&
            File.ReadAllText(Path.Combine(dir,"文件 (2).txt"))=="OK"&&File.ReadAllText(Path.Combine(dir,"子目录","测试.txt"))=="OK","ZIP keeps nested paths and protects existing files");
        var manual=h.S.Manual.First();
        Check(NewItems.Destination(h,manual,null)==data&&NewItems.Destination(h,new Shelf{Folder=Root},dir)==dir,"archive uses desktop or current nested portal directory");
        string bad=Path.Combine(Root,"bad.zip");
        using(var file=File.Create(bad))
        using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
            zip.CreateEntry("uncommitted.txt");zip.CreateEntry("../escape.txt");
        }
        bool denied=false;
        try{Archives.Extract(bad,dir,created);}catch(ArgumentException){denied=true;}
        Check(denied&&!File.Exists(Path.Combine(dir,"escape.txt"))&&!File.Exists(Path.Combine(dir,"uncommitted.txt"))&&Directory.GetFileSystemEntries(dir).Length==3,"unsafe archive rejected before publishing any files");
        if(Archives.Supported(".7z")){
            // Single LZMA2 member 测试235.txt, created with 7-Zip.
            string other=Path.Combine(Root,"native.7z");
            File.WriteAllBytes(other,Convert.FromBase64String("N3q8ryccAATi1mT9CAAAAAAAAABaAAAAAAAAAHqUy9YBAANvaw0KAAEEBgABCQgABwsBAAEhIQEADAQACAoB24v4UwAABQEZDAAAAAAAAAAAAAAAABEVAEtt1YsyADMANQAuAHQAeAB0AAAAFAoBACYuPwD8jd0BFQYBACAAAAAAAA=="));
            Archives.Extract(other,dir,created);
            Check(File.ReadAllText(Path.Combine(dir,"测试235.txt")).Trim()=="ok","real 7z archive preserves Unicode name and content");
        }
        var app=new Hub{S=State.Initial(Win.Work),Roots=new[]{dir}};
        app.Desk=new Board(app);
        try{
            var group=app.S.Groups[0];var tab=group.Tab;
            var view=new GroupView(app.Desk,group);
            var cmd=view.BuildItemMenu(new Entry(source)).Items.OfType<MenuItem>().Single(x=>object.Equals(x.Header,"解压到当前分组"));
            cmd.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent));
            for(int i=0;i<100&&app.Copies!=0;i++)Drain(30);
            Check(app.Copies==0&&tab.Pins.Contains(Path.Combine(dir,"文件 (3).txt"))&&tab.Pins.Contains(Path.Combine(dir,"子目录 (2)")),"extract menu pins renamed top-level results to the source group");
            view.Retire();
            var nested=Directory.CreateDirectory(Path.Combine(dir,"nested")).FullName;
            tab.Folder=dir;app.Desk.Folders[tab.Id]=nested;
            view=new GroupView(app.Desk,group);
            cmd=view.BuildItemMenu(new Entry(source)).Items.OfType<MenuItem>().Single(x=>object.Equals(x.Header,"解压到当前文件夹"));
            cmd.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent));
            for(int i=0;i<100&&app.Copies!=0;i++)Drain(30);
            Check(app.Copies==0&&File.Exists(Path.Combine(nested,"文件.txt")),"portal extract menu opens into currently browsed path");
            view.Retire();
        }finally{app.Cleanup();app.Desk.Close();}
    }
    static void PortalVisit(Hub h,Box group,string portal){
        bool was=group.Hover;group.Hover=true;
        var desk=h.Desk;desk.Render();Drain(300);
        var view=desk.Layer.Children.OfType<GroupView>().Single(v=>v.Group==group);
        view.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
        Drain(530);
        var height=view.Height;
        var open=view.BuildItemMenu(new Entry(Path.Combine(portal,"子文件夹"))).Items.OfType<MenuItem>().First();
        open.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent));Drain(320);
        Check(view.HoverOpen&&view.Height>=height&&desk.Layer.Children.Contains(view)&&
            Descend<Border>(view).Any(x=>x.Tag is Entry&&((Entry)x.Tag).Name=="二级项目.pdf"),"child directory keeps the same open portal and pointer area");
        Click(Descend<Button>(view).First(x=>object.Equals(x.ToolTip,"后退")));Drain(260);
        Check(view.HoverOpen&&desk.Folders[group.Tab.Id]==portal,"back keeps hover portal open");
        view.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent});Drain(540);
        Check(!view.HoverOpen&&view.Height==Box.HeaderHeight,"leaving navigated portal still folds it");
        group.Hover=was;desk.Render();Drain(100);
    }
}
}