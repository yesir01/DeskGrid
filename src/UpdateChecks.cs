using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Web.Script.Serialization;
using Forms=System.Windows.Forms;
namespace DeskGrid {
static partial class Verification {
    static void MenuScopeChecks(Hub h){
        bool hot=h.S.Hotkeys;
        using(var tray=new Forms.ContextMenuStrip{ShowImageMargin=false}){
            h.FillTray(tray);
            var labels=tray.Items.OfType<Forms.ToolStripMenuItem>().Select(x=>x.Text).ToArray();
            Check(labels.SequenceEqual(new[]{"打开桌格设置","快速查看","查找项目","隐藏分组","开启隐私模式","打开日志文件夹","暂停分区","退出桌格"}),"tray includes diagnostics among the eight global actions");
            tray.Size=tray.GetPreferredSize(System.Drawing.Size.Empty);
            tray.PerformLayout();
            using(var preview=new System.Drawing.Bitmap(tray.Width,tray.Height)){
                tray.DrawToBitmap(preview,new System.Drawing.Rectangle(0,0,preview.Width,preview.Height));
                preview.Save(Path.Combine(Root,"tray.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            h.S.Hotkeys=false;h.Desk.Hidden=true;h.S.Private=true;h.FillTray(tray);
            Check(tray.Items.OfType<Forms.ToolStripMenuItem>().All(i=>string.IsNullOrEmpty(i.ShortcutKeyDisplayString))&&
                tray.Items.OfType<Forms.ToolStripMenuItem>().Any(i=>i.Text=="显示分组")&&
                tray.Items.OfType<Forms.ToolStripMenuItem>().Any(i=>i.Text=="关闭隐私模式"),"tray actions reflect hidden groups, privacy and disabled shortcuts");
            h.Desk.Hidden=false;h.S.Private=false;h.S.Hotkeys=hot;
            h.Running=false;h.FillTray(tray);
            Check(tray.Items.OfType<Forms.ToolStripMenuItem>().Select(i=>i.Text).SequenceEqual(new[]{"打开桌格设置","打开日志文件夹","启用桌面分区","退出桌格"}),"paused tray keeps access to diagnostics");
            h.Running=true;
        }
        var menu=h.Desk.BuildDesktopMenu(new System.Windows.Point());
        Check(menu.Items.OfType<MenuItem>().Any(i=>i.InputGestureText=="F5")&&!menu.Items.OfType<MenuItem>().Any(i=>object.Equals(i.Header,"切换桌面页")),"desktop retains refresh and hides single page switcher");
        var g=h.Desk.Layer.Children.OfType<GroupView>().First(x=>x.Group.Tab.Folder=="");
        Check(!g.BuildGroupMenu().Items.OfType<MenuItem>().Any(i=>new[]{"刷新","移至桌面页","桌格设置"}.Contains((string)i.Header)),"regular group menu has no global refresh or idle page command");
        Check(!g.BuildItemMenu(h.Files.First(f=>f.Dir)).Items.OfType<MenuItem>().Any(i=>object.Equals(i.Header,"在资源管理器中打开")),"ordinary folder has one open action");
        var second=new Page{Name="temp"};h.S.Pages.Add(second);
        Check(h.Desk.BuildDesktopMenu(new System.Windows.Point()).Items.OfType<MenuItem>().Any(i=>object.Equals(i.Header,"切换桌面页"))&&
            g.BuildGroupMenu().Items.OfType<MenuItem>().Any(i=>object.Equals(i.Header,"移至桌面页")),"multi-page actions appear when relevant");
        h.S.Pages.Remove(second);
    }
    static void UpdateChecks(Center center){
        var ui=center.UpdateUI;
        Check(ui.Badge.Visibility==System.Windows.Visibility.Collapsed&&ui.VersionButton.IsVisible,"no update placeholder and visible manual version control");
        const string name="DeskGrid-Setup-2.10.0-x64.exe";
        var asset=new Updates.Asset{name=name,size=3,browser_download_url=Updates.Web+"/download/v2.10.0/"+name,
            digest="sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"};
        string json=new JavaScriptSerializer().Serialize(new Updates.Release{tag_name="v2.10.0",assets=new[]{asset}});
        int calls=0;
        var cache=new ReleaseCheck(()=>{System.Threading.Interlocked.Increment(ref calls);return json;});
        var first=cache.Check(false);
        Check(object.ReferenceEquals(first,cache.Check(true)),"manual and quiet checks share a pending request");
        for(int i=0;i<30&&!first.IsCompleted;i++)Drain(40);
        Check(first.Status==System.Threading.Tasks.TaskStatus.RanToCompletion&&calls==1&&first.Result!=null&&
            object.ReferenceEquals(first,cache.Check(false)),"reopening settings reuses verified release");
        ui.ShowOffer(first.Result);Drain(60);
        Check(ui.Badge.IsVisible&&Descend<TextBlock>(ui.Badge).Any(x=>x.Text=="更新到 2.10.0"),"newer stable release shows version in sidebar");
        var contents=(System.Windows.FrameworkElement)center.Content;
        Render(contents,"settings-update",(int)contents.ActualWidth,(int)contents.ActualHeight);
        var manual=cache.Check(true);
        for(int i=0;i<30&&!manual.IsCompleted;i++)Drain(40);
        Check(manual.Status==System.Threading.Tasks.TaskStatus.RanToCompletion&&calls==2,"manual check bypasses completed cache");
        var failed=new ReleaseCheck(()=>{throw new IOException("simulated offline");});
        var offline=failed.Check(false);
        for(int i=0;i<30&&!offline.IsCompleted;i++)Drain(40);
        Check(offline.IsFaulted&&offline.Exception.GetBaseException() is IOException&&object.ReferenceEquals(offline,failed.Check(false)),"offline retry is throttled");
        string v;
        ui.ShowOffer(Updates.Parse(json,new Version("2.10.0"),out v));Drain(60);
        Check(!ui.Badge.IsVisible&&ui.Badge.Visibility==System.Windows.Visibility.Collapsed,"same version hides badge and releases layout space");
        var installed=new Version("2.9.0");
        Check(Updates.Parse(json,installed,out v).name==name&&v=="2.10.0","GitHub numeric release comparison");
        Check(Updates.Parse(json,new Version("2.10.0"),out v)==null&&Updates.Parse(json,new Version("3.0.0"),out v)==null,"skip current version and downgrade");
        var assemblyVersion=typeof(Program).Assembly.GetName().Version;
        Check(assemblyVersion.Revision==0&&assemblyVersion.ToString(3)==Updates.VersionText,"application uses a three-part release version");
        var file=System.Diagnostics.FileVersionInfo.GetVersionInfo(Win.Exe);
        Check(file.FileVersion==Updates.VersionText&&file.ProductVersion==Updates.VersionText,"file and product version match the settings page");
        string patch=json.Replace("2.10.0","2.1.1");
        var upgrade=Updates.Parse(patch,new Version("2.1.0"),out v);
        Check(upgrade!=null&&upgrade.name=="DeskGrid-Setup-2.1.1-x64.exe"&&v=="2.1.1","previous stable version can upgrade with a three-part tag");
        Check(Updates.Parse(patch,new Version(2,1,0,1),out v)!=null,"legacy build can upgrade to the next patch");
        Check(Updates.Parse(patch,new Version(2,1,1,0),out v)==null&&Updates.Parse(patch,new Version("2.1.1"),out v)==null,"no repeat upgrade for the current patch");
        foreach(string bad in new[]{json.Replace("sha256:","md5:"),json.Replace("github.com","example.com"),
            json.Replace("2.10.0","2.10"),json.Replace("2.10.0","2.10.0.1.1"),json.Replace("2.10.0","2.10.0.1"),
            json.Replace("2.10.0","2.10.0.0"),json.Replace("2.10.0","2.010.0"),json.Replace("2.10.0-x64","2.10.1-x64"),
            json.Replace("v2.10.0","v2.10.0-beta"),json.Replace("\"prerelease\":false","\"prerelease\":true"),
            json.Replace("\"draft\":false","\"draft\":true"),json.Replace("\"size\":3","\"size\":90000000")}){
            bool rejected=false;
            try{Updates.Parse(bad,installed,out v);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"reject invalid release metadata");
        }
        Check(Updates.Valid(new MemoryStream(new byte[]{97,98,99}),asset)&&
            !Updates.Valid(new MemoryStream(new byte[]{97,98,100}),asset)&&
            !Updates.Valid(new MemoryStream(new byte[]{97,98}),asset),"GitHub SHA-256 accepts matching bytes only");
        Version current=typeof(Program).Assembly.GetName().Version;
        Check(SetupBridge.Accepts(Win.Exe,current)&&!SetupBridge.Accepts(Win.Exe,new Version("0.0"))&&
            !SetupBridge.Accepts(Path.Combine(Root,"checks.txt"),current),"installer recognizes app and refuses unrelated files and downgrades");
        Check(SetupBridge.Channel(Win.Exe)==SetupBridge.Channel(Win.Exe.ToUpperInvariant())&&
            SetupBridge.Channel(Win.Exe)!=SetupBridge.Channel(Win.Exe+".bak"),"installer exit signal scoped to install path");
    }
}
}
