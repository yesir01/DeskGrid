using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows.Controls;
using System.Windows;
using System.Xml;

namespace DeskGrid {
static partial class Verification {
    static Action<Window> answerDialog;
    static Exception dialogError;
    internal static void PrepareDialog(Window w){
        if(!Program.Test)throw new InvalidOperationException();
        w.Opacity=0;w.ShowInTaskbar=false;w.ShowActivated=false;
        w.Loaded+=delegate{
            UI.Later(delegate{
                try{
                    if(answerDialog==null)throw new InvalidOperationException("Unexpected dialog");
                    answerDialog(w);
                }catch(Exception ex){dialogError=ex;}
                finally{answerDialog=null;if(w.IsVisible)w.Close();}
            });
        };
    }
    static MenuItem FindNew(ContextMenu menu){
        return menu.Items.OfType<MenuItem>().Single(i=>object.Equals(i.Header,"新建"));
    }
    static void ChooseNew(ContextMenu menu,string ext,Action<Window> answer){
        var option=FindNew(menu).Items.OfType<MenuItem>().Single(i=>i.InputGestureText==ext);
        answerDialog=answer;dialogError=null;
        option.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Drain(500);
        if(dialogError!=null)throw dialogError;
        if(answerDialog!=null)throw new Exception("No dialog for "+ext);
    }
    static void MenuFlowChecks(Hub h,string desktop){
        Check(!ShellMenu.Requested(false,false)&&ShellMenu.Requested(true,true)&&
            ShellMenu.Requested(true,false)&&ShellMenu.Requested(false,true),
            "Shift at button-down or button-up requests the shell, plain right-click stays in DeskGrid");
        var group=h.Desk.Layer.Children.OfType<GroupView>().First();
        var background=h.Desk.BuildDesktopMenu(new Point(650,480));
        var pane=group.BuildGroupMenu();
        var file=group.BuildItemMenu(h.Files.First());
        Check(new[]{background,pane,file}.All(m=>FindNew(m).Items.OfType<MenuItem>().Select(i=>i.InputGestureText)
            .SequenceEqual(NewItems.Kinds.Select(k=>k.Ext))),"desktop, group and item menus expose the same seven new choices");
        bool retry=false;
        ChooseNew(background,".txt",delegate(Window w){
            var box=Descend<TextBox>(w).Single();
            var ok=Descend<Button>(w).Single(b=>b.IsDefault);
            box.Text="新建文本文档";Click(ok);
            retry=w.IsVisible&&Descend<TextBlock>(w).Any(t=>t.Text.Contains("同名"));
            box.Text="右键桌面测试.txt";Click(ok);
        });
        string plain=Path.Combine(desktop,"右键桌面测试.txt");
        Check(retry&&File.Exists(plain)&&!h.S.Manual.Any(t=>t.Pins.Contains(plain)),"desktop new dialog handles name conflict, retries and creates without pin");
        ChooseNew(pane,".xlsx",delegate(Window w){
            Descend<TextBox>(w).Single().Text="右键分组测试";
            Click(Descend<Button>(w).Single(b=>b.IsDefault));
        });
        string book=Path.Combine(desktop,"右键分组测试.xlsx");
        Check(File.Exists(book)&&group.Group.Tab.Pins.Contains(book),"group menu creates and pins workbook through actual dialog");
        int before=Directory.GetFileSystemEntries(desktop).Length;
        ChooseNew(file,"",delegate(Window w){Click(Descend<Button>(w).Single(b=>b.IsCancel));});
        Check(Directory.GetFileSystemEntries(desktop).Length==before,"cancel new folder in item menu writes nothing");
    }
    static void CreationChecks(Hub h){
        var desk=h.Desk;
        var original=h.S;
        var root=Path.Combine(Store.Home,"new-items");
        string desktop=Directory.CreateDirectory(Path.Combine(root,"Desktop")).FullName;
        string portal=Directory.CreateDirectory(Path.Combine(root,"Portal")).FullName;
        string nested=Directory.CreateDirectory(Path.Combine(portal,"子目录")).FullName;
        var doc=NewItems.Kinds.Single(k=>k.Ext==".docx");
        var txt=NewItems.Kinds.Single(k=>k.Ext==".txt");
        var folder=NewItems.Kinds.Single(k=>k.Ext=="");
        var tab=original.Groups[0].Tab;
        var link=new Shelf{Folder=portal};
        var sub=NewItems.Add(UI.Menu(),desk,tab,null);
        Check(sub.Header.ToString()=="新建"&&sub.Items.OfType<MenuItem>().Count()==7,"new menu contains folder and six file formats");
        Check(NewItems.Destination(h,null,null)==h.Roots[0]&&NewItems.Destination(h,tab,null)==h.Roots[0],"desktop and manual group target current user's desktop");
        Check(NewItems.Destination(h,link,nested)==nested,"portal creates inside the folder currently being browsed");
        bool fail=false;
        try{NewItems.Destination(h,link,Path.Combine(portal,"gone"));}catch(DirectoryNotFoundException){fail=true;}
        Check(fail,"missing portal directory never falls back to desktop");
        Check(NewItems.Name("报告.DOCX",doc)=="报告.docx"&&NewItems.Name("周报.第二版",doc)=="周报.第二版.docx","typed file extension not duplicated");
        foreach(string input in new[]{"../parent","..","a\\b","  ","file.","NUL","COM1.txt","CON .txt","A:B","x*","a?b","<a>",".txt"}){
            fail=false;
            try{NewItems.Name(input,txt);}catch(ArgumentException){fail=true;}
            Check(fail,"reject invalid name ["+input+"]");
        }
        foreach(var kind in NewItems.Kinds){
            var path=NewItems.Create(desktop,NewItems.Suggest(desktop,kind),kind);
            if(kind.Ext=="")Check(Directory.Exists(path),"create a real directory");
            else if(kind.Ext==".txt"||kind.Ext==".csv"||kind.Ext==".md")
                Check(File.Exists(path)&&new FileInfo(path).Length==0,"empty text file "+kind.Ext);
            else{
                using(var package=Package.Open(path,FileMode.Open,FileAccess.Read)){
                    var parts=package.GetParts().Where(p=>!PackUriHelper.IsRelationshipPartUri(p.Uri)).ToList();
                    var main=package.GetRelationships().Single();
                    Check(package.PartExists(PackUriHelper.ResolvePartUri(new Uri("/",UriKind.Relative),main.TargetUri))&&
                        parts.Count==(kind.Ext==".docx"?1:kind.Ext==".xlsx"?2:5),"Open XML parts "+kind.Ext);
                    foreach(var part in parts){
                        using(var stream=part.GetStream())using(var xml=XmlReader.Create(stream))while(xml.Read()){}
                        foreach(var relation in part.GetRelationships())
                            if(relation.TargetMode!=TargetMode.Internal||!package.PartExists(PackUriHelper.ResolvePartUri(part.Uri,relation.TargetUri)))
                                throw new InvalidDataException("Broken document relationship");
                    }
                    Check(true,"valid document XML and relationships "+kind.Ext);
                }
            }
            Check(NewItems.Suggest(desktop,kind)==kind.DefaultName+" (2)","number duplicate "+kind.Ext);
        }
        string existing=Path.Combine(desktop,txt.DefaultName+txt.Ext);
        File.WriteAllText(existing,"保留");
        fail=false;try{NewItems.Create(desktop,txt.DefaultName,txt);}catch(IOException){fail=true;}
        Check(fail&&File.ReadAllText(existing)=="保留","existing content is never overwritten");
        fail=false;try{NewItems.Create(desktop,folder.DefaultName,folder);}catch(IOException){fail=true;}
        Check(fail,"do not claim an existing folder");
        var item=NewItems.Create(nested,"新表格",txt);
        Check(File.Exists(item)&&!File.Exists(Path.Combine(portal,"新表格.txt")),"portal creation uses nested directory");
        var roots=h.Roots;
        var files=h.Files;
        try{
            h.Roots=new[]{desktop};
            h.S=Store.Copy(original);
            h.Bind();desk.Render();Drain();
            MenuFlowChecks(h,desktop);
            var group=h.S.Groups[0].Tab;
            var custom=NewItems.Create(desktop,"分组文件",doc);
            NewItems.Register(h,group,custom);Drain(400);
            Check(group.Pins.First()==custom&&h.Bins[group.Id].Any(e=>e.Path==custom),"manual group keeps newly created file over automatic rules");
            NewItems.Register(h,null,existing);Drain(400);
            Check(!h.S.Manual.Any(s=>s.Pins.Contains(existing))&&h.Bins.Values.Any(entries=>entries.Any(e=>e.Path==existing)),"desktop creation follows automatic rules");
            NewItems.Register(h,link,item);Drain(400);
            Check(!h.S.Manual.Any(s=>s.Pins.Contains(item))&&!link.Pins.Any(),"folder entry never pins a newly created item");
        }finally{h.Roots=roots;h.Files=files;h.S=original;h.Bind();desk.Render();Drain();}
        long packed=ShellMenu.Position(-311,-75).ToInt64();
        Check((short)(packed&65535)==-311&&(short)((packed>>16)&65535)==-75,"native desktop menu supports monitors left of or above primary");
        Check(ShellMenu.Show(desk.Handle,new[]{existing},null,true)>0,"Windows native context menu for a file");
        Check(ShellMenu.Show(desk.Handle,new[]{existing,Path.Combine(desktop,doc.DefaultName+doc.Ext)},null,true)>0,"Windows native context menu for a selection");
        var same=new[]{existing,Path.Combine(desktop.ToUpperInvariant(),doc.DefaultName+doc.Ext)};
        Check(ShellMenu.MenuPaths(same,existing)==same,"parent directory comparison ignores case");
        string primary=Path.Combine(nested,"新表格.txt"),notice=null;
        var mixed=new[]{existing,primary};
        Check(ShellMenu.MenuPaths(mixed,primary.ToUpperInvariant()).Single()==primary&&
            ShellMenu.Show(desk.Handle,mixed,null,inspect:true,primary:primary,banner:message=>notice=message)>0&&
            notice!=null&&notice.Contains("当前项"),"cross-folder shell menu inspects the right-clicked file and issues a notice");
        Check(ShellMenu.Show(desk.Handle,new[]{nested},null,true)>0,"Windows native context menu for a folder item");
        Check(ShellMenu.Show(desk.Handle,null,nested,true)>0,"Windows native context menu for folder background");
    }
}
}
