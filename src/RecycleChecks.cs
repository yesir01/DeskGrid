using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Controls;
namespace DeskGrid {
static partial class Verification {
    static void RecycleChecks(Hub h){
        if(!Program.Test)throw new InvalidOperationException();
        var dir=Directory.CreateDirectory(Path.Combine(Root,"RecycleFixtures")).FullName;
        var folder=Directory.CreateDirectory(Path.Combine(dir,"DeskGrid 临时回收测试文件夹")).FullName;
        string child=Path.Combine(folder,"child.txt"),keep=Path.Combine(dir,"target.txt"),file=Path.Combine(dir,"DeskGrid 临时回收测试文件.txt");
        string link=Path.Combine(dir,"DeskGrid 临时回收测试链接.lnk");
        File.WriteAllText(keep,"stay");File.WriteAllText(child,"child");File.WriteAllText(file,"tmp");
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic sc=shell.CreateShortcut(link);
        try{sc.TargetPath=keep;sc.Save();}finally{Marshal.ReleaseComObject(sc);Marshal.ReleaseComObject(shell);}
        var guard=new Recycle.Guard();
        Check(guard.PreDeleteItem(0,IntPtr.Zero)<0&&guard.PreDeleteItem(0x80,IntPtr.Zero)==0,"permanent delete request vetoed by recycle guard");
        var paths=Recycle.Plan(new[]{child,file,folder,link,file},h.Roots);
        Check(paths.Length==3&&!paths.Contains(child),"recycle plan deduplicates repeated and nested entries");
        foreach(string unsafePath in new[]{@"\\server\invalid",h.Roots[0],Path.GetPathRoot(dir)}){
            bool rejected=false;try{Recycle.Plan(new[]{unsafePath},h.Roots);}catch(IOException){rejected=true;}
            Check(rejected,"reject unsafe recycle target");
        }
        var v=h.Desk.Layer.Children.OfType<GroupView>().First();
        Check(v.BuildItemMenu(new Entry(file)).Items.OfType<MenuItem>().Any(i=>i.InputGestureText=="Del")&&
            v.BuildItemMenu(new Entry(folder)).Items.OfType<MenuItem>().Any(i=>i.InputGestureText=="Del"),"delete menu for files and folders");
        answerDialog=w=>Click(Descend<Button>(w).Single(b=>b.IsCancel));
        Recycle.Ask(h.Desk,paths);
        Check(paths.All(p=>File.Exists(p)||Directory.Exists(p))&&File.Exists(child),"cancel recycle leaves all items unchanged");
        var state=Store.Copy(h.S);
        state.Pin(state.Manual.First(),new[]{file,child,keep});
        state.Manual.First().Order.AddRange(new[]{file,child.ToUpperInvariant(),keep});
        Check(Recycle.ForgetPins(state,paths)&&state.Manual.First().Pins.Contains(keep)&&!state.Manual.First().Pins.Contains(child),"remove affected pins only");
        Check(state.Manual.First().Order.SequenceEqual(new[]{keep}),"recycle removes ordered paths and their descendants only");
        try{Recycle.Move(h.Desk.Handle,paths);}
        catch(COMException ex){
            if(Win.IconList()!=IntPtr.Zero||ex.ErrorCode!=unchecked((int)0x80004004))throw;
            report.Add("SKIP    Shell recycle aborted on isolated desktop (0x80004004).");
            Check(File.Exists(link)&&File.ReadAllText(file)=="tmp"&&File.ReadAllText(child)=="child"&&File.ReadAllText(keep)=="stay",
                "aborted recycle leaves source items intact without a permanent deletion fallback");
            return;
        }
        Check(!File.Exists(link)&&!File.Exists(file)&&!Directory.Exists(folder)&&File.ReadAllText(keep)=="stay","shell recycles test file, nested folder and shortcut, leaving shortcut target intact");
    }
}
}
