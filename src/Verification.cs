using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Diagnostics;

namespace DeskGrid {
static partial class Verification {
    static List<string> report=new List<string>();
    static string Root{get{return Store.Home;}}
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,uint which);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    static IEnumerable<T> Descend<T>(DependencyObject parent) where T:DependencyObject{
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            DependencyObject d=VisualTreeHelper.GetChild(parent,i);
            if(d is T)yield return (T)d;
            foreach(var next in Descend<T>(d))yield return next;
        }
    }
    static void Click(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    static void Check(bool ok,string description){
        report.Add((ok?"PASS    ":"FAIL    ")+description);
        File.WriteAllLines(Path.Combine(Root,"checks.txt"),report);
        if(!ok)throw new Exception(description);
    }
    static void Drain(int ms=180){
        var frame=new DispatcherFrame();DispatcherTimer timer=null;
        timer=UI.Timer(ms,delegate{frame.Continue=false;timer.Stop();});timer.Start();
        Dispatcher.PushFrame(frame);
    }
    public static void Render(FrameworkElement e,string file,int width,int height){
        e.Measure(new Size(width,height));e.Arrange(new Rect(0,0,width,height));e.UpdateLayout();
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        if(file.StartsWith("settings-")||file=="welcome"){
            var ground=new DrawingVisual();
            using(var dc=ground.RenderOpen()){dc.DrawRectangle(UI.Paint("#DAE4FF"),null,new Rect(0,0,width,height));}
            bmp.Render(ground);
        }
        bmp.Render(e);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
        using(var fs=File.Create(Path.Combine(Root,file+".png")))encoder.Save(fs);
    }
    static void AddFiles(string folder,string[] names){
        Directory.CreateDirectory(folder);
        foreach(var name in names)File.WriteAllText(Path.Combine(folder,name),"DeskGrid test data");
    }
    static int ZRank(IntPtr window){
        int i=0;
        for(IntPtr h=GetWindow(window,0);h!=IntPtr.Zero&&i<5000;h=GetWindow(h,2)){if(h==window)return i;i++;}
        return -1;
    }
    static void HideTestWindow(Window w){
        w.ShowActivated=false;w.ShowInTaskbar=false;w.Opacity=0;w.WindowStartupLocation=WindowStartupLocation.Manual;
        w.Left=-16000;w.Top=-16000;w.Show();
    }
    public static int Run(Application application){
        if(Environment.GetEnvironmentVariable("DESKGRID_FRAMES")=="1")return Frames();
        if(Environment.GetEnvironmentVariable("DESKGRID_STRESS")=="1")return Stress();
        string data=Path.Combine(Root,"Desktop"),pub=Path.Combine(Root,"Public"),portal=Path.Combine(Root,"Portal");
        var work=Win.Work;
        report.Add(DateTime.Now.ToString("s")+"   DeskGrid "+Updates.VersionText+"   "+work+"   DPI "+Win.Scale*96);
        if(Environment.GetEnvironmentVariable("DESKGRID_DROP")=="1"){DropChecks();return 0;}
        JournalChecks();
        DropChecks();
        string[] names={"周报.txt","账单.xlsx","设计提案.docx","新项目.pdf","说明.md","学习笔记.txt","会议记录.txt","参考资料.pdf","数据.csv","收藏.zip","照片.jpg","海报.png","片段.mp4","素材.7z","任务计划.sql","备份.zip","项目一.py","归档.rar"};
        AddFiles(data,names);AddFiles(pub,new[]{"周报.txt","共享清单.csv"});
        AddFiles(portal,new[]{"报价单.xlsx","任务.md","图纸.pdf","项目记录.txt"});
        foreach(string name in new[]{"工作","设计资源","下载","新建文件夹","收件箱","我的收藏","照片"})Directory.CreateDirectory(Path.Combine(data,name));
        AddFiles(Path.Combine(portal,"子文件夹"),new[]{"二级项目.pdf","资料.md"});
        Check(GroupView.TreeSearch(portal,"*.pdf",()=>false).Count==2,"search nested folders");
        Check(GroupView.TreeSearch(portal,"*.pdf",()=>true).Count==0,"cancel deep query");
        string[] examples={"记事本","应用中心","工作台","浏览器","控制面板","画图","日历","日程安排","编辑器","终端","照片","音乐","计算器","邮件","剪贴板","文件管理","设置","地图","闹钟","笔记","相机","播放器","文档","演示","时钟","时区","阅读器","屏幕键盘","桌面工具","项目管理","任务清单","设计","翻译"};
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach(string name in examples){
            dynamic link=shell.CreateShortcut(Path.Combine(data,name+".lnk"));
            link.TargetPath=Path.Combine(Environment.SystemDirectory,"notepad.exe");link.Save();Marshal.ReleaseComObject(link);
        }Marshal.ReleaseComObject(shell);
        var h=new Hub{S=State.Initial(work),Roots=new[]{data,pub}};
        h.Files=h.Roots.SelectMany(p=>Entry.Read(p,true)).ToList();
        h.Bind();var s=h.S;var bins=h.Bins;
        Check(h.Files.Count==60&&bins.Values.Sum(v=>v.Count)==60,"60 fixture entries including duplicate names in separate folders");
        Check(bins[s.Groups[0].Tab.Id].Count==33&&bins[s.Groups[1].Tab.Id].Count==7&&bins[s.Groups[3].Tab.Id].Count==3,"shortcut, directory and media rules");
        Check(bins[s.Groups[2].Tab.Id].Count==11&&bins[s.Default].Count==6,"documents and unmatched entries");
        var e=h.Files.First(x=>x.Name=="周报.txt");
        Check(new Rule{Kind="修改天数以内",Value="0"}.Accept(e)&&new Rule{Kind="创建天数以内",Value="1"}.Accept(e),"date matching");
        Check(new Rule{Kind="目标路径",Value="*notepad.exe"}.Accept(h.Files.First(a=>a.Ext==".lnk")),"shortcut target rule");
        Check(Rule.MatchText("年度报告.PDF","*报告*.pdf;*.docx")&&Rule.MatchText("报告.txt","报告")&&!Rule.MatchText("分享.txt","*.pdf"),"wildcard, keyword, negative match");
        s.Rules.Insert(0,new Rule{Kind="名称",Value="周报",To=s.Default});h.Bind();
        Check(h.Bins[s.Default].Count==8,"first-match precedence");
        s.Pin(s.Groups[0].Tab,new[]{e.Path,e.Path});h.Bind();
        Check(h.Bins[s.Default].Count==7&&h.Bins[s.Groups[0].Tab.Id][0].Path==e.Path,"manual overrides, deduplication");
        s.Pin(s.Groups[1].Tab,new[]{e.Path});h.Bind();
        Check(!s.Groups[0].Tab.Pins.Contains(e.Path)&&s.Groups[1].Tab.Pins.Single()==e.Path&&File.Exists(e.Path),"moving a pin preserves original file");
        s.Groups[1].Tab.Pins.Clear();s.Rules.RemoveAt(0);
        Store.Save(s,Store.FileName);s.Private=true;Store.Save(s,Store.FileName);
        Check(Store.Read(Store.FileName).Private&&!Store.Read(Store.FileName+".bak").Private,"atomic save, backup, JSON round-trip");
        s.Private=false;
        var manual=Store.Snapshot(s);
        foreach(string suffix in new[]{"自动","排列前","恢复前","手动"})
            Store.Save(s,Path.Combine(Store.History,"2026-12-16 10-01-35-123 "+suffix+".json"));
        string other=Path.Combine(Store.History,"我的布局 自动.json");
        Store.Save(s,other);
        string unrelated=Path.Combine(Store.History,"2026-12-16 10-01-35-124 自动.json");
        File.WriteAllText(unrelated,"unrelated");
        Check(Store.CleanLegacySnapshots()==3&&Store.CleanLegacySnapshots()==0,"only legacy automatic snapshots are removed on upgrade");
        Check(File.Exists(manual)&&File.Exists(other)&&File.Exists(unrelated)&&Directory.GetFiles(Store.History,"*.json").Length==4,"manual snapshots, exports and unrelated documents survive cleanup");
        File.Delete(unrelated);
        State copy=Store.Copy(s);copy.Groups[0].Color="bad";bool refused=false;
        try{copy.Validate();}catch(InvalidDataException){refused=true;}Check(refused,"reject corrupt layout");
        copy=Store.Copy(s);copy.RemoveTab(copy.Groups[1],copy.Groups[1].Tab);copy.Validate();
        Check(copy.Rules.Count==3,"removing tab cleans rule targets");
        foreach(int w in new[]{1024,1280,1440,1920}){
            Rect r=new Rect(-w,0,w,Math.Max(720,w*.59));var layout=State.Initial(r);
            Check(layout.Groups.All(b=>r.Contains(new Rect(b.X,b.Y,b.W,b.H))),"layout fits negative monitor coordinates "+w);
        }
        VerifyGlass(s);
        CheckDisplayMemory();
        CheckMaintenance();
        h.Bind();h.Desk=new Board(h);h.Running=true;
        var points=TaskbarPoints();
        Board desk=h.Desk;desk.Render();desk.Opacity=0;desk.Show();desk.Lower();Drain(400);
        Check(desk.Layer.Children.Count==5&&desk.IsVisible,"desktop window and five groups initialized");
        JournalStateChecks(h);
        IntPtr top=Win.IconList();if(top!=IntPtr.Zero)top=Win.GetParent(Win.GetParent(top));
        int ours=ZRank(desk.Handle),desktop=ZRank(top);
        report.Add("Z-order   board "+ours+"   shell "+desktop+"   "+Win.Class(top));
        if(top==IntPtr.Zero){
            report.Add("SKIP    Explorer icon view unavailable. Checking the pre-Explorer desktop fallback instead.");
            Check(desk.IndependentSurface&&GetAncestor(desk.Handle,2)==desk.Handle&&ours>=0,"independent top-level surface before Explorer starts");
        }else Check(desk.IndependentSurface&&GetAncestor(desk.Handle,2)==desk.Handle&&ours>=0&&ours<desktop,"desktop uses a separate top-level surface above Explorer");
        Check(!desk.DisplayReady,"zero-opacity surface cannot request hiding system icons");
        SendMessage(desk.Handle,0x112,new IntPtr(0xF020),IntPtr.Zero);Drain(100);
        Check(!Win.IsIconic(desk.Handle),"desktop rejects standard minimize command");
        VerifyInput(desk,points);
        WakeAndMemoryChecks(h);
        PhaseTwoChecks(h,portal);
        PhaseThreeChecks();
        CheckInteractions(h);
        RecycleChecks(h);
        CreationChecks(h);
        MagnetChecks(h);
        HoverChecks(h);StairChecks(h);ArchiveChecks(h,data);
        SizeChecks(h,portal);
        var firstView=desk.Layer.Children.OfType<GroupView>().First();
        var btn=Descend<Button>(firstView).First(x=>Convert.ToString(x.ToolTip)=="展开或收起");
        Click(btn);Drain(120);
        Check(s.Groups[0].Fold&&desk.Layer.Children.OfType<GroupView>().First().ActualHeight==40,"titlebar roll-up button");
        Click(Descend<Button>(desk.Layer.Children.OfType<GroupView>().First()).First(x=>Convert.ToString(x.ToolTip)=="展开或收起"));Drain(120);
        Check(!s.Groups[0].Fold,"titlebar reopen button");
        var one=s.Groups[0];var two=s.Groups[1];var locked=s.Groups[2];locked.Locked=true;
        desk.SelectArea(work);
        Check(desk.Chosen.Count==4&&!desk.Chosen.Contains(locked),"group lasso skips locked boxes");
        double x1=one.X,x2=two.X,x3=locked.X;
        desk.BeginMove(one);desk.MovingBy(new Vector(6,1));desk.FinishMove(one);Drain(120);
        Check(one.X==x1+6&&two.X==x2+6&&locked.X==x3,"move selected boxes together");
        h.S=s=Store.Read(Store.FileName+".bak");h.Bind();desk.Chosen.Clear();desk.Render();Drain();
        Check(!s.Private&&s.Groups[0].X==x1,"layout backup recovers positions");
        var center=new Center(h);h.Settings=center;HideTestWindow(center);Drain();
        MenuScopeChecks(h);
        UpdateChecks(center);
        Check(!desk.AllowsTransparency||!center.AcrylicActive,"settings window skips DWM acrylic alongside layered board");
        report.Add("Windows DWM settings backdrop accepted = "+center.AcrylicActive);
        for(int i=0;i<6;i++){
            center.Go(i);Drain(60);
            if(i==0||i==4)Check(!Descend<CheckBox>(center).Any(c=>Convert.ToString(c.Content).Contains("原桌面图标")||Convert.ToString(c.Content).Contains("自动备份")),"retired icon and backup controls absent "+i);
            if(i==3)HoverControls(center,h);
            if(i==3||i==5)Check(Descend<CheckBox>(center).Count(c=>object.Equals(c.Content,"启用全局快捷键"))==(i==5?1:0),"one home for global hotkey setting "+i);
            var contents=(FrameworkElement)center.Content;
            Render(contents,"settings-"+i,(int)contents.ActualWidth,(int)contents.ActualHeight);
            Check(contents.ActualWidth>770&&contents.ActualHeight>420,"render settings section "+i);
        }
        h.Running=false;center.Go(0);Drain();var content=(FrameworkElement)center.Content;
        Render(content,"welcome",(int)content.ActualWidth,(int)content.ActualHeight);
        Check(Descend<Button>(content).Any(q=>Descend<TextBlock>(q).Any(x=>x.Text=="启用桌面分区")),"first-run activation is explicit");
        h.Running=true;center.Close();
        Render(desk.Layer,"desktop",(int)desk.Width,(int)desk.Height);
        RenderGlass(desk);
        Frost.UseFixture(null);desk.Render();Drain(160);RenderGlass(desk,"solid");
        Frost.UseFixture(Sample());
        var t=new Shelf{Name="常用资料",Folder=portal};s.Groups[2].Tabs.Add(t);s.Groups[2].Selected=1;
        desk.Render();Drain(400);Render(desk.Layer,"portal",(int)desk.Width,(int)desk.Height);
        Check(Entry.Read(portal).Count()==5&&s.Groups[2].Tab==t,"folder portal and active tab");
        var portalView=desk.Layer.Children.OfType<GroupView>().First(v=>v.Group.Tab==t);
        Check(Descend<Button>(portalView).Any(q=>object.Equals(q.ToolTip,"刷新文件夹")),"portal header refreshes current directory");
        var priorBins=h.Bins;var ordinary=portalView.Group.Tabs[0];
        var priorSearch=Descend<TextBox>(portalView).First();
        var switchTime=System.Diagnostics.Stopwatch.StartNew();
        portalView.Select(ordinary);switchTime.Stop();
        report.Add("Local tab switch (ms): "+switchTime.Elapsed.TotalMilliseconds.ToString("F2"));
        Check(portalView.Group.Tab==ordinary&&!portalView.Portal&&portalView.Matches(portalView.Group)&&h.Bins==priorBins&&priorSearch.IsLoaded,"tab switch reuses host and classification");
        portalView.Select(t);portalView.Select(ordinary);Drain(160);
        Check(!portalView.Portal&&portalView.Group.Tab==ordinary&&Descend<Button>(portalView).Any(q=>object.Equals(q.ToolTip,"刷新分组")),"late folder result cannot replace ordinary tab");
        portalView.Select(t);Drain(240);
        Check(portalView.Portal&&portalView.Matches(portalView.Group)&&Descend<Border>(portalView).Count(q=>q.Tag is Entry)==5,"reselecting a portal restores folder entries");
        var emptyDir=Directory.CreateDirectory(Path.Combine(Root,"EmptyTab")).FullName;
        portalView.Select(ordinary);desk.Folders[t.Id]=emptyDir;portalView.Select(t);Drain(230);
        Check(Descend<TextBlock>(portalView).Any(q=>q.Text=="此文件夹为空"),"empty portal clears pending state");
        portalView.Select(ordinary);desk.Folders.Remove(t.Id);portalView.Select(t);Drain(240);
        var options=portalView.BuildGroupMenu().Items.OfType<MenuItem>();
        Check(options.Any(i=>object.Equals(i.Header,"刷新文件夹"))&&options.Any(i=>object.Equals(i.Header,"文件夹选项")),"portal has local refresh and grouped options");
        Check(portalView.BuildItemMenu(new Entry(Path.Combine(portal,"子文件夹"))).Items.OfType<MenuItem>().Any(i=>object.Equals(i.Header,"在资源管理器中打开")),"portal keeps the distinct external open action");
        PortalVisit(h,s.Groups[2],portal);
        desk.Queries[t.Id]="*.pdf";desk.Render();Drain();
        Check(Entry.Read(portal).Count(a=>Rule.MatchText(a.Name,desk.Queries[t.Id]))==1,"portal filter");
        s.Private=true;desk.Render();Drain();Render(desk.Layer,"privacy",(int)desk.Width,(int)desk.Height);
        Check(desk.Mask,"privacy cover enabled");
        var masked=Descend<TextBlock>(desk.Layer).Select(tb=>tb.Text).ToArray();
        Check(!masked.Any(v=>names.Contains(v)||examples.Contains(v)||v=="常用资料"||v=="应用程序"),"privacy suppresses actual tile and group names");
        s.HideTitle=false;desk.Render();Drain(120);
        Check(Descend<TextBlock>(desk.Layer).Any(tb=>tb.Text=="应用程序")&&!Descend<TextBlock>(desk.Layer).Any(tb=>examples.Contains(tb.Text)),"show only titles in partial privacy mode");
        s.HideTitle=true;
        s.Groups[2].ResetFolder=true;desk.Folders[t.Id]=Path.Combine(portal,"子文件夹");desk.ResetNavigation();Drain();
        Check(!desk.Folders.ContainsKey(t.Id),"reset portal navigation on focus loss");
        s.Private=false;desk.Toggle();Check(desk.Hidden&&desk.Layer.Children.Count==0,"quick hide");
        desk.Toggle();var p2=new Page{Name="第二页"};s.Pages.Add(p2);s.Groups[0].Sticky=true;h.Switch(1);
        Check(s.Current==p2.Id&&desk.Layer.Children.Count==1,"switch page and pinned group");h.Switch(-1);
        h.Watch();AddFiles(data,new[]{"新文档.txt"});Drain(1400);
        Check(h.Files.Count==61&&h.Bins[s.Groups[2].Tabs[0].Id].Count==12,"live watcher detects new file and applies rules");
        string oldFile=Path.Combine(data,"新文档.txt"),newFile=Path.Combine(data,"更新文档.txt");
        s.Pin(s.Groups[1].Tab,new[]{oldFile});s.Groups[1].Tab.Order.Add(oldFile.ToUpperInvariant());
        File.Move(oldFile,newFile);Drain(1050);
        Check(s.Groups[1].Tab.Pins.Contains(newFile)&&s.Groups[1].Tab.Order.Contains(newFile),"watcher rename preserves pin and order");
        Check(Win.IconFor(e)!=null,"Windows shell icon extraction");
        Check(h.Roots.SelectMany(folder=>Entry.Read(folder)).Count()==61,"source folders preserved");
        h.Cleanup();desk.Close();
        VerifyMessageWindow();
        VerifyLifetime(data,pub);
        var copyDir=Directory.CreateDirectory(Path.Combine(Root,"copy-target")).FullName;
        string[] inputs=new[]{Path.Combine(data,"周报.txt"),Path.Combine(data,"学习笔记.txt")};
        PortalCopy.Execute(inputs,PortalCopy.Plan(copyDir,inputs));
        Check(Directory.GetFiles(copyDir).Length==2&&inputs.All(File.Exists),"explicit portal copy keeps original files");
        bool conflict=false;
        try{PortalCopy.Plan(copyDir,inputs);}catch(IOException){conflict=true;}
        Check(conflict,"copy refuses to overwrite existing file");
        var mix=Material.Blend(Colors.Black,Colors.White,.4);
        Check(mix.R==102&&Material.Background(new Box{Wallpaper=true,Glass=false}) is LinearGradientBrush,"wallpaper tone blending and fallback brush");
        JournalFileChecks();
        report.Add("ALL PASSED ("+report.Count(x=>x.StartsWith("PASS"))+" checks)");
        File.WriteAllLines(Path.Combine(Root,"checks.txt"),report);
        return 0;
    }
    static void VerifyLifetime(string data,string pub){
        LoginChecks();
        string home=Store.Home;
        Store.Home=Path.Combine(home,"isolated");
        try{
            Directory.CreateDirectory(Store.Home);
            var h=new Hub{Roots=new[]{data,pub}};h.Start();Drain(450);
            Check(!h.Running&&h.Settings!=null&&h.Settings.IsVisible&&!h.Desk.IsVisible&&h.Files.Count==61,"clean first launch shows settings before desktop host");
            Check(Win.StartupMode()==LoginMode.Immediate&&Win.RegistryRun(null)&&!File.Exists(Win.StartupLink),"dual-channel startup enabled by default in isolated profile");
            h.Settings.Go(3);Drain(70);
            Check(!Descend<CheckBox>(h.Settings).Any(q=>object.Equals(q.Content,"登录时直接显示整理后的桌面")||object.Equals(q.Content,"登录 Windows 时自动启动桌格")),
                "legacy split startup checkboxes are merged into a single toggle");
            var login=Descend<CheckBox>(h.Settings).Single(q=>object.Equals(q.Content,"开机自启"));
            Check(login.IsChecked==true&&Win.DirectDesktop,"unified auto-start checkbox initially enabled with direct desktop");
            login.IsChecked=false;login.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));Win.DefaultStartup();
            Check(Win.StartupMode()==LoginMode.Off&&!Win.RegistryRun(null)&&!File.Exists(Win.StartupLink)&&!Win.DirectDesktop,
                "unified startup stays off across all channels and disables direct desktop when unchecked");
            login.IsChecked=true;login.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(Win.StartupMode()==LoginMode.Immediate&&Win.RegistryRun(null)&&Win.DirectDesktop,
                "unified startup can be re-enabled from settings");
            h.Settings.Go(0);Drain(50);
            h.S.Hotkeys=false;
            var activate=Descend<Button>(h.Settings).First(q=>Descend<TextBlock>(q).Any(x=>x.Text=="启用桌面分区"));
            Click(activate);Drain(350);
            Check(h.Running&&h.Desk.IsVisible&&h.Desk.Layer.Children.Count==5,"activate via settings button");
            h.Settings.Close();Drain(120);
            Check(h.Running&&h.Settings==null,"close settings while desktop stays active");
            h.Desk.Toggle();Check(h.Desk.Hidden,"manual hide before pause");
            h.Pause();Drain(160);
            Check(!h.Running&&!h.Desk.IsVisible,"pause hides desktop host");
            h.Enable();Drain(240);Check(h.Running&&h.Desk.IsVisible&&h.Desk.IndependentSurface&&!h.Desk.Hidden&&h.Desk.Layer.Children.Count==5,"resume after pause restores all groups on the desktop");
            var initial=h.S;initial.Groups[0].Hover=true;initial.Groups[0].HoverCloseMs=185;
            initial.Groups[0].X+=5;initial.Groups[0].Y+=3;
            Store.Save(initial,Store.FileName);h.Cleanup();h.Desk.Close();
            var resumed=new Hub{Roots=new[]{data,pub}};resumed.Start();Drain(540);
            Check(resumed.Running&&resumed.Desk.IndependentSurface&&resumed.Settings==null&&resumed.S.Current==initial.Current,"relaunch restores desktop page without settings or extra clicks");
            var first=resumed.S.Groups[0];var old=initial.Groups[0];
            Check(first.X==old.X&&first.Y==old.Y&&first.H==old.H&&first.W==old.W&&first.Hover&&first.HoverCloseMs==185&&first.Glass==old.Glass,"saved position, dimensions, hover and glass restored after relaunch");
            Check(Win.DirectDesktop&&resumed.DirectEnabled,"direct desktop enabled for healthy unified auto-start");
            resumed.Cleanup();resumed.Desk.Close();
            DelayedReadChecks(data,pub);
        }finally{Store.Home=home;}
    }
    static void VerifyMessageWindow(){
        using(var messages=new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("DeskGrid test"){Width=0,Height=0,WindowStyle=0,ParentWindow=new IntPtr(-3)})){
            bool registered=Win.RegisterHotKey(messages.Handle,150,0x4003,0x87);
            if(registered)Win.UnregisterHotKey(messages.Handle,150);
            Check(registered,"message-only window register/release test shortcut Ctrl+Alt+F24");
        }
    }
}
}
