#if VERIFY
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PixelRect=System.Drawing.Rectangle;

namespace DeskGrid {
partial class GroupView {
    internal void TestSelection(params string[] paths){
        selected.Clear();selected.UnionWith(paths);Highlight();
    }
}
static partial class Verification {
    static void CheckInteractions(Hub h){
        var desk=h.Desk;
        var previous=h.S;var roots=h.Roots;var previousFiles=h.Files;
        string dir=Path.Combine(Root,"interactions");
        AddFiles(dir,new[]{"a.txt","b.txt","c.txt"});
        try{
            h.Roots=new[]{dir};h.Files=Entry.Read(dir,true).ToList();
            var s=h.S=State.Initial(Win.Work);
            var box=s.Groups[2];var tab=box.Tab;
            h.Bind();desk.Render();Drain();
            bool handled=false;
            double initialScale=Win.Scale;
            int dpi=initialScale==1.5?120:144;
            desk.Messages(desk.Handle,0x7e,IntPtr.Zero,IntPtr.Zero,ref handled);
            desk.Messages(desk.Handle,0x02e0,new IntPtr(dpi|(dpi<<16)),IntPtr.Zero,ref handled);
            Drain(240);
            Check(Win.Scale==dpi/96.0&&desk.Bounds==DesktopArea.Logical(desk.Area.Extent),
                "coalesced display messages position the board with the latest WM_DPICHANGED value");
            h.ScreenChanged(null,EventArgs.Empty);Drain(240);
            Check(Win.Scale==initialScale&&desk.Bounds==DesktopArea.Logical(desk.Area.Extent),
                "system display notification refreshes scale before repositioning");
            Frost.UseFixture(Sample());
            h.Handle(IntPtr.Zero,0x312,new IntPtr(0x100000083L),IntPtr.Zero,ref handled);
            Check(handled&&!desk.Hidden,"x64 hotkey high bits cannot overflow or trigger a truncated shortcut");
            handled=false;
            desk.Messages(desk.Handle,0x112,new IntPtr(0x10000f020L),IntPtr.Zero,ref handled);
            Check(handled,"x64 system command safely masks a high WPARAM");
            CheckOrdering(h,box);
            CheckRenames(h,box);
            CheckAppearance(h,box);
            var view=desk.Layer.Children.OfType<GroupView>().Single(v=>v.Group==box);
            string source=Path.Combine(dir,"b.txt");
            File.Move(source,Path.Combine(Root,"moved-out.txt"));
            view.FinishFileDrag(DragDropEffects.Link);
            Check(h.Files.Any(e=>e.Path==source),"reference drag does not rescan or remove the source");
            view.FinishFileDrag(DragDropEffects.Move);Drain(400);
            Check(!h.Files.Any(e=>e.Path==source)&&File.Exists(Path.Combine(Root,"moved-out.txt")),"external move triggers a desktop rescan");
            Check(tab.Name=="文档","item actions leave the group label unchanged");
        }finally{
            answerDialog=null;h.Roots=roots;h.Files=previousFiles;h.S=previous;h.Bind();desk.Render();Drain();
        }
    }
    static void CheckOrdering(Hub h,Box box){
        var s=h.S;var tab=box.Tab;var other=s.Groups[0].Tab;
        var all=DragDropEffects.Copy|DragDropEffects.Move|DragDropEffects.Link;
        Check(GroupView.OutgoingEffects==all,"drag source offers copy, move and link to Explorer");
        for(int i=0;i<8;i++){
            var input=(DragDropEffects)i;
            var expected=(input&DragDropEffects.Link)!=0?DragDropEffects.Link:input&DragDropEffects.Copy;
            Check(GroupView.ReferenceEffect(input)==expected,"ordinary group accepts only link then copy for "+input);
        }
        string[] paths=h.Bins[tab.Id].Select(e=>e.Path).ToArray();
        string a=paths[0],b=paths[1],c=paths[2];
        s.DropItems(tab,tab.Id,new[]{c.ToUpperInvariant()},h.Bins[tab.Id],a.ToUpperInvariant());h.Bind();
        Check(tab.Pins.Count==0&&h.Bins[tab.Id].Select(e=>e.Path).SequenceEqual(new[]{c,a,b}),
            "same-tab reorder ignores path case and leaves automatic items unpinned");
        s.Rules.Insert(0,new Rule{Kind="名称",Value="c.txt",To=other.Id});h.Bind();
        Check(h.Bins[other.Id].Single().Path==c&&h.Bins[tab.Id].Count==2,"reordered automatic item still follows rule changes");
        s.DropItems(tab,other.Id,new[]{c},h.Bins[tab.Id],b);h.Bind();
        Check(tab.Pins.Single()==c&&tab.Order.SequenceEqual(new[]{a,c,b})&&paths.All(File.Exists),
            "cross-tab drop pins only the moved item and preserves all source files");
        s.DropItems(tab,tab.Id,new[]{c,b},h.Bins[tab.Id],a);h.Bind();
        Check(tab.Pins.Single()==c&&tab.Order.SequenceEqual(new[]{c,b,a}),"mixed multi-drag preserves existing pin membership");
        string extra=Path.Combine(Root,"external.txt");File.WriteAllText(extra,"external");
        s.DropItems(tab,null,new[]{extra},h.Bins[tab.Id],a);h.Bind();
        Check(tab.Pins.SequenceEqual(new[]{c,extra})&&tab.Order.SequenceEqual(new[]{c,b,extra,a})&&File.Exists(extra),"external drop records one pin and its position");
        string added=Path.Combine(h.Roots[0],"aa.txt");File.WriteAllText(added,"new");h.Files.Add(new Entry(added,true));h.Bind();
        Check(h.Bins[tab.Id].Last().Path==added,"new automatic entries follow the custom order");
        tab.Order.AddRange(new[]{null,"relative.txt",@"X:\bad*.txt",b.ToUpperInvariant()});
        s.Validate();Check(tab.Order.Count==4,"validate discards malformed paths and case-insensitive order duplicates");
        string file=Path.Combine(Root,"ordered.json");Store.Save(s,file);
        var copy=Store.Read(file);
        Check(copy.Groups[2].Tab.Order.SequenceEqual(tab.Order),"order survives layout JSON round trip");
        var removed=copy.Groups[2].Tab;copy.RemoveTab(copy.Groups[2],removed);
        Check(removed.Order.Count==0&&!copy.Manual.Contains(removed),"removing a tab discards its order");
        tab.Sort="名称";h.Bind();
        Check(State.Order(h.Bins[tab.Id],tab.Sort).First().Path==a,"explicit name sort takes priority over custom order");
        tab.Sort="默认";h.Bind();h.Desk.Render();
        var view=h.Desk.Layer.Children.OfType<GroupView>().Single(v=>v.Group==box);
        view.TestSelection(c.ToUpperInvariant());
        var unpin=view.BuildItemMenu(new Entry(c)).Items.OfType<MenuItem>().Single(i=>object.Equals(i.Header,"取消固定并按规则归类"));
        unpin.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(tab.Pins.Single()==extra&&!tab.Order.Contains(c)&&h.Bins[other.Id].Single().Path==c,
            "case-insensitive unpin removes custom position and returns item to rules");
        s.Pin(other,new[]{extra});h.Bind();
        Check(!tab.Order.Contains(extra)&&other.Pins.Single()==extra,"manual pin transfer clears previous custom position");
        var pinned=h.Desk.Layer.Children.OfType<GroupView>().Single(v=>v.Group.Tab==other);
        pinned.TestSelection(extra);
        var remove=pinned.BuildItemMenu(new Entry(extra)).Items.OfType<MenuItem>().Single(i=>i.InputGestureText=="Del");
        Check(remove.Header.ToString().Contains("保留原文件"),"external pin has reference-only Delete");
        answerDialog=w=>Click(Descend<Button>(w).Single(q=>q.IsDefault));
        remove.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Drain(320);
        Check(!other.Pins.Contains(extra)&&!h.Bins[other.Id].Any(e=>e.Path==extra)&&File.ReadAllText(extra)=="external","external removal keeps original file");
        s.Pin(other,new[]{extra});h.Bind();
        view=h.Desk.Layer.Children.OfType<GroupView>().Single(v=>v.Group==box);
        var sort=view.BuildGroupMenu().Items.OfType<MenuItem>().Single(i=>object.Equals(i.Header,"排序与筛选"));
        sort.Items.OfType<MenuItem>().Single(i=>object.Equals(i.Header,"恢复默认自动排序")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(tab.Order.Count==0&&h.Bins[tab.Id].First().Path==a&&other.Pins.Single()==extra,"reset order preserves pins and restores automatic sorting");
    }
    static void PressF2(GroupView view){
        view.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(view),0,Key.F2){RoutedEvent=Keyboard.KeyDownEvent});
    }
    static void CheckRenames(Hub h,Box box){
        var tab=box.Tab;var s=h.S;
        string dir=h.Roots[0],a=Path.Combine(dir,"a.txt"),b=Path.Combine(dir,"b.txt");
        var view=h.Desk.Layer.Children.OfType<GroupView>().Single(v=>v.Group==box);
        var entry=new Entry(a);
        int dialogs=0;
        dialogError=null;answerDialog=delegate{dialogs++;};
        view.TestSelection(a,b);PressF2(view);
        Check(!view.BuildItemMenu(entry).Items.OfType<MenuItem>().Any(i=>i.InputGestureText=="F2"),"multi-selection offers no item rename command");
        view.TestSelection(Path.Combine(dir,"missing"));PressF2(view);Drain();
        Check(dialogs==0,"multiple or stale selections never open a rename dialog");
        string initial=null;
        answerDialog=w=>{initial=Descend<TextBox>(w).Single().Text;Click(Descend<Button>(w).Single(q=>q.IsCancel));};
        view.ClearSelection();PressF2(view);Drain();
        Check(initial==tab.Name,"F2 with no selection edits the tab name");
        var folder=Directory.CreateDirectory(Path.Combine(dir,"folder")).FullName;
        foreach(string name in new[]{"","  ",".txt","bad.","tail ","a/b","a:b","?","CON.txt","COM1","NUL .txt","b.txt","folder"}){
            bool rejected=false;
            try{NewItems.Rename(h,entry,name);}catch(ArgumentException){rejected=true;}catch(IOException){rejected=true;}
            Check(rejected&&File.Exists(a)&&File.Exists(b)&&Directory.Exists(folder),"refuse unsafe or occupied rename ["+name+"]");
        }
        bool protectedRoot=false,system=false;
        try{NewItems.Rename(h,new Entry(dir),"renamed");}catch(IOException){protectedRoot=true;}
        var original=File.GetAttributes(a);
        try{
            File.SetAttributes(a,original|FileAttributes.System);
            try{NewItems.Rename(h,entry,"renamed");}catch(IOException){system=true;}
        }finally{File.SetAttributes(a,original);}
        Check(protectedRoot&&system&&Recycle.ProtectedPath(Path.GetDirectoryName(Win.Exe),h.Roots)&&
            Recycle.ProtectedPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),h.Roots),"rename protects roots, program and user directories and system items");
        s.Pin(tab,new[]{a});tab.Order.Add(a.ToUpperInvariant());
        view.TestSelection(a);
        var menu=view.BuildItemMenu(entry).Items.OfType<MenuItem>().Single(i=>i.InputGestureText=="F2");
        Check(object.Equals(menu.Header,"重命名…"),"single-selection rename menu has F2 hint");
        bool retry=false;
        answerDialog=w=>{
            var name=Descend<TextBox>(w).Single();initial=name.Text;
            var ok=Descend<Button>(w).Single(q=>q.IsDefault);
            name.Text="b.txt";Click(ok);retry=w.IsVisible&&Descend<TextBlock>(w).Any(t=>t.Text.Contains("同名"));
            name.Text="A.txt";Click(ok);
        };
        PressF2(view);Drain(450);
        if(dialogError!=null)throw dialogError;
        string upper=Path.Combine(dir,"A.txt");
        Check(initial=="a.txt"&&retry&&Directory.GetFiles(dir).Contains(upper)&&tab.Pins.Single()==upper&&tab.Order.Single()==upper,
            "F2 retries conflicts and applies a case-only file rename to pins and order");
        Check(h.Files.Any(e=>e.Path==upper),"successful rename refreshes the desktop scan");
        Check(Descend<Border>(view).Any(tile=>tile.Tag is Entry&&((Entry)tile.Tag).Path==upper&&
            Descend<TextBlock>(tile).Any(label=>label.Text=="A.txt"||label.Text=="A")),"renamed tile displays updated case");
        string child=Path.Combine(folder,"child.txt");File.WriteAllText(child,"child");
        var other=s.Groups[0].Tab;
        s.Pin(tab,new[]{folder});s.Pin(other,new[]{child.ToUpperInvariant()});
        tab.Order.Add(folder);other.Order.AddRange(new[]{child,folder+"-unrelated"});
        string dest=NewItems.Rename(h,new Entry(folder),"Folder");
        string moved=Path.Combine(dest,"child.txt");
        Check(Directory.GetDirectories(dir).Contains(dest)&&File.Exists(moved)&&tab.Pins.Contains(dest)&&tab.Order.Contains(dest)&&
            other.Pins.Contains(Path.Combine(dest,"CHILD.TXT"))&&other.Order.Contains(moved)&&other.Order.Contains(folder+"-unrelated"),
            "case-only folder rename rewrites descendant pins and positions across tabs with exact path boundaries");
        foreach(string ext in new[]{".Lnk",".URL"}){
            string path=Path.Combine(Root,"original"+ext);File.WriteAllText(path,"link");
            var item=new Entry(path);
            string target=NewItems.Rename(h,item,"shortcut");
            Check(item.Title=="original"&&Path.GetFileName(target)=="shortcut"+ext&&File.Exists(target),"rename keeps original shortcut suffix "+ext);
        }
        Drain(650);
    }
    static void CheckAppearance(Hub h,Box box){
        var other=h.S.Groups[0];other.Tab.Color="#ABCDEF";
        var inactive=new Shelf{Color="#112233"};box.Tabs.Add(inactive);
        dialogError=null;
        answerDialog=w=>{
            var fields=Descend<TextBox>(w).Where(t=>t.MaxLength==7).ToList();
            fields.Single(t=>t.Text=="").Text="#654321";
            fields.Single(t=>t.Text==box.Color).Text="#234567";
            Descend<CheckBox>(w).Single(c=>object.Equals(c.Content,"应用到所有分组")).IsChecked=true;
            Click(Descend<Button>(w).Single(q=>q.IsDefault));
        };
        Editor.Appearance(h,box);
        if(dialogError!=null)throw dialogError;
        Check(h.S.Groups.All(g=>g.Color=="#234567")&&box.Tab.Color=="#654321"&&other.Tab.Color=="#ABCDEF"&&inactive.Color=="#112233",
            "apply-all appearance dialog only changes the active tab accent");
    }
    static void CheckDisplayMemory(){
        string path=Path.Combine(Root,"legacy-layout.json");
        File.WriteAllText(path,"{\"Current\":\"p\",\"Pages\":[{\"Id\":\"p\"}],\"Groups\":[{\"Page\":\"p\",\"Tabs\":[{}]}]}");
        var legacy=Store.Read(path);
        Check(legacy.Displays.Count==0&&legacy.Manual.First().Order.Count==0,"old layouts without display or ordering fields still load");
        legacy.Displays=null;legacy.Manual.First().Order=null;legacy.Validate();
        Check(legacy.Displays.Count==0&&legacy.Manual.First().Order.Count==0,"null layout additions recover their defaults");
        var oldScale=Win.Scale;
        try{
            Win.RefreshScale(96);
            var left=new PixelRect(-1920,0,1920,1040);
            var main=new PixelRect(0,0,1280,720);
            var pair=new DesktopArea(new[]{left,main});
            var single=new DesktopArea(new[]{main});
            Check(pair.Signature==new DesktopArea(new[]{main,left}).Signature,"monitor enumeration order does not affect the topology key");
            var s=State.Initial(DesktopArea.Logical(main));
            var b=s.Groups[1];b.X=-1780;b.Y=155;b.W=1450;b.H=785;
            s.FitDisplay(pair);
            b.X+=10;b.W-=10;s.RememberDisplay();
            s.FitDisplay(single);
            Check(DesktopArea.Logical(main).Contains(new Rect(b.X,b.Y,b.W,b.H))&&s.Displays.Count==2,
                "unplugged monitor brings group into the remaining work area");
            var saved=s.Displays[pair.Signature].Single(p=>p.Id==b.Id);
            Check(saved.X==-1770&&saved.W==1440&&saved.H==785,"single monitor fit leaves the dual monitor snapshot intact");
            b.X=32;b.Y=50;b.W=500;b.H=360;
            s.Groups.Reverse();
            s.FitDisplay(pair);
            Check(b.X==-1770&&b.Y==155&&b.W==1440&&b.H==785,"replug restores secondary monitor location and size by group ID");
            s.FitDisplay(single);
            Check(b.X==32&&b.Y==50&&b.W==500&&b.H==360,"return to single monitor preserves its own edits");
            path=Path.Combine(Root,"topology.json");
            Store.Save(s,path);
            var restored=Store.Read(path);restored.FitDisplay(pair);
            var back=restored.Groups.Single(g=>g.Id==b.Id);
            Check(back.X==-1770&&back.Y==155&&back.W==1440&&back.H==785,"secondary monitor coordinates survive save and relaunch");
            Win.RefreshScale(144);
            var scaled=new DesktopArea(new[]{main});
            Check(Win.Scale==1.5&&DesktopArea.Logical(main).Height==480&&scaled.Signature!=single.Signature,"runtime DPI refresh changes logical size and snapshot key");
            s.FitDisplay(scaled);
            Check(s.Displays.Count==3&&s.Displays[single.Signature].Single(p=>p.Id==b.Id).W==500,"DPI change preserves prior scale");
            var spots=s.Displays[single.Signature];
            spots.AddRange(new BoxSpot[]{null,new BoxSpot{Id="gone",W=1,H=1},new BoxSpot{Id=b.Id,X=double.NaN,W=1,H=1}});
            spots[0].H=double.PositiveInfinity;spots[1].W=-5;
            s.Displays["missing"]=null;s.Validate();
            Check(spots.Count==s.Groups.Count-2&&!s.Displays.ContainsKey("missing"),"invalid sizes, coordinates and obsolete group IDs are discarded");
            for(int i=0;i<24;i++)s.FitDisplay(new DesktopArea(new[]{new PixelRect(0,0,1300+i,760)}));
            Check(s.Displays.Count==16,"screen history is bounded");
            s.RemoveTab(b,b.Tab);
            Check(s.Displays.Values.All(list=>list.All(p=>p.Id!=b.Id)),"removed groups no longer occupy screen snapshots");
        }finally{Win.Scale=oldScale;}
    }
    static void CheckMaintenance(){
        Check(typeof(Program).Assembly.GetName().Version==new Version(2,4,8,0)&&Updates.VersionText=="2.4.8",
            "assembly 2.4.8.0 matches three-component public release");
        var root=Path.Combine(Root,"download-fixture");
        Updates.CleanupOldDownloads(root);
        string old=Path.Combine(root,"old"),fresh=Path.Combine(root,"fresh"),busy=Path.Combine(root,"busy");
        foreach(string dir in new[]{busy,old,fresh})AddFiles(dir,new[]{"setup.part"});
        string keep=Path.Combine(root,"keep.txt");File.WriteAllText(keep,"keep");
        using(File.Open(Path.Combine(busy,"setup.part"),FileMode.Open,FileAccess.Read,FileShare.None)){
            Directory.SetLastWriteTimeUtc(busy,DateTime.UtcNow.AddDays(-2));
            Directory.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddDays(-2));
            Updates.CleanupOldDownloads(root);
            Check(Directory.Exists(busy)&&!Directory.Exists(old),"cleanup skips locked files and removes old downloads");
            Check(File.Exists(keep)&&File.Exists(Path.Combine(fresh,"setup.part")),"cleanup preserves new downloads and root files");
        }
        // Inspect the installer source only. Verification never launches an installer.
        string source=File.ReadAllText(Path.Combine(Path.GetDirectoryName(Win.Exe),@"..\..\installer\DeskGrid.nsi"));
        int init=source.IndexOf("Function .onInit",StringComparison.Ordinal);
        string body=source.Substring(init,source.IndexOf("FunctionEnd",init,StringComparison.Ordinal)-init);
        int guard=body.IndexOf("${If} $ExplicitDir == \"\"",StringComparison.Ordinal);
        int read=body.IndexOf("ReadRegStr $INSTDIR",StringComparison.Ordinal);
        Check(source.Contains("InstallDir \"\"")&&body.Contains("StrCpy $ExplicitDir \"$INSTDIR\"")&&guard>=0&&read>guard&&
            read<body.IndexOf("${EndIf}",guard,StringComparison.Ordinal),"NSIS only falls back to the registry when /D was omitted");
        Check(source.Contains("${AndIf} $INSTDIR != $ExplicitDir")&&source.Contains("${If} $Mode != \"Update\"")&&
            source.Contains("${OrIfNot} ${FileExists} \"$INSTDIR\\DeskGrid.exe\""),
            "NSIS section accepts explicit update target despite stale registration");
    }
}
}
#endif
