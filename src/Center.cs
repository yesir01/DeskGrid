using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using Microsoft.Win32;
using Path=System.IO.Path;

namespace DeskGrid {
class Center:Window {
    Hub app;
    public bool AcrylicActive;
    State S{get{return app.S;}}
    int section;
    StackPanel main,nav;
    internal readonly UpdateControls UpdateUI;
    Border signal;
    ScrollViewer scroll;
    DockPanel layout;
    string[] titles={"桌面概览","分组与页面","自动整理","外观与操作","布局备份","快捷键"};
    string[] glyphs={"\uE80F","\uECA5","\uE8F1","\uE790","\uE81C","\uE765"};
    string[] sub={"管理桌面文件、快捷方式和文件夹入口","拖动分组标题改变位置，拖动右下角调整大小","从上到下匹配，手动固定的项目优先","自定义分组样式、桌面手势和运行方式","保存分组、规则和文件引用，随时恢复布局","在任意窗口快速访问桌面分区"};
    TextBlock total,groups,pages;
    public Center(Hub h,int initial=0){
        app=h;UI.WindowStyleFor(this,"桌格  DeskGrid",Math.Min(942,Win.Work.Width-28),Math.Min(693,Win.Work.Height-28));
        MinWidth=800;MinHeight=526;
        using(var original=System.Drawing.Icon.ExtractAssociatedIcon(Win.Exe))
        using(var logo=new System.Drawing.Icon(original,64,64))
            Icon=Imaging.CreateBitmapSourceFromHIcon(logo.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
        var mark=new Image{Source=Icon,Width=36,Height=36};
        var name=UI.Stack(UI.Text("桌格",19,UI.Ink,true),UI.Text("DeskGrid",11,UI.Muted,true));
        var brand=UI.Row(mark.Margin(4,0,12),name).Margin(6,12,0,15);
        UpdateUI=new UpdateControls(this,app);
        var checkUpdate=UpdateUI.Badge.Margin(5,0,5,6);
        nav=UI.Stack();
        signal=new Border{Background=UI.Paint("#F5F7FC"),CornerRadius=new CornerRadius(10),Padding=new Thickness(12)};
        var footer=UI.Stack(signal,UI.Btn("退出桌格",app.Quit,false,"\uE7E8").Margin(0,10,0,6),UpdateUI.VersionButton);
        var links=new ScrollViewer{Content=nav,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var side=new Border{Background=Brushes.White,Width=193,Padding=new Thickness(14,16,14,20),BorderBrush=UI.Paint(UI.Line),BorderThickness=new Thickness(0,0,1,0),Child=UI.Column(UI.Stack(brand,checkUpdate),links,footer)};
        main=UI.Stack();
        scroll=new ScrollViewer{Content=main,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(28,24,25,18)};
        layout=UI.Dock(side,scroll);layout.Background=Background;Content=layout;
        SourceInitialized+=delegate{
            AcrylicActive=Frost.Acrylic(this);
            if(AcrylicActive){
                side.Background=UI.Paint("#FFFFFF",.62);
                layout.Background=UI.Paint("#EFF3FF",.60);
            }
        };
        Closed+=delegate{app.Settings=null;if(!app.Running&&!Program.Test&&!app.Closing)app.Quit();};
        PreviewKeyDown+=delegate(object o,KeyEventArgs e){if(e.Key==Key.Escape)Close();};
        Go(initial);
    }
    public void Go(int i){section=i;Rebuild();scroll.ScrollToTop();}
    public void Counts(){
        if(total!=null)total.Text=app.Files.Count.ToString();
        if(groups!=null)groups.Text=S.Groups.Count.ToString();
        if(pages!=null)pages.Text=S.Pages.Count.ToString();
    }
    void Add(UIElement el){main.Children.Add(el);}
    void Section(string text){Add(UI.Text(text,14,UI.Ink,true).Margin(0,6,0,10));}
    public void Rebuild(){
        main.Children.Clear();nav.Children.Clear();
        for(int i=0;i<titles.Length;i++){
            int idx=i;bool on=i==section;
            var button=UI.Btn("",()=>Go(idx));button.Background=on?UI.Paint(UI.Tint):Brushes.Transparent;
            button.Content=UI.Row(UI.Glyph(glyphs[i],16,on?UI.Blue:UI.Muted).Margin(0,0,13),UI.Text(titles[i],13,on?UI.Blue:UI.Ink,on));
            button.HorizontalContentAlignment=HorizontalAlignment.Left;button.Height=43;nav.Children.Add(button.Margin(0,0,0,4));
        }
        var dot=new Ellipse{Fill=UI.Paint(app.Running?"#18A77C":"#E69A31"),Width=8,Height=8};
        signal.Child=UI.Row(dot.Margin(1,0,9),UI.Text(app.Running?"分区运行中":"分区未启用",12,UI.Ink,true));
        Button action=UI.Btn(app.Running?"暂停分区":"启用桌面分区",delegate{
            if(app.Running)app.Pause();
            else{app.Enable();if(!Program.Test)Close();}
        },!app.Running,app.Running?"\uE769":"\uE768");
        Add(UI.Dock(null,UI.Stack(UI.Text(titles[section],23,UI.Ink,true),UI.Para(sub[section])),section==0||!app.Running?action:null).Margin(0,0,0,14));
        if(app.Status!="")Add(UI.Card(UI.Para(app.Status)));
        switch(section){case 0:Home();break;case 1:Groups();break;case 2:Rules();break;case 3:Options();break;case 4:Backups();break;case 5:Shortcuts();break;}
    }
    UIElement Stat(TextBlock n,string label){
        var p=UI.Stack(n,UI.Text(label,12,"#CBD8FF").Margin(0,2));return p.Margin(0,0,32);
    }
    public static UIElement Map(State s){
        var cv=new Canvas{Width=340,Height=196,ClipToBounds=true};
        Rect work=Win.Work;
        foreach(Box b in s.Visible){
            bool compact=b.Fold||b.Hover||s.AllHover;
            double w=b.W/work.Width*340,h=(compact?Box.HeaderHeight:b.H)/work.Height*196;
            var mini=new Canvas{Width=w,Height=h,ClipToBounds=true};
            var t=new Border{Background=Material.Background(b),BorderBrush=UI.Paint("#FFFFFF",.32),BorderThickness=new Thickness(1),Width=w,Height=h,CornerRadius=new CornerRadius(compact?3:6),Child=mini};
            Canvas.SetLeft(t,(b.X-work.X)/work.Width*340);Canvas.SetTop(t,(b.Y-work.Y)/work.Height*196);
            cv.Children.Add(t);
            var title=UI.Text(s.Private||b.Private?"•••":b.Tab.Name,compact?Math.Max(4,Math.Min(10,(h-2)*.72)):10,UI.White,true);
            title.Width=Math.Max(0,w-12);Canvas.SetTop(title,compact?0:5);Canvas.SetLeft(title,compact?5:8);mini.Children.Add(title);
            if(compact)continue;
            for(int r=0;r<Math.Min(4,(int)((h-20)/25));r++){
                for(int c=0;c<Math.Min(5,(int)((w-7)/23));c++){
                    if(r>1&&r+c>5)break;
                    var a=new Border{CornerRadius=new CornerRadius(3),Width=13,Height=13,Background=UI.Paint(new[]{"#F8D380","#A7EBD9","#A8C7FF","#F6F8FF"}[(c+r)%4],.9)};
                    Canvas.SetLeft(a,10+c*23);Canvas.SetTop(a,25+r*25);mini.Children.Add(a);
                }
            }
        }
        var grad=new LinearGradientBrush(Color.FromRgb(109,162,238),Color.FromRgb(174,151,241),24);
        return new Viewbox{Stretch=Stretch.Uniform,Width=300,Child=new Border{Padding=new Thickness(4),CornerRadius=new CornerRadius(11),Background=grad,Child=cv}};
    }
    void Home(){
        total=UI.Text("0",27,UI.White,true);groups=UI.Text("0",27,UI.White,true);pages=UI.Text("0",27,UI.White,true);Counts();
        var stats=UI.Row(Stat(total,"桌面项目"),Stat(groups,"分组"),Stat(pages,"页面"));
        var summary=UI.Stack(UI.Text(app.Running?"当前桌面":"布局预览",12,"#BBCBFF"),
            UI.Text(S.Private?"隐私模式":S.Active.Name,21,UI.White,true).Margin(0,4),stats.Margin(0,20),UI.Text("主屏幕示意图  ·  文件位置不变",11,"#DCE3FF").Margin(0,18));
        summary.VerticalAlignment=VerticalAlignment.Center;
        var hero=new Border{CornerRadius=new CornerRadius(14),Padding=new Thickness(24,19,19,19),Background=new LinearGradientBrush(Color.FromRgb(35,49,92),Color.FromRgb(74,80,181),16),Child=UI.Dock(null,summary,Map(S))};Add(hero.Margin(0,0,0,16));
        var hide=UI.Check("运行期间隐藏 Windows 原桌面图标",S.HideNative,v=>{
            S.HideNative=v;app.Save();
            if(app.Running){app.Desk.Render();UI.Later(app.SyncNativeIcons);}
        });hide.FontWeight=FontWeights.SemiBold;
        Add(UI.Card(UI.Stack(hide,UI.Para("暂停或退出后恢复原设置。登录时的显示方式可在“外观与操作”中设置。"))));
        var links=new UniformGrid{Columns=app.Running?3:2};
        links.Children.Add(Quick(UI.Glyph("\uE710",20,UI.Blue),"新建分组","使用默认大小",()=>app.Create(false)));
        links.Children.Add(Quick(UI.Glyph("\uE8B7",20,UI.Blue),"文件夹入口","在桌面浏览目录",()=>app.Create(true)));
        if(app.Running){
            var outline=new Rectangle{Width=19,Height=16,RadiusX=3,RadiusY=3,Stroke=UI.Paint(UI.Blue),StrokeThickness=1.5,StrokeDashArray=new DoubleCollection{3,1.5}};
            links.Children.Add(Quick(outline,"绘制分组","拖出分组范围",delegate{Close();app.Desk.Draw();}));
        }
        Add(links);
        if(app.Missing>0)Add(UI.Para(app.Missing+" 个已固定的文件暂不可用，已为你保留引用。"));
    }
    Button Quick(FrameworkElement glyph,string title,string line,Action click){
        var q=UI.Btn("",click);q.HorizontalContentAlignment=HorizontalAlignment.Left;q.Padding=new Thickness(13,15,8,15);q.Background=Brushes.White;q.BorderBrush=UI.Paint(UI.Line);q.BorderThickness=new Thickness(1);
        q.Content=UI.Row(glyph.Margin(0,0,12),UI.Stack(UI.Text(title,14,UI.Ink,true),UI.Text(line,11,UI.Muted).Margin(0,4)));return q.Margin(0,0,6,10);
    }
    void Groups(){
        var select=UI.Choice(S.Pages.Select(p=>p.Name),S.Pages.IndexOf(S.Active),i=>{S.Current=S.Pages[i].Id;app.Desk.Hidden=false;app.Changed();});
        select.MaxWidth=190;
        var add=UI.Btn("新建页面",app.AddPage,false,"\uE710");
        var rename=UI.Icon("\uE8AC","重命名页面",delegate{string n=UI.Ask("页面名称",S.Active.Name,this);if(n!=null){S.Active.Name=n;app.Changed();}});
        var remove=UI.Icon("\uE74D","移除页面，将分组移到其他页面",delegate{
            if(S.Pages.Count<2)return;
            if(!UI.Confirm("将此页的分组移至其他页面并移除此页？"))return;
            var old=S.Active;S.Pages.Remove(old);S.Current=S.Pages[0].Id;
            foreach(var b in S.Groups.Where(q=>q.Page==old.Id))b.Page=S.Current;app.Changed();
        });remove.IsEnabled=S.Pages.Count>1;
        if(S.Pages.Count==1)remove.Visibility=Visibility.Collapsed;
        Add(UI.Dock(UI.Row(select,rename,remove,add.Margin(4)),UI.Row(),UI.Row(UI.Btn("文件夹入口",()=>app.Create(true)).Margin(0,0,6),UI.Btn("新建分组",()=>app.Create(false),true))).Margin(0,0,0,16));
        var presets=UI.Row();
        for(int i=0;i<3;i++){
            int mode=i;var button=UI.Btn(new[]{"经典布局","平铺","双列"}[i],delegate{
                if(S.Lock){UI.Error("请先在外观与操作中解除布局锁定。");return;}
                UI.Try(delegate{Store.Snapshot(S,"排列前");S.Arrange(Win.Work,mode);app.Changed();});
            });
            presets.Children.Add(button.Margin(0,0,5));
        }
        Add(UI.Card(UI.Dock(null,UI.Stack(UI.Text("排列到主屏幕",13,UI.Ink,true),UI.Para("自动保存排列前的布局")),presets),12));
        foreach(var b in S.Visible.ToList()){
            var accent=new Border{Background=UI.Paint(b.Color),Width=5,CornerRadius=new CornerRadius(3)};
            var title=UI.Text(b.Label(),14,UI.Ink,true);title.ToolTip=b.Label();
            var controls=UI.Row(
                UI.Icon("\uE710","添加普通标签",()=>app.Create(false,b)),
                UI.Icon("\uE8B7","添加文件夹标签",()=>app.Create(true,b)),
                UI.Icon("\uE790","分组外观",()=>Editor.Appearance(app,b)),
                UI.Icon(b.Locked?"\uE72E":"\uE785","锁定或解锁",delegate{b.Locked=!b.Locked;app.Changed();}));
            var p=UI.Stack(UI.Dock(accent.Margin(0,4,10,4),title,controls));
            foreach(Shelf t in b.Tabs){
                List<Entry> files;
                string desc=t.Folder!=""?t.Folder:((app.Bins.TryGetValue(t.Id,out files)?files.Count:0)+" 个项目  ·  "+t.Pins.Count+" 个手动固定");
                var edit=UI.Row(UI.Icon("\uE8AC","重命名",delegate{var name=UI.Ask("重命名标签",t.Name,this);if(name!=null){t.Name=name;app.Changed();}}),UI.Icon("\uE74D","移除此标签",()=>app.Delete(b,t)));
                var lab=UI.Text(t.Name,12,UI.Blue);lab.MaxWidth=155;
                var description=UI.Text(desc,12,UI.Muted);description.ToolTip=desc;
                p.Children.Add(UI.Dock(lab.Margin(15,0,12),description,edit).Margin(0,3));
            }
            Add(UI.Card(p,12));
        }
    }
    void Rules(){
        var lists=S.Manual.ToList();
        var dest=UI.Choice(lists.Select(t=>S.Label(t)),lists.FindIndex(t=>t.Id==S.Default),i=>{S.Default=lists[i].Id;app.Changed();});
        dest.MaxWidth=248;
        Add(UI.Dock(UI.Row(UI.Text("其余项目归入").Margin(0,0,12),dest),UI.Row(),UI.Btn("新建规则",()=>Editor.RuleDialog(app,new Rule()),true,"\uE710")).Margin(0,2,0,18));
        for(int row=0;row<S.Rules.Count;row++){
            int i=row;var rule=S.Rules[i];
            var check=UI.Check("",rule.Enabled,v=>{rule.Enabled=v;app.Changed();});check.ToolTip="启用或停用规则";
            var label=UI.Text((i+1).ToString("00")+"   "+rule.Kind,13,UI.Ink,true);
            var condition=UI.Text(rule.Value,12,UI.Muted);condition.ToolTip=rule.Value;
            var to=UI.Text("→   "+S.Label(lists.First(t=>t.Id==rule.To)),12,UI.Blue);
            Action<int> move=step=>{S.Rules.Remove(rule);S.Rules.Insert(i+step,rule);app.Changed();};
            var up=UI.Icon("\uE74A","上移",()=>move(-1));up.IsEnabled=i>0;
            var down=UI.Icon("\uE74B","下移",()=>move(1));down.IsEnabled=i<S.Rules.Count-1;
            var actions=UI.Row(up,down,UI.Icon("\uE8AC","编辑",()=>Editor.RuleDialog(app,rule)),UI.Icon("\uE74D","删除",delegate{
                if(UI.Confirm("删除这条自动整理规则？")){S.Rules.Remove(rule);app.Changed();}
            }));
            Add(UI.Card(UI.Dock(check.Margin(0,0,10),UI.Stack(UI.Dock(label.Margin(0,0,14),condition),to.Margin(0,6)),actions),14));
        }
        Add(UI.Para("只对用户桌面和公共桌面上的文件生效。固定项目可通过右键菜单取消固定，恢复自动归类。"));
    }

    static string LoginText(LoginMode mode){
        if(mode==LoginMode.Immediate)return "当前用户登录时由任务计划程序立即启动，自动恢复上次的桌面布局。";
        if(mode==LoginMode.Folder)return "正在使用启动文件夹，Windows 可能稍后启动桌格。关闭再开启可重试登录任务。";
        return "开启后，当前用户登录 Windows 时会自动恢复上次保存的桌面布局。";
    }
    void Options(){
        Section("分组显示");
        var glass=UI.Check("所有分组使用毛玻璃",S.Groups.All(b=>b.Glass),v=>{
            foreach(var b in S.Groups)b.Glass=v;app.Changed();
        });
        if(S.Groups.Any(b=>b.Glass)&&!S.Groups.All(b=>b.Glass))glass.IsChecked=null;
        var blurLevel=UI.Choice(new[]{"轻柔  ·  12 px","标准  ·  24 px","浓雾  ·  40 px","分组自定义"},
            S.Groups.All(b=>b.Blur==12)?0:S.Groups.All(b=>b.Blur==24)?1:S.Groups.All(b=>b.Blur==40)?2:3,
            i=>{if(i==3){Editor.Appearance(app,S.Groups.First());Rebuild();return;}foreach(var box in S.Groups){box.Glass=true;box.Blur=new[]{12,24,40}[i];}app.Changed();});
        Add(UI.Card(UI.Stack(UI.Dock(null,glass,blurLevel),UI.Para(Frost.UsesWallpaper?"当前使用各显示器的壁纸。可在单个分组的“编辑外观”里微调。":"当前使用磨砂渐变。检测到本机壁纸后自动切换为壁纸模糊。"))));
        var list=S.Groups.ToList();var target=UI.Choice(list.Select(b=>S.Label(b.Tab)),0);target.MaxWidth=285;
        Add(UI.Card(UI.Stack(
            UI.Dock(target,UI.Row(),UI.Btn("编辑外观",()=>Editor.Appearance(app,list[target.SelectedIndex]),false,"\uE790")).Margin(0,0,0,10),
            UI.Check("显示文件扩展名",S.ShowExt,v=>{S.ShowExt=v;app.Changed();}),
            UI.Check("单击打开项目",S.Single,v=>{S.Single=v;app.Save();}),
            UI.Check("在文件夹入口中搜索子文件夹",S.DeepSearch,v=>{S.DeepSearch=v;app.Changed();})
        )));
        Section("悬停与收起");
        Add(UI.Card(UI.Stack(
            UI.Check("全部分组在鼠标移开后收起",S.AllHover,v=>{S.AllHover=v;app.Changed();}),
            HoverSettings.Global(app).Margin(0,3,0,0),
            UI.Para("展开高度随图标数量调整，展开和收起各用 0.3 秒。")
        )));
        Section("隐私");
        Add(UI.Card(UI.Stack(
            UI.Dock(null,UI.Check("全局隐私模式",S.Private,v=>app.Privacy()),UI.Btn("遮罩与显示方式",()=>Editor.Privacy(app))),
            UI.Para("隐私遮罩只作用于桌格中的分组。设置、系统图标和资源管理器仍可显示文件名。")
        )));
        Section("桌面操作");
        int[] distances={5,10,15,20};
        var distance=UI.Choice(new[]{"约 0.5 厘米","约 1 厘米","约 1.5 厘米","约 2 厘米"},Array.IndexOf(distances,S.SnapMillimeters),i=>{S.SnapMillimeters=distances[i];app.Save();});
        var gap=UI.Choice(new[]{"紧贴边缘","间隔 6 px","间隔 12 px","间隔 20 px"},S.TouchEdges?0:(S.Gap==6?1:S.Gap==20?3:2),
            i=>{S.TouchEdges=i==0;if(i!=0)S.Gap=new[]{6,12,20}[i-1];app.Save();});
        distance.IsEnabled=gap.IsEnabled=S.Snap;
        Add(UI.Card(UI.Stack(
            UI.Dock(null,UI.Check("分组磁吸与对齐",S.Snap,v=>{S.Snap=v;distance.IsEnabled=gap.IsEnabled=v;app.Save();}),UI.Row(UI.Text("触发距离",12,UI.Muted).Margin(0,0,8),distance,UI.Text("吸附后",12,UI.Muted).Margin(18,0,8),gap)),
            UI.Para("拖动左右边缘可吸附到相同宽度或对齐边缘。按住 Alt 暂停吸附，按 Esc 取消拖动。"),
            UI.Check("锁定所有分组的位置和大小",S.Lock,v=>{S.Lock=v;app.Changed();}),
            UI.Check("双击空白处隐藏或恢复分组",S.Quick,v=>{S.Quick=v;app.Save();}),
            UI.Para("保留 Windows 原图标时，请通过托盘隐藏分组，在桌面概览中绘制分组。")
        )));
        Section("启动");
        var mode=Win.StartupMode();
        var startupInfo=UI.Para(LoginText(mode));
        var direct=UI.Check("登录时直接显示整理后的桌面",Win.DirectDesktop,v=>{
            try{Win.DirectDesktop=v;app.UpdateLogin();}
            catch(Exception ex){Rebuild();UI.Error(ex.Message);}
        });
        direct.IsEnabled=S.HideNative&&mode!=LoginMode.Off;
        Add(UI.Card(UI.Stack(
            UI.Check("登录 Windows 时自动启动桌格",mode!=LoginMode.Off,v=>{
                try{Win.Startup(v);app.UpdateLogin();mode=Win.StartupMode();startupInfo.Text=LoginText(mode);direct.IsEnabled=S.HideNative&&mode!=LoginMode.Off;}
                catch(Exception ex){Rebuild();UI.Error(ex.Message);}
            }),
            startupInfo,direct,
            UI.Para("需要自启并隐藏原图标。关机时保留 Windows 隐藏图标设置，登录时优先显示加密的分区预览。暂停或退出会恢复原设置。"),
            UI.Check("启动时打开快速查看",S.StartPeek,v=>{S.StartPeek=v;app.Save();})
        )));
    }
    void Backups(){
        var take=UI.Btn("保存快照",delegate{UI.Try(delegate{Store.Snapshot(S,"手动");Rebuild();});},true,"\uE74E");
        var export=UI.Btn("导出布局",delegate{
            var dlg=new SaveFileDialog{Filter="桌格布局 (*.json)|*.json",FileName="DeskGrid-"+DateTime.Today.ToString("yyyyMMdd")+".json"};
            if(dlg.ShowDialog(this)==true)UI.Try(()=>Store.Save(S,dlg.FileName));
        });
        var import=UI.Btn("导入布局",delegate{
            var dlg=new OpenFileDialog{Filter="桌格布局 (*.json)|*.json"};
            if(dlg.ShowDialog(this)==true)Restore(dlg.FileName);
        });
        Add(UI.Card(UI.Stack(UI.Dock(null,UI.Row(take,export.Margin(8,0,8),import),UI.Btn("打开目录",()=>{Directory.CreateDirectory(Store.History);Win.Open(Store.History);})),
            UI.Check("每天自动备份，保留最近 30 份自动快照",S.Daily,v=>{S.Daily=v;app.Save();if(v)UI.Try(()=>Store.Daily(S));}).Margin(0,16,0,5),
            UI.Para("布局包含文件路径，不包含文件内容。请只导入可信来源的布局。恢复前会自动保存当前状态。"))));
        Section("快照历史");
        string[] paths=Directory.Exists(Store.History)?Directory.GetFiles(Store.History,"*.json"):new string[0];
        if(paths.Length==0)Add(UI.Card(UI.Para("尚无快照，点击上方的「保存快照」创建第一份。")));
        foreach(string path in paths.OrderByDescending(x=>x).Take(60)){
            var name=UI.Text(Path.GetFileNameWithoutExtension(path),13,UI.Ink,true);
            Add(UI.Card(UI.Dock(UI.Glyph("\uE81C",18,UI.Blue).Margin(0,0,12),name,UI.Btn("恢复",()=>Restore(path))),12));
        }
        Add(UI.Btn("恢复初始分组与规则",delegate{if(UI.Confirm("恢复初始布局并备份当前布局？"))UI.Try(()=>app.Replace(State.Initial(Win.Work)));}));
    }
    void Restore(string path){
        UI.Try(delegate{var state=Store.Read(path);
            if(UI.Confirm("确认恢复这份布局？\n"+state.Pages.Count+" 个页面，"+state.Groups.Count+" 个分组，"+state.Rules.Count+" 条规则。"))app.Replace(state);
        });
    }
    void Shortcuts(){
        var p=UI.Stack();
        string[] actions={"快速查看 / 返回","显示或隐藏分组","框选新分组","开启或关闭隐私模式","查找桌面、固定项目和文件夹入口","切换桌面页","关闭快速查看或取消绘制","搜索当前标签","刷新所有分组","移入回收站","多选 / 连续选择","剪切 / 复制 / 粘贴","移动选择，按住 Shift 连选","框选文件，按住 Ctrl 追加","创建文件夹标签","暂时取消吸附","滚动切换标签","折叠或展开分组","多选分组"};
        string[] keys={app.KeyName(0),app.KeyName(1),app.KeyName(2),app.KeyName(5),app.KeyName(6),app.KeyName(3)+"  /  "+app.KeyName(4),"Esc","Ctrl + F","F5","Delete","Ctrl / Shift + 单击","Ctrl + X / C / V","方向键 / Home / End","分组内左键拖动","Alt + 拖入文件夹","Alt + 拖动分组","标题栏滚轮","双击标题栏","左键框选 / Ctrl + 单击标题"};
        Add(UI.Dock(null,UI.Check("启用全局快捷键",S.Hotkeys,v=>{S.Hotkeys=v;app.Hotkeys();app.Save();Rebuild();}),UI.Btn("自定义快捷键",()=>Editor.Shortcuts(app))).Margin(0,0,0,12));
        for(int i=0;i<keys.Length;i++){
            var cap=new Border{Background=UI.Paint("#EEF1FA"),CornerRadius=new CornerRadius(6),Padding=new Thickness(10,4,10,4),Child=UI.Text(keys[i],12,UI.Ink,true)};
            p.Children.Add(UI.Dock(null,UI.Text(actions[i]),cap).Margin(0,4,0,4));
        }
        if(app.Conflicts!="")Add(UI.Card(UI.Para("以下快捷键被占用，请在“自定义快捷键”中修改。  "+app.Conflicts)));
        Add(UI.Card(p));
        Add(UI.Para("右键选择“新建”创建文件或文件夹，Shift + 右键打开 Windows 菜单。隐藏原图标时，右键拖动桌面空白处创建分组。滚动鼠标滚轮或按住中键水平拖动可切换页面。"));
    }
}
}
