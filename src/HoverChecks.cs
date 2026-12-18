using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Web.Script.Serialization;

namespace DeskGrid {
static partial class Verification {
    static void HoverChecks(Hub h){
        Check(GroupView.RollDuration(400,400)==345&&GroupView.RollDuration(100,400)==172.5&&
            GroupView.RollDuration(1,400)==75,"full 345 ms travel with shorter reversal for partially visible content");
        Check(GroupView.StepMs(-1)==0&&GroupView.StepMs(16)==16&&GroupView.StepMs(200)==25,"frame time ignores backwards ticks and limits catch-up");
        Check(GroupView.Progress(0)==0&&GroupView.Progress(1)==1,"roll curve preserves both endpoints");
        double previous=0;
        for(int i=1;i<=1000;i++){
            double x=GroupView.Progress(i/1000.0);
            if(x<previous||x-previous>.00132)throw new InvalidOperationException("nonuniform roll curve");
            previous=x;
        }
        Check(previous==1,"continuous roll with bounded edge velocity");
        Check(GroupView.Progress(16.0/GroupView.RollMs)>.025,"first 16 ms reveal at least 2.5 percent of the pane");
        var prior=h.S;var d=h.Desk;var sample=State.Initial(Win.Work);
        var path=Path.Combine(Root,"hover.json");
        var json=new JavaScriptSerializer().Serialize(sample).Replace("\"HoverCloseMs\":0,","").Replace("\"HoverCloseMs\":null,","");
        File.WriteAllText(path,json);
        h.S=sample=Store.Read(path);
        var first=sample.Groups[0];first.Hover=true;
        Check(!json.Contains("HoverCloseMs")&&sample.HoverCloseMs==0&&first.HoverCloseMs==null,"hover delay defaults to immediate for legacy layouts");
        h.Bind();d.Chosen.Clear();d.Render();Drain(90);
        Func<GroupView> find=()=>d.Layer.Children.OfType<GroupView>().First(view=>view.Group==first);
        var v=find();
        Check(v.BuildGroupMenu().Items.OfType<MenuItem>().Any(i=>object.Equals(i.Header,"刷新分组")),"group refresh command");
        var refreshButton=Descend<Button>(v).First(q=>object.Equals(q.ToolTip,"刷新分组"));
        Click(refreshButton);Drain(100);v=find();
        Action enter=()=>v.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
        Action exit=()=>v.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent});
        enter();Check(v.HoverOpen&&v.InTransition&&GroupView.RollMs==345,"hover starts 345 ms opening transition");
        var rounded=v.Clip as System.Windows.Media.RectangleGeometry;
        Check(rounded!=null&&rounded.RadiusX==first.Radius&&rounded.RadiusY==first.Radius,"animated group keeps rounded clip");
        bool native=v.Composing,sawHandoff=false;
        EventHandler observe=delegate{
            if(v.HandingOff&&v.Opacity==1&&!v.InTransition&&v.Clip==null)sawHandoff=true;
        };
        System.Windows.Media.CompositionTarget.Rendering+=observe;
        var originalCache=v.CacheMode;
        Journal.Info("Verify","原生合成="+v.Composing);
        Check(!Program.SoftwareOnly||!v.Composing,"software override skips the native compositor");
        if(Environment.GetEnvironmentVariable("DESKGRID_REQUIRE_DCOMP")=="1")
            Check(v.Composing&&v.Opacity==0&&v.OpacityMask==null&&v.CacheMode==null,"native opening captures the complete pane");
        Check(v.Composing||originalCache is System.Windows.Media.BitmapCache||v.Width*v.Height*Win.Scale*Win.Scale>2000000||
            Math.Max(v.Width,v.Height)*Win.Scale>4096,"bounded hover bitmap cache during animation");
        var cache=originalCache as System.Windows.Media.BitmapCache;
        Check(cache==null||v.Width*v.Height*Math.Pow(Win.Scale*cache.RenderAtScale,2)<=800001,"animated bitmap stays within pixel budget");
        Drain(115);
        Check(v.VisiblePaneHeight>Box.HeaderHeight&&v.VisiblePaneHeight<v.Height,"opening reveals a partial frame while keeping content at full size");
        Drain(420);
        System.Windows.Media.CompositionTarget.Rendering-=observe;
        Check(sawHandoff==native&&!v.HandingOff,"live pane is restored before the compositor releases the final frame");
        Check(!v.InTransition&&v.VisiblePaneHeight==v.Height&&v.Height>Box.HeaderHeight,"opening completes at full height");
        Check(!v.Composing&&v.OpacityMask==null&&v.Opacity==1&&v.CacheMode==null,"idle open pane restores WPF and releases all surfaces");
        exit();originalCache=v.CacheMode;Check(!v.HoverOpen&&v.InTransition,"zero delay starts closing transition before MouseLeave returns");
        Drain(125);
        double middle=v.VisiblePaneHeight;
        Check(middle>Box.HeaderHeight&&middle<v.Height,"closing reveals an intermediate frame");
        enter();Check(v.HoverOpen&&v.InTransition&&Math.Abs(v.VisiblePaneHeight-middle)<(v.Composing?12:2),"reversing a transition resumes at the visible height");
        Check(object.ReferenceEquals(v.CacheMode,originalCache),"reversal preserves the cached group surface");
        Check(!native||v.NativeRunning,"native reversal commits before returning from the hover event");
        Drain(525);
        Check(!v.InTransition&&v.VisiblePaneHeight==v.Height&&v.HoverOpen,"old completion cannot close a reopened group");
        exit();Drain(135);
        Check(v.InTransition&&v.VisiblePaneHeight>Box.HeaderHeight,"345 ms closing transition is still active at midpoint");
        Drain(420);
        Check(!v.InTransition&&v.Height==Box.HeaderHeight,"closing completes on the original title bar");
        Check(v.Clip==null&&v.Height==Box.HeaderHeight,"completed animation leaves no clip or hidden hit area");
        Check(v.CacheMode==null||v.Height==Box.HeaderHeight&&!v.InTransition,"completed close retains at most the title bitmap");
        enter();
        Check(!v.FinishStalledRoll(1)&&v.FinishStalledRoll(3)&&v.HoverOpen&&v.Clip==null&&v.CacheMode==null,"stalled opening settles without clipping");
        exit();
        Check(v.FinishStalledRoll(3)&&!v.HoverOpen&&v.Height==Box.HeaderHeight&&!v.Composing,"stalled closing releases surface");
        if(native){
            enter();
            EventHandler interrupt=null;bool restarted=false;
            interrupt=delegate{
                if(!v.HandingOff)return;
                System.Windows.Media.CompositionTarget.Rendering-=interrupt;
                exit();restarted=!v.HandingOff&&!v.HoverOpen&&v.InTransition;
            };
            System.Windows.Media.CompositionTarget.Rendering+=interrupt;
            Drain(950);
            System.Windows.Media.CompositionTarget.Rendering-=interrupt;
            Check(restarted&&!v.HandingOff&&!v.Composing&&v.Height==Box.HeaderHeight,"leaving during presentation cancels the old frame without disrupting the new close");
        }
        enter();Drain(525);
        var other=sample.Groups[1];other.Hover=true;
        d.Render();Drain(90);v=find();
        var peer=d.Layer.Children.OfType<GroupView>().First(q=>q.Group==other);
        exit();peer.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
        Check(v.InTransition&&peer.InTransition&&!v.HoverOpen&&peer.HoverOpen,"neighbor starts opening during close");
        Check(peer.StackOrder>v.StackOrder&&(!native||peer.Composing),"new opening is above the closing group");
        bool closeOverlap=false;
        EventHandler closing=delegate{if(v.HandingOff&&v.Height==Box.HeaderHeight&&v.Opacity==1)closeOverlap=true;};
        System.Windows.Media.CompositionTarget.Rendering+=closing;
        Drain(620);System.Windows.Media.CompositionTarget.Rendering-=closing;
        Check((!native||closeOverlap)&&!v.HandingOff&&!peer.HandingOff&&!peer.InTransition&&!v.InTransition&&peer.HoverOpen,"both panes complete coordinated handoff");
        int reuse=d.Compositor.Reused;
        peer.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent});
        enter();Drain(620);
        Check(!native||(d.Compositor.Reused>=reuse+2&&d.Compositor.CachedPixels<=4000000),"both adjacent textures reused within the cache budget");
        var chevron=Descend<Button>(v).First(k=>Convert.ToString(k.ToolTip)=="展开或收起");
        Click(chevron);Drain(525);
        Check(!v.HoverOpen&&first.Hover&&!first.Fold&&v==find(),"manual fold does not turn off per-group hover");
        exit();enter();Drain(525);
        Check(v.HoverOpen&&v.Height>Box.HeaderHeight,"pointer can reopen a manually folded hover group");
        exit();Drain(525);
        var tile=Descend<Border>(v).FirstOrDefault(x=>x.Tag is Entry);
        h.Bind();v.Refresh();
        Check(tile!=null&&Descend<Border>(v).Any(x=>x==tile),"unchanged scan preserves existing icon controls");
        sample.HoverCloseMs=220;
        enter();exit();Drain(55);
        Check(v.HoverOpen,"custom hover delay keeps group visible before deadline");
        Drain(230);Check(!v.HoverOpen&&v.InTransition,"custom delay starts animation after deadline");
        Drain(525);Check(v.Height==Box.HeaderHeight,"delayed animation settles at title height");
        enter();exit();Drain(35);enter();Drain(270);
        Check(v.HoverOpen,"re-entering cancels pending hover timer");
        exit();v.HoverMenu(true);Drain(255);
        Check(v.HoverOpen,"opening a menu cancels pending hover timer");
        sample.HoverCloseMs=0;v.HoverMenu(false);
        Check(!v.HoverOpen,"menu close resumes immediate fold outside the group");
        enter();d.Moving=true;exit();
        Check(v.Height>Box.HeaderHeight,"hover close deferred during a file drag");
        d.Moving=false;
        Check(!v.HoverOpen,"hover close resumes as soon as drag ends");
        sample.HoverCloseMs=900;
        var sub=HoverSettings.AddMenu(UI.Menu(),h,first);
        Action<MenuItem> choose=x=>x.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        choose((MenuItem)sub.Items[1]);Drain(65);v=find();enter();exit();
        Check(first.HoverCloseMs==0&&!v.HoverOpen&&sample.HoverCloseMs==900,"individual immediate override beats global delay");
        sub=HoverSettings.AddMenu(UI.Menu(),h,first);
        choose((MenuItem)sub.Items[0]);Drain(65);v=find();enter();exit();
        Check(!first.HoverCloseMs.HasValue&&v.Height>Box.HeaderHeight,"group can follow the global hover delay again");
        sample.AllHover=true;first.Hover=false;first.HoverCloseMs=155;
        Store.Save(sample,path);var saved=Store.Read(path);
        Check(!saved.AllHover&&saved.Groups.All(q=>q.Hover),"legacy hover can be switched off individually");
        Check(saved.HoverCloseMs==900&&saved.Groups[0].HoverCloseMs==155&&saved.Groups[1].HoverCloseMs==null,"custom and inherited hover delays survive save and reload");
        d.Render();Drain(85);v=find();enter();exit();Drain(210);
        Check(!v.HoverOpen&&v.InTransition,"individual custom delay works under all-groups hover");
        saved.HoverCloseMs=-5;saved.Groups[0].HoverCloseMs=70000;saved.Validate();
        Check(saved.HoverCloseMs==0&&saved.Groups[0].HoverCloseMs==60000,"invalid layout delays bounded to 0 through 60000 ms");
        h.S=prior;h.Bind();d.Chosen.Clear();d.Render();Drain(90);
    }
    static void StairChecks(Hub h){
        var saved=h.S;var d=h.Desk;
        Action<GroupView,bool> hover=(v,on)=>v.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){
            RoutedEvent=on?Mouse.MouseEnterEvent:Mouse.MouseLeaveEvent});
        foreach(int n in new[]{4,6,8}){
            h.S=State.Initial(Win.Work);h.S.Groups.Clear();
            for(int i=0;i<n;i++){
                var g=new Box{Page=h.S.Current,Hover=true,W=450,X=Win.Work.Left+10+41*(n-i-1),Y=Win.Work.Top+10+40*i};
                g.Tabs.Add(new Shelf{Name="Stair "+i});h.S.Groups.Add(g);
            }
            h.S.Repair();h.Bind();
            foreach(var g in h.S.Groups)h.Bins[g.Tab.Id]=h.Files.Take(5).ToList();
            d.Render();Drain(180);
            var panes=d.Layer.Children.OfType<GroupView>().ToArray();
            GroupView previous=null;bool ordered=true,whole=true;
            foreach(int i in Enumerable.Range(0,n).Concat(Enumerable.Range(0,n-1).Reverse())){
                var v=panes[i];
                var target=d.Layer.InputHitTest(new Point(Canvas.GetLeft(v)+16,Canvas.GetTop(v)+20)) as DependencyObject;
                ordered&=target!=null&&(target==v||v.IsAncestorOf(target));
                if(previous!=null)hover(previous,false);
                hover(v,true);Drain(64);
                ordered&=v.HoverOpen&&panes.All(p=>p==v||p.StackOrder<v.StackOrder);
                whole&=v.OpacityMask==null&&(!v.Composing||(v.Opacity==0&&v.NativeRunning))&&v.Clip!=null&&v.Clip.Bounds.Top==0;
                previous=v;
            }
            Check(ordered&&whole,n+" diagonal panes retain input, stack order and a single full clip on fast reversal");
            hover(previous,false);Drain(650);
            Check(panes.All(p=>!p.HandingOff&&!p.InTransition&&p.Height==Box.HeaderHeight&&p.Opacity==1),n+" diagonal panes settle without orphaned visuals");
            if(n==4){
                hover(panes[1],true);Drain(520);panes[1].Group.HoverCloseMs=480;
                hover(panes[1],false);hover(panes[0],true);Drain(600);
                Check(panes[0].HoverOpen&&panes[1].InTransition&&!panes[1].Composing&&panes[1].StackOrder<panes[0].StackOrder,"delayed close stays behind the active pane after handoff");
                hover(panes[0],false);Drain(600);
            }
        }
        h.S=saved;h.Bind();d.Render();Drain(100);
    }
    static void HoverControls(Center center,Hub h){
        var boxes=Descend<CheckBox>(center).Select(q=>q.Content as string).ToList();
        Check(!boxes.Intersect(new[]{"在文件夹入口中搜索子文件夹","全部分组在鼠标移开后收起","全局隐私模式","分组磁吸与对齐","启动时打开快速查看"}).Any(),"obsolete options removed");
        Check(!Descend<TextBox>(center).Any(q=>q.Name=="HoverCloseMs"),"no global delay field");
        Check(boxes.Contains("开机自启")&&boxes.Contains("锁定所有分组的位置和大小"),"other options preserved");
    }
}
}
