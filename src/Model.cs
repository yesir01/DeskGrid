using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;

namespace DeskGrid {
public class Page {
    public string Id=Guid.NewGuid().ToString("N"), Name="新页面";
}
public class Shelf {
    public string Id=Guid.NewGuid().ToString("N"),Name="新分组",Folder="",Sort="默认",Filter="",Color="";
    public List<string> Pins=new List<string>();
    public List<string> Order=new List<string>();

    internal void Unpin(string[] paths){
        var pinned=new HashSet<string>(Pins.Intersect(paths,StringComparer.OrdinalIgnoreCase),StringComparer.OrdinalIgnoreCase);
        Pins.RemoveAll(pinned.Contains);
        Order.RemoveAll(pinned.Contains);
    }
}
public class BoxSpot {
    public string Id;
    public double X,Y,W,H;
    internal bool Valid(){
        return W>=1&&H>=1&&!double.IsNaN(X+Y+W+H)&&!double.IsInfinity(X+Y+W+H);
    }
}
public class Box {
    public string Id=Guid.NewGuid().ToString("N"),Page,Color="#172641";
    public double X,Y,W=430,H=320,Opacity=68,Radius=12,Size=40;
    public bool Fold,Hover,Locked,Sticky,List,Light,Tint,Keep,ResetFolder,Private,Wallpaper;
    public bool AutoHeader;
    public bool Glass=true;
    public int? HoverCloseMs; // null inherits the global delay, zero explicitly closes immediately.
    public int Blur=24;
    public int Selected;
    public List<Shelf> Tabs=new List<Shelf>();
    [ScriptIgnore] public Shelf Tab {get{return Tabs[Math.Max(0,Math.Min(Selected,Tabs.Count-1))];}}
    public const double HeaderHeight=40;
    public void Fit(Rect work,bool allHover=false) {
        W=Math.Min(work.Width,Math.Max(254,W)); H=Math.Min(work.Height,Math.Max(154,H));
        X=Math.Max(work.X,Math.Min(work.Right-W,X)); Y=Math.Max(work.Y,Math.Min(work.Bottom-((Fold||Hover||allHover)?HeaderHeight:H),Y));
    }
    public string Label(){return string.Join(" / ",Tabs.Select(t=>t.Name));}
}
public class Entry {
    public string Path,Name,Title,Ext,Destination;
    public bool Dir,Auto;
    public long Bytes;
    public DateTime Modified,Created;
    public Entry(string file,bool auto=false) {
        Auto=auto;
        Dir=(File.GetAttributes(file)&FileAttributes.Directory)!=0;
        SetPath(file);
        FileSystemInfo fi=Dir?(FileSystemInfo)new DirectoryInfo(file):new FileInfo(file);
        Modified=fi.LastWriteTime; Created=fi.CreationTime;
        if(!Dir)Bytes=((FileInfo)fi).Length;
    }
    internal Entry WithPath(string file){
        var copy=(Entry)MemberwiseClone();
        copy.Destination=null;
        copy.SetPath(file);
        return copy;
    }
    void SetPath(string file){
        Path=file;Name=System.IO.Path.GetFileName(file.TrimEnd('\\'));
        if(string.IsNullOrEmpty(Name))Name=file;
        Ext=Dir?"":System.IO.Path.GetExtension(Name).ToLowerInvariant();
        Title=(Ext==".lnk"||Ext==".url")?System.IO.Path.GetFileNameWithoutExtension(Name):Name;
    }
    public string Target(){
        if(Destination==null)Destination=Ext==".lnk"?Win.LinkTarget(Path,Modified):Path;
        return Destination;
    }
    public static IEnumerable<Entry> Read(string folder,bool auto=false) {
        foreach(var path in Directory.GetFileSystemEntries(folder)) {
            Entry e=null;
            try{
                if((File.GetAttributes(path)&(FileAttributes.Hidden|FileAttributes.System))==0)
                    e=new Entry(path,auto);
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            if(e!=null)yield return e;
        }
    }
}
public class Rule {
    public string Kind="扩展名",Value="",To;
    public bool Enabled=true;
    public static readonly string[] Kinds={"扩展名","名称","文件夹","修改天数以内","创建天数以内","目标路径","所有项目"};
    public static bool MatchText(string input,string patterns,bool extension=false){
        foreach(string raw in patterns.Split(new char[]{',',';','，','；'},StringSplitOptions.RemoveEmptyEntries)){
            string p=raw.Trim(); if(p=="")continue;
            if(extension){if(p.StartsWith("*."))p=p.Substring(1);else if(!p.StartsWith(".")&&p!="*")p="."+p;}
            if(!p.Contains("*")&&!p.Contains("?")){
                if(extension?string.Equals(input,p,StringComparison.OrdinalIgnoreCase):input.IndexOf(p,StringComparison.OrdinalIgnoreCase)>=0)return true;
            }else{
                try{if(Regex.IsMatch(input,"^"+Regex.Escape(p).Replace("\\*",".*").Replace("\\?",".")+"$",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(25)))return true;}
                catch(RegexMatchTimeoutException){}
            }
        }return false;
    }
    public bool Accept(Entry e){
        if(!Enabled)return false;
        int n;
        switch(Kind){
            case "所有项目":return true;
            case "文件夹":return e.Dir;
            case "扩展名":return !e.Dir&&MatchText(e.Ext,Value,true);
            case "名称":return MatchText(e.Name,Value);
            case "目标路径":return MatchText(e.Target(),Value);
            case "创建天数以内":case "修改天数以内":
                return int.TryParse(Value,out n)&&n>=0&&(DateTime.Today-(Kind=="创建天数以内"?e.Created:e.Modified).Date).Days<=n;
        }return false;
    }
}
public class State {
    public int Format=1;
    public string Current,Default;
    public List<Page> Pages=new List<Page>();
    public List<Box> Groups=new List<Box>();
    public Dictionary<string,List<BoxSpot>> Displays=new Dictionary<string,List<BoxSpot>>();
    const int DisplayLimit=16;
    string displayKey;
    public List<Rule> Rules=new List<Rule>();
    public bool Private,Quick=true,Snap=true,Lock,Hotkeys=true,Single,ShowExt=true,AllHover;
    public int Gap=12,SnapMillimeters=2;
    public int HoverCloseMs=0;
    public const int MaxHoverCloseMs=60000;
    public bool TouchEdges=true;
    public bool HideTitle=true,HidePicture=true,HideName=true,DeepSearch;
    public int RevealMode=0;
    public int[] Shortcuts={0x44,0x48,0x4E,0x25,0x27,0x50,0x46};
    [ScriptIgnore] public Page Active{get{return Pages.First(p=>p.Id==Current);}}
    [ScriptIgnore] public IEnumerable<Shelf> Manual{get{return Groups.SelectMany(b=>b.Tabs).Where(t=>t.Folder=="");}}
    [ScriptIgnore] public IEnumerable<Box> Visible{get{return Groups.Where(b=>b.Page==Current||b.Sticky);}}
    public static string[] Colors={"#1B2741","#15454D","#41335F","#234165","#4F3044","#243E39"};
    public static State Initial(Rect work){
        State s=new State(); Page page=new Page{Name="主桌面"};s.Pages.Add(page);s.Current=page.Id;
        string[] names={"应用程序","文件夹","文档","图片与影音","其他文件"};
        for(int i=0;i<names.Length;i++){
            Box b=new Box{Page=s.Current,Color=Colors[i],Size=36};
            b.Tabs.Add(new Shelf{Name=names[i]});s.Groups.Add(b);
        }
        s.Rules.Add(new Rule{Kind="文件夹",To=s.Groups[1].Tab.Id});
        s.Rules.Add(new Rule{Value="lnk, url, exe, appref-ms, msc",To=s.Groups[0].Tab.Id});
        s.Rules.Add(new Rule{Value="doc, docx, xls, xlsx, xlsm, ppt, pptx, txt, pdf, md, csv, rtf, odt, et, wps, epub",To=s.Groups[2].Tab.Id});
        s.Rules.Add(new Rule{Value="jpg, jpeg, png, gif, bmp, webp, svg, heic, tif, mp3, wav, flac, mp4, wmv, mov, avi, mkv, m4a",To=s.Groups[3].Tab.Id});
        s.Default=s.Groups[4].Tab.Id;
        s.Arrange(work,0);return s;
    }
    internal void RememberDisplay(){
        if(displayKey==null)return;
        Displays[displayKey]=Groups.Select(b=>new BoxSpot{Id=b.Id,X=b.X,Y=b.Y,W=b.W,H=b.H}).ToList();
        if(Displays.Count>DisplayLimit)TrimDisplays();
    }
    void TrimDisplays(){
        if(Displays==null)Displays=new Dictionary<string,List<BoxSpot>>();
        var ids=new HashSet<string>(Groups.Select(b=>b.Id));
        foreach(var pair in Displays.ToArray()){
            var seen=new HashSet<string>();
            var spots=pair.Value;
            if(spots!=null)spots.RemoveAll(p=>p==null||string.IsNullOrEmpty(p.Id)||!ids.Contains(p.Id)||!p.Valid()||!seen.Add(p.Id));
            if(string.IsNullOrWhiteSpace(pair.Key)||spots==null||spots.Count==0)Displays.Remove(pair.Key);
        }
        if(Displays.Count>DisplayLimit){
            var expired=new HashSet<string>(Displays.Keys.Where(key=>key!=displayKey).Take(Displays.Count-DisplayLimit));
            Displays=Displays.Where(pair=>!expired.Contains(pair.Key)).ToDictionary(pair=>pair.Key,pair=>pair.Value);
        }
    }
    internal bool FitDisplay(DesktopArea area){
        string key=area.Signature;
        bool changed=displayKey!=key;
        if(changed){
            // The old key retains its original DPI even after Win.Scale has changed.
            RememberDisplay();
            List<BoxSpot> spots;
            if(Displays.TryGetValue(key,out spots)){
                var byId=spots.ToDictionary(p=>p.Id);
                foreach(var b in Groups){
                    BoxSpot spot;
                    if(!byId.TryGetValue(b.Id,out spot))continue;
                    b.X=spot.X;b.Y=spot.Y;b.W=spot.W;b.H=spot.H;
                }
            }
            displayKey=key;
        }
        foreach(var b in Groups)b.Fit(area.Closest(new Point(b.X+b.W*.5,b.Y+20)),AllHover);
        RememberDisplay();
        return changed;
    }
    public void Arrange(Rect work,int mode){
        var list=Visible.Where(b=>!b.Locked).ToList(); if(list.Count==0)return;
        double g=Gap,x=work.Left+g*1.5,y=work.Top+g*1.5,w=work.Width-3*g,h=work.Height-3*g;
        int cols=mode==1?Math.Max(1,Math.Min(list.Count,(int)(w/320))):mode==2?2:(int)Math.Ceiling(Math.Sqrt(list.Count));
        cols=Math.Max(1,Math.Min(cols,(int)((w+g)/(254+g))));
        for(int i=0;i<list.Count;i++){
            Box b=list[i];
            if(mode==0&&list.Count==5&&w>980&&h>570){
                double a=Math.Round((w-2*g)*.389),c=Math.Floor((w-a-2*g)/2),r=Math.Floor((h-g)*.40);
                b.X=i==0?x:i<3?x+a+g:x+a+c+2*g;
                b.Y=i==0||i%2==1?y:y+r+g;
                b.W=i==0?a:c; b.H=i==0?h:i%2==1?r:h-r-g;
            }else{
                int rows=(list.Count+cols-1)/cols,col=i%cols,row=i/cols;
                double a=Math.Floor((w+g)/cols),r=Math.Floor((h+g)/rows);
                b.X=x+a*col;b.Y=y+r*row;b.W=a-g;b.H=r-g;
                if(i==list.Count-1)b.W=x+w-b.X;
            }
            b.Fit(work);
        }
    }
    public string Label(Shelf t){
        Box b=Groups.FirstOrDefault(q=>q.Tabs.Contains(t));
        return b==null?"":Pages.First(p=>p.Id==b.Page).Name+"  /  "+t.Name;
    }
    public void RemoveTab(Box b,Shelf t){
        t.Order.Clear();
        b.Tabs.Remove(t);if(b.Tabs.Count==0)Groups.Remove(b);else b.Selected=Math.Max(0,Math.Min(b.Selected,b.Tabs.Count-1));
        Repair();
    }
    public void Repair(){
        TrimDisplays();
        var ids=new HashSet<string>(Manual.Select(t=>t.Id));
        Rules.RemoveAll(r=>!ids.Contains(r.To));
        if(!ids.Contains(Default))Default=ids.FirstOrDefault();
    }
    public void Pin(Shelf tab,IEnumerable<string> paths,int index=-1){
        if(tab.Folder!="")throw new InvalidOperationException("文件夹入口仅显示真实目录内容。");
        var arr=paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var set=new HashSet<string>(arr,StringComparer.OrdinalIgnoreCase);
        if(index>=0)index-=tab.Pins.Take(index).Count(p=>set.Contains(p));
        foreach(var t in Manual){
            t.Pins.RemoveAll(set.Contains);
            if(t!=tab)t.Order.RemoveAll(set.Contains);
        }
        tab.Pins.InsertRange(index<0?tab.Pins.Count:Math.Min(index,tab.Pins.Count),arr);
    }
    internal void DropItems(Shelf tab,string source,string[] paths,IEnumerable<Entry> current,string before){
        var moved=paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if(source!=tab.Id)Pin(tab,moved);
        if(tab.Sort!="默认"||before==null)return;
        var order=current.Select(e=>e.Path).ToList();
        int at=order.FindIndex(p=>string.Equals(p,before,StringComparison.OrdinalIgnoreCase));
        if(at<0)return;
        var set=new HashSet<string>(moved,StringComparer.OrdinalIgnoreCase);
        at-=order.Take(at).Count(set.Contains);
        order.RemoveAll(set.Contains);
        order.InsertRange(at,moved);
        tab.Order=order;
    }
    internal static string Remap(string path,string source,string target,bool directory){
        if(string.IsNullOrEmpty(path))return path;
        if(path.Equals(source,StringComparison.OrdinalIgnoreCase)||
           (directory&&path.StartsWith(source+"\\",StringComparison.OrdinalIgnoreCase)))
            return target+path.Substring(source.Length);
        return path;
    }
    internal bool RenameReferences(string oldPath,string newPath,bool directory){
        bool changed=false;
        foreach(var tab in Groups.SelectMany(g=>g.Tabs)){
            if(directory){
                string next=Remap(tab.Folder,oldPath,newPath,true);
                if(next!=tab.Folder){tab.Folder=next;changed=true;}
            }
            foreach(var list in new[]{tab.Pins,tab.Order}){
                for(int i=0;i<list.Count;i++){
                    string next=Remap(list[i],oldPath,newPath,directory);
                    if(next!=list[i]){list[i]=next;changed=true;}
                }
            }
        }
        return changed;
    }
    public Dictionary<string,List<Entry>> Classify(IEnumerable<Entry> desktop,out int missing){
        return Classify(desktop,out missing,new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),true,null);
    }
    internal Dictionary<string,List<Entry>> Classify(IEnumerable<Entry> desktop,out int missing,
        Dictionary<string,Entry> externalPins,HashSet<string> missingPins,bool allowLocal,Action requestScan){
        missing=0;
        var bins=Manual.ToDictionary(t=>t.Id,t=>new List<Entry>());
        var all=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
        foreach(Entry e in desktop)all[e.Path]=e;
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(Shelf tab in Manual)foreach(string path in tab.Pins){
            if(!seen.Add(path))continue;
            Entry item;
            if(!all.TryGetValue(path,out item)&&!externalPins.TryGetValue(path,out item)){
                if(missingPins.Contains(path)){missing++;continue;}
                if(!allowLocal||path.StartsWith(@"\\",StringComparison.Ordinal)){
                    if(requestScan!=null)requestScan();
                    missing++;continue;
                }
                try{item=new Entry(path);externalPins[path]=item;}
                catch{missingPins.Add(path);missing++;continue;}
            }
            bins[tab.Id].Add(item);
        }
        bool warm=requestScan!=null&&Rules.Any(r=>r.Enabled&&r.Kind=="目标路径");
        foreach(Entry item in all.Values.OrderBy(e=>e.Title,StringComparer.CurrentCultureIgnoreCase)){
            if(seen.Contains(item.Path))continue;
            // A target rule may have been enabled while the last scan was running.
            bool cold=warm&&item.Ext==".lnk"&&item.Destination==null&&
                !Win.TryLinkTarget(item.Path,item.Modified,out item.Destination);
            if(cold)requestScan();
            Rule rule=Rules.FirstOrDefault(r=>(!cold||r.Kind!="目标路径")&&r.Accept(item));
            string to=rule==null?Default:rule.To;
            if(to!=null&&bins.ContainsKey(to))bins[to].Add(item);
        }
        foreach(var tab in Manual.Where(t=>t.Sort=="默认"&&t.Order.Count!=0)){
            var rank=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<tab.Order.Count;i++)rank[tab.Order[i]]=i;
            bins[tab.Id]=bins[tab.Id].OrderBy(e=>{
                int index;return rank.TryGetValue(e.Path,out index)?index:int.MaxValue;
            }).ToList();
        }
        return bins;
    }
    public static IEnumerable<Entry> Order(IEnumerable<Entry> data,string sort){
        switch(sort){
            case "名称":return data.OrderByDescending(e=>e.Dir).ThenBy(e=>e.Title,StringComparer.CurrentCultureIgnoreCase);
            case "类型":return data.OrderByDescending(e=>e.Dir).ThenBy(e=>e.Ext).ThenBy(e=>e.Title);
            case "最近修改":return data.OrderByDescending(e=>e.Modified);
            case "最近创建":return data.OrderByDescending(e=>e.Created);
            case "大小":return data.OrderByDescending(e=>e.Bytes);
        }
        return data;
    }
    public void Validate(){
        if(Format!=1||Pages.Count<1||Groups.Count<1||!Manual.Any())throw new InvalidDataException("布局格式不受支持或缺少普通分组。");
        var ids=new HashSet<string>();
        foreach(Page p in Pages)if(string.IsNullOrEmpty(p.Id)||!ids.Add(p.Id)||string.IsNullOrWhiteSpace(p.Name))throw new InvalidDataException("页面数据无效");
        if(!ids.Contains(Current))throw new InvalidDataException("当前页无效");
        foreach(Box b in Groups){
            if(!Pages.Any(p=>p.Id==b.Page)||!ids.Add(b.Id)||b.Tabs.Count==0||!IsColor(b.Color)||b.W<1||b.H<1||double.IsNaN(b.X+b.Y+b.W+b.H)||double.IsInfinity(b.X+b.Y+b.W+b.H))throw new InvalidDataException("分组数据无效");
            if(b.HoverCloseMs.HasValue)b.HoverCloseMs=Math.Max(0,Math.Min(MaxHoverCloseMs,b.HoverCloseMs.Value));
            b.Blur=Math.Max(8,Math.Min(48,b.Blur));
            b.Opacity=Math.Max(8,Math.Min(100,b.Opacity));b.Radius=Math.Max(0,Math.Min(30,b.Radius));b.Size=Math.Max(20,Math.Min(80,b.Size));
            b.Selected=Math.Max(0,Math.Min(b.Selected,b.Tabs.Count-1));
            foreach(Shelf t in b.Tabs){
                if(!ids.Add(t.Id)||string.IsNullOrEmpty(t.Id)||string.IsNullOrWhiteSpace(t.Name)||t.Folder==null||t.Pins==null||(t.Color!=""&&!IsColor(t.Color)))throw new InvalidDataException("标签数据无效");
                if(t.Folder!=""&&!LocalOrShare(t.Folder)||t.Pins.Any(path=>!LocalOrShare(path)))throw new InvalidDataException("无效的文件引用");
                if(t.Order==null)t.Order=new List<string>();
                else t.Order=t.Order.Where(ValidOrderPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }
        }
        if(Rules.Any(r=>r.Value==null||!Rule.Kinds.Contains(r.Kind)))throw new InvalidDataException("规则数据无效");
        if(Shortcuts==null||Shortcuts.Length!=7||Shortcuts.Any(k=>k<0||k>254)||Shortcuts.Where(k=>k!=0).Distinct().Count()!=Shortcuts.Count(k=>k!=0))
            throw new InvalidDataException("无效的快捷键");
        if(!HideTitle&&!HidePicture&&!HideName)HideName=true;
        RevealMode=Math.Max(0,Math.Min(2,RevealMode));
        HoverCloseMs=Math.Max(0,Math.Min(MaxHoverCloseMs,HoverCloseMs));
        Snap=true;TouchEdges=true;SnapMillimeters=2;
        Gap=Math.Max(4,Math.Min(32,Gap));Repair();
    }
    public static bool IsColor(string hex){return hex!=null&&Regex.IsMatch(hex,"^#[0-9a-fA-F]{6}$");}
    static bool ValidOrderPath(string path){
        if(!LocalOrShare(path)||path.IndexOfAny(new[]{'*','?',':'},2)>=0)return false;
        try{return Path.GetFullPath(path).Equals(path,StringComparison.OrdinalIgnoreCase);}
        catch(ArgumentException){return false;}
        catch(NotSupportedException){return false;}
        catch(IOException){return false;}
    }
    static bool LocalOrShare(string p){return p!=null&&Regex.IsMatch(p,@"^([a-zA-Z]:\\|\\\\[^?.])");}
}
public static class Store {
    public static string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeskGrid");
    public static string FileName {get{return Path.Combine(Home,"layout.json");}}
    public static string History {get{return Path.Combine(Home,"Snapshots");}}
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=16777216};}
    public static State Read(string path){
        if(new FileInfo(path).Length>16777216)throw new InvalidDataException("布局文件过大");
        State s=Json().Deserialize<State>(File.ReadAllText(path));s.Validate();
        if(s.AllHover){
            foreach(var group in s.Groups)group.Hover=true;
            s.AllHover=false;
        }
        return s;
    }
    public static State Copy(State s){return Json().Deserialize<State>(Json().Serialize(s));}
    public static void Save(State s,string path){
        s.RememberDisplay();s.Validate();Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,Json().Serialize(s),new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,path==FileName?path+".bak":null,true);
            else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static string Snapshot(State s){
        string path=Path.Combine(History,DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff")+" 手动.json");Save(s,path);return path;
    }
    internal static int CleanLegacySnapshots(){
        int removed=0;
        try{
            if(!Directory.Exists(History)||(File.GetAttributes(History)&FileAttributes.ReparsePoint)!=0)return 0;
            foreach(string path in Directory.GetFiles(History,"*.json")){
                string name=Path.GetFileName(path);
                if(!Regex.IsMatch(name,@"^[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}-[0-9]{2}-[0-9]{2}-[0-9]{3} (自动|排列前|恢复前)\.json\z"))continue;
                DateTime stamp;
                if(!DateTime.TryParseExact(name.Substring(0,23),"yyyy-MM-dd HH-mm-ss-fff",
                   System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out stamp))continue;
                try{
                    if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
                    Read(path); // Leave unrelated or unrecognized documents untouched.
                    File.Delete(path);removed++;
                }catch(Exception ex){Journal.Warn("Migration","跳过无法确认或清理的快照 "+ex.GetType().Name);}
            }
        }catch(Exception ex){Program.Log(ex);}
        if(removed!=0)Journal.Info("Migration","清理旧版自动快照 "+removed+" 份");
        return removed;
    }
}
}
