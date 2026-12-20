#if VERIFY
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using PixelRect=System.Drawing.Rectangle;

namespace DeskGrid {
partial class Hub {
    internal bool ScanScheduled{get{return refresh.IsEnabled;}}
    internal void StopScheduledScan(){refresh.Stop();}
}
partial class GroupView {
    internal bool HasSelection(string path){return selected.Contains(path);}
    internal int FolderVersion{get{return version;}}
}
partial class Board {
    internal int HookCount{get{return hooks.Count(h=>h!=IntPtr.Zero);}}
    internal bool Watching{get{return surfaceWatch.IsEnabled;}}
    internal double WatchMs{get{return surfaceWatch.Interval.TotalMilliseconds;}}
    internal bool ChangeScheduled{get{return surfaceChange.IsEnabled;}}
    internal void NotifyForeground(){OnSurfaceEvent(hooks[0],ForegroundEvent,IntPtr.Zero,0,0,0,0);}
}
sealed partial class IconBank {
    internal IconBank(Func<Entry,double,BitmapSource> loader):this(){extract=loader;}
    internal bool CheckRecency(BitmapSource bitmap){
        BitmapSource hit;
        for(int i=0;i<Limit;i++)Remember("test"+i,bitmap);
        if(!Lookup("test0",out hit)||hit!=bitmap)return false;
        Remember("overflow",bitmap);
        return cache.Count==Limit+1-Trim&&cache.Count==recency.Count&&Lookup("test0",out hit)&&
            !Lookup("test1",out hit)&&Lookup("overflow",out hit)&&hit==bitmap;
    }
    internal void ExpireFailure(Entry entry){
        cache[Key(entry,32)].Value.Expires=DateTime.MinValue;
    }
}
static partial class Verification {
    static void AwaitIcons(IconBank bank){
        for(int i=0;i<100&&bank.Loading;i++)Drain(20);
    }
    static void PhaseTwoIcons(Entry file){
        var large=Win.IconFor(file,48);
        var jumbo=Win.IconFor(file,64);
        Check(Win.IconTier(36)==0&&Win.IconTier(37)==2&&Win.IconTier(56)==2&&Win.IconTier(57)==4,
            "icon tiers distinguish regular, extra large and jumbo");
        Check(large!=null&&large.IsFrozen&&large.PixelWidth>=48&&jumbo!=null&&jumbo.IsFrozen&&jumbo.PixelWidth>=256,
            "system image lists provide frozen HD icons, widths "+(large==null?0:large.PixelWidth)+" / "+(jumbo==null?0:jumbo.PixelWidth));
        var compact=IconBank.CompactIcon(jumbo);
        Check(compact.IsFrozen&&compact.PixelWidth==128&&compact.PixelHeight==128,"cached jumbo icon owns a reduced pixel buffer");
        int calls=0,received=0;
        var bank=new IconBank(delegate(Entry item,double size){
            Interlocked.Increment(ref calls);
            return size<=36?null:size<=56?large:jumbo;
        });
        try{
            Check(bank.CheckRecency(large),"LRU trims only the oldest batch and retains a touched entry");
            Action<BitmapSource> accept=delegate{received++;};
            bank.Get(file,accept,32,()=>true);AwaitIcons(bank);
            Check(!bank.Loading&&calls==0&&received==0,"fully canceled job skips extraction and releases waiters");
            bank.Get(file,accept);AwaitIcons(bank);
            bank.Get(file,accept);AwaitIcons(bank);
            Check(!bank.Loading&&calls==1&&received==0,"negative cache suppresses repeated failure without a pending waiter");
            bank.ExpireFailure(file);
            bank.Get(file,accept);AwaitIcons(bank);
            Check(calls==2&&!bank.Loading,"expired negative cache retries once");
            bank.Get(file,accept,48,()=>true);
            bank.Get(file,accept,48,()=>false);
            bank.Get(file,accept,64);AwaitIcons(bank);
            Check(!bank.Loading&&calls==4&&received==2,"live coalesced waiter survives cancellation and both HD tiers load");
            bank.Get(file,accept,40);bank.Get(file,accept,80);
            Check(calls==4&&received==4,"HD cache hits share only their own resolution tier");
        }finally{bank.Stop();}
    }
    static void PhaseTwoScan(Hub h,string folder){
        string link=Path.Combine(Root,"phase-two.lnk");
        File.Copy(h.Files.First(e=>e.Ext==".lnk").Path,link);
        var first=new Entry(link);var second=new Entry(link);var changed=new Entry(link);
        string target=first.Target();
        Check(target.EndsWith("notepad.exe",StringComparison.OrdinalIgnoreCase),"IShellLinkW reads a stored path without resolving");
        string moved=link+".moved";
        File.Move(link,moved);
        try{
            Check(second.Target()==target,"shortcut target survives a new Entry without reopening the missing file");
            changed.Modified=changed.Modified.AddSeconds(1);
            Check(changed.Target()==link,"modification ticks invalidate the shortcut target cache and failure falls back to path");
        }finally{File.Move(moved,link);}
        var s=h.S;var tab=s.Groups[2].Tab;
        string missing=Path.Combine(folder,"offline.txt"),local=Path.Combine(folder,"pinned.txt");
        File.WriteAllText(local,"pinned");
        s.Pin(tab,new[]{missing,local,link});
        s.Rules.Insert(0,new Rule{Kind="目标路径",Value="*notepad.exe",To=tab.Id});
        var scan=h.ReadFiles().Result;
        Check(scan.Files.Where(e=>e.Ext==".lnk").All(e=>e.Destination!=null)&&scan.ExternalPins[link].Destination==target,
            "background scan warms desktop and pinned shortcut targets");
        Check(scan.MissingPins.Contains(missing.ToUpperInvariant())&&scan.ExternalPins.Count==2&&scan.Errors.Count==0,
            "unavailable external pin is isolated from desktop errors");
        h.Files=scan.Files;h.ExternalPins=scan.ExternalPins;h.MissingPins=scan.MissingPins;
        // Recreate a missing file and remove a present one. Only memory can now
        // produce the previous scan's answers, even on a very fast disk.
        File.WriteAllText(missing,"recovered");File.Move(local,local+".moved");
        string unc=@"\\offline.invalid\share\cached.txt";
        h.MissingPins.Add(unc);s.Pin(tab,new[]{unc});
        h.Bind();h.Bind();
        Check(h.Missing==2&&!h.Bins[tab.Id].Any(e=>e.Path==missing)&&
            h.Bins[tab.Id].Any(e=>object.ReferenceEquals(e,scan.ExternalPins[local])),
            "repeated Bind uses positive and negative pin snapshots including a known missing UNC path");
        string fresh=Path.Combine(folder,"fresh.txt");File.WriteAllText(fresh,"new");
        s.Pin(tab,new[]{fresh});h.Bind();
        var cached=h.ExternalPins[fresh];h.Bind();
        Check(h.Bins[tab.Id].Contains(cached),"new local pin is read synchronously only once");
        tab.Pins.Clear();
        var automatic=h.Files.First(e=>e.Ext==".lnk");
        automatic.Destination=null;
        h.Bind();
        Check(automatic.Destination!=null&&h.Bins[tab.Id].Contains(automatic),
            "new target rule can reuse a warm native result on a fresh desktop entry");
        s.Rules.RemoveAt(0);
        h.Running=true;
        try{
            string unknown=@"\\offline.invalid\share\new.txt";
            s.Pin(tab,new[]{unknown});h.Bind();
            Check(h.ScanScheduled&&h.Missing==1&&!h.MissingPins.Contains(unknown)&&!h.ExternalPins.ContainsKey(unknown),
                "unknown UNC pin schedules a scan without guessing a permanent failure");
        }finally{
            // No dispatcher pump while the fictional share is in the layout.
            h.StopScheduledScan();tab.Pins.Clear();h.Running=false;h.Bind();
        }
    }
    static void PhaseTwoHost(Board d){
        Check(d.Watching&&d.WatchMs==1500&&d.HookCount==3,"three WinEvent subscriptions and 1500 ms fallback while visible");
        d.NotifyForeground();d.NotifyForeground();
        Check(d.ChangeScheduled,"foreground changes are coalesced by the dispatcher");
        d.Hide();
        Check(!d.Watching&&!d.ChangeScheduled&&d.HookCount==0,"hide stops pending maintenance and unhooks WinEvents");
        d.Show();Drain(90);
        Check(d.Watching&&d.HookCount==3,"show restores one set of WinEvent subscriptions");
        int priorRevision=Frost.Revision;
        var priorArea=d.Area;
        d.SchedulePosition(checkDisplay:true);Drain(120);
        Check(d.Area==priorArea&&Frost.Revision==priorRevision,"unchanged display notification reuses geometry and wallpaper");
        d.SchedulePosition(checkDisplay:true);d.SchedulePosition();Drain(120);
        Check(Frost.Revision>priorRevision,"explicit material reset wins when coalesced with display notification");
        var startup=new Board.StartupPeriod();
        Check(!startup.Due(true,false)&&!startup.Due(false,false)&&!startup.Due(true,false)&&
            !startup.Due(true,false)&&startup.Due(true,false)&&!startup.Due(true,false),"logon waits for stable loads and runs only once");
        startup=new Board.StartupPeriod();
        Check(!startup.Due(true,false)&&!startup.Due(true,true)&&!Enumerable.Range(0,25).Any(i=>startup.Due(true,false)),
            "interaction cancels the startup pass for this session");
        startup=new Board.StartupPeriod();
        Check(!Enumerable.Range(0,24).Any(i=>startup.Due(i>=20,false)),"startup cannot reclaim late after a slow scan");
        var idle=new Board.IdlePeriod();
        Check(!idle.Due(0,true)&&!idle.Due(34,true)&&!idle.Due(35,false)&&!idle.Due(36,true)&&
            !idle.Due(70,true)&&idle.Due(71,true),"occlusion requires 35 continuous quiet seconds");
        idle.Completed(71);
        Check(!idle.Due(72,false)&&!idle.Due(73,true)&&!idle.Due(108,true)&&idle.Due(116,true),"new idle period has a short cooldown");
        idle.Completed(116);
        Check(!idle.Due(295,true)&&idle.Due(296,true),"recheck sustained coverage after three minutes");
        idle.Reset();idle.Due(801,true);
        int generation=idle.Generation;
        idle.RetryLater();
        Check(generation!=idle.Generation&&!idle.Due(862,true)&&!idle.Due(896,true)&&idle.Due(897,true),
            "skipped trim invalidates queued work and retries only after another quiet period");
        var screen=new PixelRect(-1920,-100,1920,1080);
        Check(Board.CoversScreen("Game",screen,screen)&&Board.CoversScreen("Video",new PixelRect(-1930,-110,1940,1100),screen),
            "full monitor coverage includes exact and oversize windows on a negative monitor");
        Check(!Board.CoversScreen("Editor",new PixelRect(-1920,-100,1920,1040),screen)&&
            !Board.CoversScreen("Video",new PixelRect(-1919,-100,1920,1080),screen),
            "working area and one-pixel offsets do not count as fullscreen");
        Check(new[]{"Progman","WorkerW","Shell_TrayWnd","Shell_SecondaryTrayWnd"}.All(cls=>!Board.CoversScreen(cls,screen,screen)),
            "desktop and taskbar classes are never treated as fullscreen apps");
        d.IsPeek=true;
        Check(!d.IsFullscreenAppActive(),"peek never suspends foreground handling");
        d.IsPeek=false;
    }
    static void PhaseTwoViews(Hub h,string portal){
        var d=h.Desk;var s=h.S;
        var a=s.Groups[0];var b=s.Groups[2];var c=s.Groups[4];
        c.Tab.Folder=portal;d.Folders[c.Tab.Id]=Path.Combine(portal,"子文件夹");
        var overlay=new Border();d.Layer.Children.Add(overlay);
        h.Bind();d.Render();Drain(180);
        Func<Box,GroupView> find=box=>d.Layer.Children.OfType<GroupView>().Single(v=>v.Group==box);
        var oldA=find(a);var keep=find(b);var folder=find(c);
        int generation=folder.FolderVersion;
        var tile=Descend<Border>(keep).First(v=>v.Tag is Entry);
        var item=(Entry)tile.Tag;
        keep.TestSelection(item.Path);
        a.Tab.Name="更新标签";a.Color="#345678";
        h.Bind();d.Render();
        Check(!object.ReferenceEquals(oldA,find(a)),"edited group is replaced during Render");
        d.UpdateLayout(); // Instantiate the new header ScrollViewer template before walking its visual tree.
        Check(Descend<TextBlock>(find(a)).Any(t=>t.Text==a.Tab.Name),"edited group shows the new tab name");
        Check(object.ReferenceEquals(keep,find(b))&&keep.HasSelection(item.Path)&&Descend<Border>(keep).Contains(tile),
            "unaffected group retains instance, selected file and tile across Render");
        Check(object.ReferenceEquals(folder,find(c))&&folder.FolderVersion==generation&&overlay.Parent==d.Layer,
            "deep portal does not rescan on sibling change and canvas overlays survive");
        Check(!(tile.Effect is DropShadowEffect)&&!Descend<UIElement>(tile).Any(e=>e.Effect is DropShadowEffect)&&
            Descend<TextBlock>(tile).Single().Text==item.Title,"tile has no shader shadow and exactly one caption");
        a.Tabs.Add(new Shelf{Name="标签二"});d.Render();
        a.Tabs[1].Name="改名后的标签";d.Render();d.UpdateLayout();
        Check(Descend<TextBlock>(find(a)).Any(t=>t.Text=="改名后的标签"),"inactive tab header changes invalidate only its group");
        b.Hover=true;b.Y=Win.Work.Bottom-Box.HeaderHeight;d.Render();
        var hover=find(b);
        Click(Descend<Button>(hover).First(x=>Convert.ToString(x.ToolTip)=="展开或收起"));
        double top=hover.OnScreen.Top;
        a.Color="#765432";d.Render();
        Check(hover.HoverOpen&&object.ReferenceEquals(hover,find(b))&&hover.OnScreen.Top==top&&top<b.Y,
            "sibling render keeps an upward-opening hover panel anchored and expanded");
        Frost.UseFixture(null);
        var view=find(a);view.UpdateMaterial();
        var solid=view.Background;a.X+=3;a.Y+=4;view.UpdateMaterial();
        Check(solid is DrawingBrush&&object.ReferenceEquals(solid,view.Background),"solid glass move reuses its drawing brush");
        Frost.UseFixture(Sample());view.UpdateMaterial();
        var brush=(DrawingBrush)view.Background;
        var layer=(GeometryDrawing)((DrawingGroup)brush.Drawing).Children[0];
        var crop=(ImageBrush)layer.Brush;var before=crop.Viewbox;
        a.X+=5;a.Y+=3;view.UpdateMaterial();
        Check(object.ReferenceEquals(brush,view.Background)&&object.ReferenceEquals(crop,layer.Brush)&&before!=crop.Viewbox,
            "wallpaper drag updates the same crop and pane in place");
        a.Blur++;view.UpdateMaterial();
        Check(!object.ReferenceEquals(brush,view.Background)&&Frost.Pane(a,a.H,a.Y).IsFrozen,
            "blur change rebuilds the live pane while static previews remain frozen");
        d.Drawing=true;d.Render();
        Check(!d.Layer.Children.OfType<GroupView>().Any()&&overlay.Parent==d.Layer,"draw mode removes only group views");
    }
    static void PhaseTwoChecks(Hub original,string portal){
        var h=new Hub{S=State.Initial(Win.Work),Roots=original.Roots,Files=original.Files};
        try{
            PhaseTwoScan(h,Directory.CreateDirectory(Path.Combine(Root,"phase-two")).FullName);
            PhaseTwoIcons(new Entry(Win.Exe));
            string staleFrame=LoginFrame.Cache;
            File.WriteAllBytes(staleFrame,new byte[]{1,2,3});
            bool oldTest=Program.Test;
            try{Program.Test=false;LoginFrame.Forget();}finally{Program.Test=oldTest;}
            Check(!File.Exists(staleFrame),"legacy login bitmap cache is retired and cleaned up");
            h.Desk=new Board(h){Opacity=0};
            h.Desk.Show();Drain(90);
            PhaseTwoHost(h.Desk);
            PhaseTwoViews(h,portal);
        }finally{
            h.Cleanup();
            if(h.Desk!=null)h.Desk.Close();
        }
        Check(!h.Desk.Watching&&h.Desk.HookCount==0,"close releases all WinEvent subscriptions");
    }
}
}
#endif
