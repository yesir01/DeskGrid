#if VERIFY
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Text;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskGrid {
// Keep the earlier no-overwrite portal checks on the same Shell path as paste.
static class PortalCopy {
    internal static string[] Plan(string folder,string[] files){
        bool duplicate;
        var paths=Recycle.TransferSources(files,folder,false,new string[0],out duplicate);
        if(duplicate)throw new IOException("Duplicate source");
        return paths.Select(p=>Path.Combine(folder,Path.GetFileName(p))).ToArray();
    }
    internal static void Execute(string[] files,string[] targets){
        if(!Recycle.Transfer(IntPtr.Zero,files,Path.GetDirectoryName(targets.First()),false,false,new Recycle.Guard()))
            throw new IOException("Copy aborted");
    }
}
static partial class Win {
    internal static bool CheckShortcut(string path,string expected){
        Recycle.CheckFixture(path);
        object link=new ShellLink();
        try{
            ((IPersistFile)link).Load(path,0);
            var shell=(IShellLinkW)link;
            var args=new StringBuilder(1024);var icon=new StringBuilder(1024);int index;
            shell.GetArguments(args,args.Capacity);shell.GetIconLocation(icon,icon.Capacity,out index);
            return args.ToString()==expected&&icon.Length>0&&icon.ToString().EndsWith(".dll",StringComparison.OrdinalIgnoreCase);
        }finally{Marshal.ReleaseComObject(link);}
    }
}
partial class GroupView {
    internal bool HeaderOpacity(bool hover,bool focus,double opacity){
        SetHeader(hover,focus);
        return head.Opacity==opacity;
    }
    internal bool BandTests(int from,int to,bool add,bool click){
        var first=tiles[shown[from].Path];var end=tiles[shown[to].Path];
        var start=first.TranslatePoint(new Point(2,2),body);
        var finish=end.TranslatePoint(new Point(end.ActualWidth-2,end.ActualHeight-2),body);
        BeginBand(start,add);TrackBand(click?start:finish);
        bool drawnBand=band!=null;
        EndBand(true);
        return drawnBand!=click&&band==null&&bandBase==null;
    }
    internal bool CheckThreshold(){
        BeginBand(new Point(1,1),false);
        TrackBand(new Point(5,1));
        bool wait=band==null;
        TrackBand(new Point(6,1));
        bool active=band!=null&&bandScroll.IsEnabled;
        RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,0){RoutedEvent=Mouse.LostMouseCaptureEvent});
        return wait&&active&&band==null&&bandBase==null&&!bandScroll.IsEnabled;
    }
    internal bool CheckBandCancel(){
        BeginBand(new Point(),false);TrackBand(new Point(85,70));
        bool valid=band!=null&&band.Parent==body&&!band.IsHitTestVisible;
        return valid&&CancelBand()&&band==null&&!bandScroll.IsEnabled;
    }
    internal bool CheckHitTest(){
        return BlankContent(scroll)&&BlankContent(wrap)&&!BlankContent(tiles.First().Value.Child)&&
            !BlankContent(grip)&&!BlankContent(new System.Windows.Controls.Primitives.ScrollBar());
    }
    internal int ColumnsForTest{get{return TileColumns;}}
    internal int RenderedTiles{get{return drawn;}}
    internal int SelectedItems{get{return selected.Count;}}
    internal bool SelectionKey(Key key,bool shift=false){return NavigateItems(key,shift);}
    internal void TestPaste(){Paste();}
}
static partial class Frost {
    internal static void TestScreens(Rect[] screens,Dictionary<Rect,string> paths,string transcoded,string registered){
        SetMonitors(screens,paths.Select(p=>Tuple.Create(p.Key,p.Value)).ToList(),transcoded,registered,Position.Fill,Colors.Black);
    }
    internal static BitmapSource TestSurface(Rect screen){return Surface(screen);}
    internal static BitmapSource TestBlur(Rect screen){return Blurred(screen,12);}
}
static partial class Verification {
    static MenuItem Command(ItemsControl parent,string label){
        return parent.Items.OfType<MenuItem>().Single(m=>object.Equals(m.Header,label));
    }
    static void InvokeCommand(ItemsControl parent,string label){
        Command(parent,label).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }
    static void PhaseThreeFiles(Hub h,string root){
        var desk=h.Desk;
        var tab=h.S.Groups[2].Tab;string desktop=h.Roots.First();
        var source=Directory.CreateDirectory(Path.Combine(root,"from")).FullName;
        var portal=Directory.CreateDirectory(Path.Combine(root,"target")).FullName;
        var inner=Directory.CreateDirectory(Path.Combine(portal,"browsing")).FullName;
        var folder=Path.Combine(source,"bundle");
        AddFiles(folder,new[]{"leaf.txt"});AddFiles(source,new[]{"cut.txt"});
        var paths=new[]{Path.Combine(source,"cut.txt"),folder};
        var view=new GroupView(desk,h.S.Groups[2]);view.TestSelection(paths);
        var fileMenu=view.BuildItemMenu(new Entry(paths[0]));
        var background=desk.BuildDesktopMenu(new Point());
        Check(!Command(background,"粘贴").IsEnabled&&Command(background,"粘贴").InputGestureText=="Ctrl+V",
            "desktop disables paste for an empty clipboard");
        Check(Command(fileMenu,"剪切文件").InputGestureText=="Ctrl+X"&&Command(fileMenu,"复制文件").InputGestureText=="Ctrl+C",
            "item cut and copy advertise shortcuts");
        var drop=new DataObject(DataFormats.FileDrop,paths);
        Check(!Recycle.IsMove(drop),"missing drop effect defaults to copy");
        drop.SetData("Preferred DropEffect",new byte[]{2,0},false);
        Check(!Recycle.IsMove(drop),"truncated effect cannot cause a move");
        drop.SetData("Preferred DropEffect",new byte[]{2,0,0,0},false);
        Check(Recycle.IsMove(drop),"four-byte move effect parses from a byte array");
        var padded=new DataObject(DataFormats.FileDrop,paths);
        padded.SetData("Preferred DropEffect",new MemoryStream(new byte[]{2,0,0,0,0,0,0,0}),true);
        Check(Recycle.IsMove(padded),"padded Win32 HGLOBAL drop effect stream still parses move");
        Check(new Recycle.Guard(false).PreDeleteItem(0,IntPtr.Zero)==0&&new Recycle.Guard(true).PreDeleteItem(0,IntPtr.Zero)<0,
            "transfer sink allows cross-volume source cleanup while recycle guard vetoes permanent delete");
        var allowed=GroupView.OutgoingEffects;
        Check(Recycle.DropEffect(portal,paths,0,allowed)==DragDropEffects.Move&&
            Recycle.DropEffect(portal,paths,DragDropKeyStates.ControlKey,allowed)==DragDropEffects.Copy,
            "same drive defaults to move and Ctrl requests copy");
        string remote=Path.GetPathRoot(portal).StartsWith("X",StringComparison.OrdinalIgnoreCase)?@"Y:\other":@"X:\other";
        Check(Recycle.DropEffect(remote,paths,0,allowed)==DragDropEffects.Copy&&
            Recycle.DropEffect(remote,paths,DragDropKeyStates.ShiftKey,allowed)==DragDropEffects.Move&&
            Recycle.DropEffect(remote,paths,DragDropKeyStates.ShiftKey,DragDropEffects.Copy)==DragDropEffects.None,
            "cross drive copy, Shift move and source restrictions");
        InvokeCommand(fileMenu,"复制文件");
        var copied=Recycle.TestClipboard;
        Check(((MemoryStream)copied.GetData("Preferred DropEffect",false)).ToArray().SequenceEqual(new byte[]{1,0,0,0})&&
            !Recycle.IsMove(copied)&&((string[])copied.GetData(DataFormats.FileDrop)).Length==2,
            "copy writes CF_HDROP and DWORD copy");
        Check(Command(view.BuildGroupMenu(),"粘贴").IsEnabled,"valid file drop enables group paste");
        Recycle.Paste(desk,tab,null);
        string desktopFile=Path.Combine(desktop,"cut.txt"),desktopFolder=Path.Combine(desktop,"bundle");
        Check(File.Exists(desktopFile)&&File.Exists(Path.Combine(desktopFolder,"leaf.txt"))&&
            File.Exists(paths[0])&&File.Exists(Path.Combine(folder,"leaf.txt")),"Shell copies a file and directory tree without removing originals");
        Check(tab.Pins.Count==2&&tab.Pins.Contains(desktopFile)&&tab.Pins.Contains(desktopFolder),"regular paste pins actual desktop paths");
        Check(!Recycle.RunTransfer(desk,new[]{desktopFile},desktop,true,null)&&File.Exists(desktopFile),
            "moving to the same directory does nothing");
        Recycle.RunTransfer(desk,new[]{desktopFile},desktop,false,tab);
        Check(Directory.GetFiles(desktop).Length==2&&tab.Pins.Count==3&&tab.Pins.All(p=>File.Exists(p)||Directory.Exists(p)),
            "same directory copy pins the Shell-generated duplicate");
        Check(!Recycle.CanMoveSource(desktop,h.Roots)&&!Recycle.CanMoveSource(Path.GetDirectoryName(Win.Exe),h.Roots)&&
            !Recycle.CanMoveSource(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),h.Roots)&&
            !Recycle.CanMoveSource(Store.Home,h.Roots)&&Recycle.CanMoveSource(desktopFile,h.Roots),
            "outgoing cut and drag exclude program, profile and desktop roots but permit their files");
        bool refused=false;
        try{Recycle.RunTransfer(desk,new[]{desktop},portal,true,null);}catch(IOException){refused=true;}
        Check(refused&&Directory.Exists(desktop),"desktop root move is rejected before calling Shell");
        refused=false;
        try{Recycle.CheckFixture(Path.Combine(root,@"..\..\outside"));}catch(IOException){refused=true;}
        Check(refused,"verification rejects paths outside the run folder before any I/O");
        refused=false;
        try{Recycle.RunTransfer(desk,new[]{folder},folder,false,null);}catch(IOException){refused=true;}
        Check(refused,"a directory cannot be copied inside itself");
        h.S.Pin(tab,paths);tab.Order.AddRange(paths);tab.Order.Add(Path.Combine(folder,"leaf.txt"));
        InvokeCommand(fileMenu,"剪切文件");
        var cut=Recycle.TestClipboard;
        Check(((MemoryStream)cut.GetData("Preferred DropEffect",false)).ToArray().SequenceEqual(new byte[]{2,0,0,0})&&
            Recycle.IsMove(cut),"cut writes DWORD move");
        // Test custom-icon directory (FileAttributes.System on folder) move and Fence-to-Fence cut/paste repinning.
        var customIconDir=Directory.CreateDirectory(Path.Combine(source,"custom-icon-folder")).FullName;
        AddFiles(customIconDir,new[]{"note.txt"});
        var dirAttr=File.GetAttributes(customIconDir);
        File.SetAttributes(customIconDir,dirAttr|FileAttributes.System);
        try{
            Check(Recycle.RunTransfer(desk,new[]{customIconDir},inner,true,null)&&
                !Directory.Exists(customIconDir)&&File.Exists(Path.Combine(inner,@"custom-icon-folder\note.txt")),
                "custom-icon folder with System attribute can still be cut and moved");
        }finally{
            string movedDir=Path.Combine(inner,"custom-icon-folder");
            if(Directory.Exists(movedDir)){File.SetAttributes(movedDir,dirAttr);Directory.Delete(movedDir,true);}
        }
        string pubDir=Directory.CreateDirectory(Path.Combine(root,"public-desktop")).FullName;
        string publicShortcut=Path.Combine(pubDir,"共享快捷.txt");
        File.WriteAllText(publicShortcut,"shared");
        var prevRoots=h.Roots;
        h.Roots=new[]{desktop,pubDir};
        try{
            var otherGroupTab=h.S.Groups[0].Tab;
            h.S.Pin(otherGroupTab,new[]{desktopFile,publicShortcut});
            Recycle.PutFiles(new[]{desktopFile,publicShortcut},true,h.Roots);
            Recycle.Paste(desk,tab,null);
            Check(tab.Pins.Contains(desktopFile)&&tab.Pins.Contains(publicShortcut)&&
                !otherGroupTab.Pins.Contains(desktopFile)&&!otherGroupTab.Pins.Contains(publicShortcut)&&
                File.Exists(publicShortcut)&&!File.Exists(Path.Combine(desktop,"共享快捷.txt"))&&Recycle.TestClipboard==null,
                "cut and paste between ordinary groups repins user and public desktop items in place without UAC move");
        }finally{
            h.Roots=prevRoots;
            if(File.Exists(publicShortcut))File.Delete(publicShortcut);
            tab.Unpin(new[]{publicShortcut});
        }
        // Re-stage cut clipboard for portal cut-paste test below.
        InvokeCommand(fileMenu,"剪切文件");
        cut=Recycle.TestClipboard;
        var portalBox=h.S.Groups[1];portalBox.Tab.Folder=portal;
        desk.Folders[portalBox.Tab.Id]=inner;
        var target=new GroupView(desk,portalBox);
        Check(Command(target.BuildGroupMenu(),"粘贴").IsEnabled&&
            !target.BuildGroupMenu().Items.OfType<MenuItem>().Any(i=>object.Equals(i.Header,"添加系统入口")),
            "portal offers paste but keeps system link creation on desktop and regular groups");
        target.TestPaste();
        Check(!File.Exists(paths[0])&&!Directory.Exists(folder)&&File.Exists(Path.Combine(inner,"cut.txt"))&&
            File.Exists(Path.Combine(inner,@"bundle\leaf.txt")),"cut paste moves a file and entire folder into current portal navigation");
        Check(!tab.Pins.Intersect(paths).Any()&&tab.Order.Count==0&&tab.Pins.Contains(desktopFile),
            "completed moves clean obsolete pins, order and descendants only");
        Check(!Command(view.BuildGroupMenu(),"粘贴").IsEnabled,"stale cut paths disable paste");
        string external=Path.Combine(source,"external.txt");
        File.WriteAllText(external,"copied");Recycle.PutFiles(new[]{external},false,h.Roots);
        InvokeCommand(desk.BuildDesktopMenu(new Point()),"粘贴");
        Check(File.Exists(Path.Combine(desktop,"external.txt"))&&tab.Pins.Count==3,"desktop paste creates a copy without pinning to the last group");
        h.S.Pin(tab,new[]{external});tab.Order.Add(external);
        view.FinishFileDrag(DragDropEffects.Move,new[]{external});
        Check(tab.Pins.Contains(external)&&tab.Order.Contains(external),"move result alone cannot discard a still-present source");
        File.Move(external,external+".moved");
        view.FinishFileDrag(DragDropEffects.Move,new[]{external});
        Check(!tab.Pins.Contains(external)&&!tab.Order.Contains(external),"external move removes references after source disappearance");
        Recycle.TestClipboard=null;
        target.Retire();view.Retire();
        PhaseThreeLinks(h,inner);
    }
    static void PhaseThreeLinks(Hub h,string inner){
        string desktop=h.Roots.First();
        var box=h.S.Groups[2];
        var group=new GroupView(h.Desk,box);
        var system=Command(group.BuildGroupMenu(),"添加系统入口");
        var menu=Command(h.Desk.BuildDesktopMenu(new Point()),"添加系统入口");
        Check(system.Items.Count==4&&menu.Items.Count==4,"four independent system links in desktop and regular group menus");
        foreach(string name in new[]{"此电脑","回收站","控制面板","个人文件夹"}){
            InvokeCommand(system,name);
            string path=Path.Combine(desktop,name+".lnk");
            var entry=new Entry(path);
            Check(box.Tab.Pins.Contains(path)&&entry.Target().EndsWith("explorer.exe",StringComparison.OrdinalIgnoreCase)&&
                Win.IsRecycle(entry)==(name=="回收站"),"Explorer shortcut and correct recycle detection "+name);
        }
        Check(Win.CheckShortcut(Path.Combine(desktop,"此电脑.lnk"),"shell:MyComputerFolder")&&
            Win.CheckShortcut(Path.Combine(desktop,"回收站.lnk"),"shell:RecycleBinFolder")&&
            Win.CheckShortcut(Path.Combine(desktop,"控制面板.lnk"),"shell:ControlPanelFolder")&&
            Win.CheckShortcut(Path.Combine(desktop,"个人文件夹.lnk"),"\""+Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)+"\""),
            "all four shortcuts persist the exact arguments and stock icon locations");
        var recycle=new Entry(Path.Combine(desktop,"回收站.lnk"));
        Check(Command(group.BuildItemMenu(recycle),"清空回收站…")!=null&&
            Win.RecycleName("::{645ff040-5081-101b-9f08-00aa002f954e}")&&!Win.RecycleName("回收站.lnk"),
            "recycle menu checks the actual shell command or namespace ID");
        var bytes=File.ReadAllBytes(recycle.Path);
        h.S.Pin(h.S.Groups[0].Tab,new[]{recycle.Path});
        InvokeCommand(system,"回收站");
        Check(bytes.SequenceEqual(File.ReadAllBytes(recycle.Path))&&box.Tab.Pins.Contains(recycle.Path)&&
            !h.S.Groups[0].Tab.Pins.Contains(recycle.Path),"same-name shortcut is reused and repinned without overwriting");
        group.Retire();
        var inactive=new Shelf{Name="归档入口",Folder=inner};
        box.Tabs.Add(inactive);
        box.Tabs.Add(new Shelf{Name="离线",Folder=@"\\offline.invalid\share"});
        var task=h.Desk.FindPortals(CancellationToken.None);
        Check(task.Wait(5000)&&task.Result.Count==3&&task.Result.Any(p=>p.Item1==Path.Combine(inner,"cut.txt")&&
            p.Item2.Contains("归档入口")&&p.Item2.Contains("[文件夹入口]"))&&task.Result.All(p=>!p.Item1.EndsWith("leaf.txt")),
            "global results include inactive local portals, labels and direct children only, skipping UNC");
        Check(h.Desk.FindPortals(new CancellationToken(true)).Result.Count==0,"canceling global search stops portal enumeration");
        bool searchReady=false,location=false,actions=false;
        dialogError=null;
        answerDialog=delegate(Window window){
            var search=Descend<TextBox>(window).Single();
            var list=Descend<ListBox>(window).Single();
            search.Text="归档入口";
            for(int i=0;i<80&&list.Items.Count==0;i++)Drain(25);
            searchReady=list.Items.Count==2&&list.SelectedItem!=null;
            location=Descend<Button>(window).Any(b=>object.Equals(b.Content,"打开所在位置")&&b.IsEnabled);
            actions=list.ContextMenu.Items.OfType<MenuItem>().Select(m=>(string)m.Header).SequenceEqual(new[]{"打开","打开所在位置","复制路径"});
        };
        h.Desk.Find();
        if(dialogError!=null)throw dialogError;
        Check(searchReady&&location&&actions,"global dialog refreshes a pending query and enables selected-result actions");
        box.Tabs.RemoveRange(1,box.Tabs.Count-1);
    }
    static void PhaseThreeSelection(Hub h,string root){
        var box=h.S.Groups[2];box.W=430;box.H=280;box.AutoHeader=true;
        var files=Enumerable.Range(0,146).Select(i=>"file-"+i.ToString("D3")+".txt").ToArray();
        var dir=Path.Combine(root,"select");
        AddFiles(dir,files);
        var items=Entry.Read(dir).OrderBy(e=>e.Name).ToList();
        box.Tab.Sort="名称";h.Bins[box.Tab.Id]=items;
        var view=new GroupView(h.Desk,box);
        view.Measure(new Size(box.W,box.H));view.Arrange(new Rect(0,0,box.W,box.H));view.UpdateLayout();
        var first=Descend<Border>(view).First(b=>b.Tag is Entry);
        var point=first.TranslatePoint(new Point(),view);
        Check(view.HeaderOpacity(false,false,0)&&view.HeaderOpacity(true,false,1)&&
            view.HeaderOpacity(false,false,0)&&view.HeaderOpacity(false,true,1),"auto header hides when idle and returns on hover or focus");
        view.HoverMenu(true);
        Check(view.HeaderOpacity(false,false,1)&&first.TranslatePoint(new Point(),view)==point,"menu holds header visible without moving icons");
        view.HoverMenu(false);view.Marked(true);
        Check(view.HeaderOpacity(false,false,1),"group multi-selection keeps the title visible");
        view.Marked(false);view.UpdateLayout();
        Check(Command(Command(view.BuildGroupMenu(),"显示选项"),"平时隐藏标题栏（移入显示）").IsChecked,"auto header menu reflects current setting");
        box.AutoHeader=false;
        Check(!view.Matches(box),"auto header participates in view invalidation");
        box.AutoHeader=true;
        string layout=Path.Combine(root,"layout.json");Store.Save(h.S,layout);
        Check(Store.Read(layout).Groups[2].AutoHeader,"auto header persists in layout.json");
        string old=File.ReadAllText(layout).Replace("\"AutoHeader\":true,","").Replace("\"AutoHeader\":false,","");
        File.WriteAllText(layout,old);
        Check(!old.Contains("AutoHeader")&&Store.Read(layout).Groups.All(g=>!g.AutoHeader),"legacy layouts keep their visible headers");
        Check(view.CheckHitTest(),"band starts on content only, excluding tiles, thumbs and scrollbars");
        Check(view.BandTests(0,1,false,false)&&view.HasSelection(items[0].Path)&&view.HasSelection(items[1].Path)&&view.SelectedItems==2,
            "band intersects the first two arranged tiles");
        Check(view.BandTests(3,3,true,false)&&view.HasSelection(items[3].Path)&&view.SelectedItems==3,"Ctrl band unions with the original selection");
        Check(view.BandTests(2,2,false,false)&&view.SelectedItems==1&&view.HasSelection(items[2].Path),"plain band replaces selection");
        Check(view.BandTests(0,0,false,true)&&view.SelectedItems==0,"blank click below threshold clears selection");
        Check(view.CheckThreshold(),"strict four-pixel threshold and lost capture stop edge scrolling");
        Check(view.CheckBandCancel(),"cancel removes the selection overlay and stops scrolling");
        view.ClearSelection();
        Check(view.SelectionKey(Key.Home)&&view.HasSelection(items[0].Path),"Home selects first item");
        Check(view.SelectionKey(Key.Right)&&view.HasSelection(items[1].Path)&&view.SelectedItems==1,"Right advances one tile");
        Check(view.SelectionKey(Key.Down)&&view.HasSelection(items[1+view.ColumnsForTest].Path),"Down advances one visual row");
        Check(view.SelectionKey(Key.Up)&&view.SelectionKey(Key.Left)&&view.HasSelection(items[0].Path),"Up and Left reverse movement");
        Check(view.SelectionKey(Key.Right,true)&&view.SelectionKey(Key.Right,true)&&view.SelectedItems==3&&
            view.HasSelection(items[0].Path)&&view.SelectionKey(Key.Left,true)&&view.SelectedItems==2,"Shift extends and shrinks from a stable anchor");
        Check(view.RenderedTiles<items.Count&&view.SelectionKey(Key.End)&&view.HasSelection(items.Last().Path)&&
            view.RenderedTiles==items.Count,"End draws missing batches and selects the last item");
        view.Retire();
        box.Fold=true;
        var closed=new GroupView(h.Desk,box);
        Check(closed.HeaderOpacity(false,false,1),"folded header remains reachable");closed.Retire();
    }
    static Color Pixel(BitmapSource image,int x,int y){
        var bytes=new byte[4];
        image.CopyPixels(new Int32Rect(x,y,1,1),bytes,4,0);
        return Color.FromRgb(bytes[2],bytes[1],bytes[0]);
    }
    static BitmapSource TestStripe(Color left,Color right){
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.DrawRectangle(new SolidColorBrush(left),null,new Rect(0,0,20,20));
            dc.DrawRectangle(new SolidColorBrush(right),null,new Rect(20,0,20,20));
        }
        var image=new RenderTargetBitmap(40,20,96,96,PixelFormats.Pbgra32);image.Render(visual);image.Freeze();return image;
    }
    static void WriteStripe(string file,Color color){
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(TestStripe(color,color)));
        using(var stream=File.Create(file))png.Save(stream);
    }
    static void PhaseThreeWallpaper(string root){
        var bars=TestStripe(Colors.Red,Colors.Blue);
        Func<Frost.Position,BitmapSource> sample=pos=>Frost.Surface(bars,new Size(40,20),pos,Colors.Green,120,100,1);
        var center=sample(Frost.Position.Center);var tile=sample(Frost.Position.Tile);
        var fit=sample(Frost.Position.Fit);var fill=sample(Frost.Position.Fill);
        Check(Pixel(center,32,50)==Colors.Green&&Pixel(center,46,50)==Colors.Red&&Pixel(center,76,50)==Colors.Blue&&
            Pixel(center,46,35)==Colors.Green,"Center draws exactly 40 by 20 native pixels at the midpoint");
        Check(Pixel(tile,8,9)==Colors.Red&&Pixel(tile,28,9)==Colors.Blue&&Pixel(tile,48,29)==Colors.Red&&
            Pixel(tile,108,89)==Colors.Blue,"Tile repeats native pixels on both axes");
        Check(Pixel(fit,10,50)==Colors.Red&&Pixel(fit,105,50)==Colors.Blue&&Pixel(fit,10,8)==Colors.Green,
            "Fit preserves the desktop color above and below the image");
        Check(Pixel(fill,10,8)==Colors.Red&&Pixel(fill,106,91)==Colors.Blue,"Fill covers all four edges and crops symmetrically");
        var scaled=Frost.Surface(bars,new Size(80,40),Frost.Position.Center,Colors.Green,120,100,.5);
        Check(Pixel(scaled,32,50)==Colors.Green&&Pixel(scaled,46,50)==Colors.Red,"center uses physical pixel dimensions before downsampling");
        string first=Path.Combine(root,"screen.png"),fallback=Path.Combine(root,"TranscodedWallpaper"),registered=Path.Combine(root,"old.png");
        WriteStripe(first,Colors.Red);WriteStripe(fallback,Colors.Blue);WriteStripe(registered,Colors.Green);
        var a=new Rect(-400,0,400,300);var b=new Rect(0,0,400,300);
        var paths=new Dictionary<Rect,string>{{a,first},{b,""}};
        Frost.UseFixture(null);
        try{
            Frost.TestScreens(new[]{a,b},paths,fallback,registered);
            var original=Frost.TestSurface(b);
            Check(Pixel(Frost.TestSurface(a),18,18)==Colors.Red&&Pixel(original,18,18)==Colors.Blue&&
                Pixel(Frost.TestBlur(a),18,18)==Colors.Red&&Pixel(Frost.TestBlur(b),18,18)==Colors.Blue,
                "equal-size monitors keep independent surfaces and blur caches with an empty COM path");
            Frost.TestScreens(new[]{a,b},paths,fallback,registered);
            Check(object.ReferenceEquals(original,Frost.TestSurface(b)),"unchanged transcoded wallpaper reuses the cached surface");
            WriteStripe(fallback,Colors.Yellow);File.SetLastWriteTimeUtc(fallback,DateTime.UtcNow.AddMinutes(1));
            Frost.TestScreens(new[]{a,b},paths,fallback,registered);
            Check(Pixel(Frost.TestSurface(b),18,18)==Colors.Yellow,"TranscodedWallpaper timestamp refreshes a slideshow transition");
            paths.Clear();
            Frost.TestScreens(new[]{a,b},paths,fallback+".missing",registered);
            Check(Pixel(Frost.TestSurface(a),18,18)==Colors.Green,"registry image remains the final fallback without COM and transcoded files");
            // Mixed-DPI multi-monitor test: physical rect from IDesktopWallpaper differs in scale from Screen logical rect.
            var mixedReported=new Dictionary<Rect,string>{{new Rect(-600,0,600,450),first},{b,registered}};
            Frost.TestScreens(new[]{a,b},mixedReported,fallback+".missing",registered);
            Check(Pixel(Frost.TestSurface(a),18,18)==Colors.Red&&Pixel(Frost.TestSurface(b),18,18)==Colors.Green,
                "mixed-DPI multi-monitor order matches per-monitor wallpaper when physical and logical rects differ");
        }finally{Frost.UseFixture(Sample());}
    }
    static void PhaseThreeChecks(){
        var root=Directory.CreateDirectory(Path.Combine(Root,"phase-three")).FullName;
        string desktop=Directory.CreateDirectory(Path.Combine(root,"desktop")).FullName;
        var h=new Hub{S=State.Initial(Win.Work),Roots=new[]{desktop}};
        try{
            h.Desk=new Board(h){Opacity=0};
            PhaseThreeWallpaper(root);
            PhaseThreeFiles(h,root);
            PhaseThreeSelection(h,root);
        }finally{
            Recycle.TestClipboard=null;h.Cleanup();if(h.Desk!=null)h.Desk.Close();
        }
    }
}
}
#endif
