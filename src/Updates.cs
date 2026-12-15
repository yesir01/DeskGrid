using System;
using System.Linq;
using System.Net;
using System.IO;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace DeskGrid {
static class Updates {
    internal const string Project="yesir01/DeskGrid";
    internal const string Api="https://api.github.com/repos/"+Project+"/releases/latest";
    internal const string Web="https://github.com/"+Project+"/releases";
    internal static string VersionText{get{return Program.ReleaseVersion;}}
    internal const string VersionPattern=@"(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}";
    internal class Asset {
        internal string Version;
        public string name{get;set;}
        public long size{get;set;}
        public string digest{get;set;}
        public string browser_download_url{get;set;}
    }
    internal class Release {
        public string tag_name{get;set;}
        public bool prerelease{get;set;}
        public bool draft{get;set;}
        public Asset[] assets{get;set;}
    }
    internal static Asset Parse(string json,Version installed,out string version){
        var r=new JavaScriptSerializer{MaxJsonLength=1048576}.Deserialize<Release>(json);
        if(r==null||r.draft||r.prerelease||!Regex.IsMatch(r.tag_name??"",@"\Av"+VersionPattern+@"\z"))
            throw new InvalidDataException("未找到可用的正式版本。");
        version=r.tag_name.Substring(1);
        if(new Version(version)<=installed)return null;
        string name="DeskGrid-Setup-"+version+"-x64.exe";
        var asset=(r.assets??new Asset[0]).SingleOrDefault(a=>a!=null&&a.name==name);
        if(asset==null||asset.size<1||asset.size>64*1024*1024||
           asset.browser_download_url!=Web+"/download/"+r.tag_name+"/"+name||
           !Regex.IsMatch(asset.digest??"",@"\Asha256:[0-9a-fA-F]{64}\z"))
            throw new InvalidDataException("发布页缺少可验证的 x64 安装包，请稍后再试。");
        asset.Version=version;
        return asset;
    }
    static HttpWebResponse Open(string url,bool download){
        // The in-box C# compiler can default to legacy TLS even on .NET Framework 4.8.
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var uri=new Uri(url);
        for(int n=0;n<5;n++){
            bool allowed=download?(uri.Host=="github.com"&&uri.AbsolutePath.StartsWith("/"+Project+"/releases/download/",StringComparison.Ordinal)||
                uri.Host=="release-assets.githubusercontent.com"||uri.Host=="objects.githubusercontent.com"):uri.AbsoluteUri==Api;
            if(!allowed||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo.Length!=0)
                throw new InvalidDataException("更新地址不属于指定的 GitHub 发布源。");
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.Proxy=WebRequest.GetSystemWebProxy();
            req.AllowAutoRedirect=false;
            req.Method="GET";req.Timeout=20000;req.ReadWriteTimeout=30000;
            req.UserAgent="DeskGrid/"+VersionText;
            req.Accept=download?"application/octet-stream":"application/vnd.github+json";
            var response=(HttpWebResponse)req.GetResponse();
            if(response.StatusCode==HttpStatusCode.OK)return response;
            using(response){
                string next=response.Headers["Location"];
                if(!download||string.IsNullOrEmpty(next)||(int)response.StatusCode<300||(int)response.StatusCode>=400)
                    throw new InvalidDataException("GitHub 服务暂时不可用。");
                uri=new Uri(uri,next);
            }
        }
        throw new InvalidDataException("更新地址重定向过多。");
    }
    internal static string Latest(){
        using(var response=Open(Api,false))
        using(var reader=new StreamReader(response.GetResponseStream())){
            char[] text=new char[1048577];int n=reader.ReadBlock(text,0,text.Length);
            if(n==text.Length)throw new InvalidDataException("版本信息超出大小限制。");
            return new string(text,0,n);
        }
    }
    internal static bool Valid(Stream input,Asset expected){
        if(input.Length!=expected.size)return false;
        input.Position=0;
        using(var hash=SHA256.Create()){
            var digest="sha256:"+BitConverter.ToString(hash.ComputeHash(input)).Replace("-","");
            return string.Equals(expected.digest,digest,StringComparison.OrdinalIgnoreCase);
        }
    }
    internal static void CleanupOldDownloads(string directory=null){
        try{
            var root=new DirectoryInfo(directory??Path.Combine(Store.Home,"Updates"));
            if(!root.Exists||(root.Attributes&FileAttributes.ReparsePoint)!=0)return;
            var cutoff=DateTime.UtcNow.AddHours(-24);
            foreach(var folder in root.GetDirectories()){
                try{
                    if((folder.Attributes&FileAttributes.ReparsePoint)==0&&folder.LastWriteTimeUtc<cutoff)
                        folder.Delete(true);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static string Fetch(Asset expected,Action<int> progress){
        string dir=Path.Combine(Store.Home,"Updates",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string target=Path.Combine(dir,expected.name);
        string temp=target+".part";
        try{
            using(var response=Open(expected.browser_download_url,true))
            using(var input=response.GetResponseStream())
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                var buffer=new byte[65536];int n;long total=0;
                while((n=input.Read(buffer,0,buffer.Length))>0){
                    total+=n;
                    if(total>expected.size)throw new InvalidDataException("安装包大小不符。");
                    output.Write(buffer,0,n);progress((int)(100*total/expected.size));
                }
                output.Flush();
                if(!Valid(output,expected))throw new InvalidDataException("安装包 SHA-256 校验失败，已取消更新。");
            }
            File.Move(temp,target);return target;
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}

// Called from the WPF dispatcher. Opening a second window or clicking the
// version label while a check is in progress reuses the same network request.
sealed class ReleaseCheck {
    readonly Func<string> read;
    Task<Updates.Asset> request;
    DateTime nextCheck;
    internal ReleaseCheck(Func<string> source=null){read=source??Updates.Latest;}
    internal Task<Updates.Asset> Check(bool manual){
        if(request!=null&&(!request.IsCompleted||(!manual&&DateTime.UtcNow<nextCheck)))return request;
        request=Read();
        return request;
    }
    async Task<Updates.Asset> Read(){
        try{
            var asset=await Task.Run(delegate{
                string version;
                return Updates.Parse(read(),new Version(Updates.VersionText),out version);
            });
            nextCheck=DateTime.UtcNow.AddHours(6);
            return asset;
        }catch{
            nextCheck=DateTime.UtcNow.AddMinutes(15);
            throw;
        }
    }
}

sealed class UpdateControls {
    readonly Center owner;
    readonly Hub app;
    readonly TextBlock text,versionText;
    internal readonly Button Badge,VersionButton;
    bool busy;
    string Caption{get{return "DeskGrid   "+Updates.VersionText+"   ·   x64";}}
    internal UpdateControls(Center window,Hub hub){
        owner=window;app=hub;
        text=UI.Text("",12,UI.White,true);
        Badge=UI.Btn("",null,true);
        Badge.Name="AvailableUpdate";Badge.Visibility=Visibility.Collapsed;
        Badge.Padding=new Thickness(7,5,7,5);Badge.MinHeight=29;
        Badge.Content=UI.Row(UI.Glyph("\uE896",13,UI.White).Margin(0,0,7),text);
        Badge.ToolTip="查看并安装 GitHub 正式版";
        versionText=UI.Text(Caption,11,UI.Muted);
        VersionButton=UI.Btn("",null);
        VersionButton.Name="VersionInfo";VersionButton.Content=versionText;
        VersionButton.ToolTip="单击检查更新";VersionButton.Background=System.Windows.Media.Brushes.Transparent;
        VersionButton.Padding=new Thickness(7,4,7,4);VersionButton.MinHeight=25;
        System.Windows.Automation.AutomationProperties.SetName(VersionButton,Caption+"，单击检查更新");
        if(Program.Test)return;
        VersionButton.Click+=delegate{Check(true);};
        Badge.Click+=delegate{Check(true);};
        owner.Activated+=delegate{if(owner.IsLoaded)Check(false);};
        owner.Loaded+=delegate{Check(false);};
    }
    internal void ShowOffer(Updates.Asset asset){
        text.Text=asset==null?"":"更新到 "+asset.Version;
        Badge.Visibility=asset==null?Visibility.Collapsed:Visibility.Visible;
        System.Windows.Automation.AutomationProperties.SetName(Badge,text.Text);
    }
    async void Check(bool manual){
        if(busy||app.Closing||!owner.IsVisible)return;
        if(manual){
            busy=true;Badge.IsEnabled=VersionButton.IsEnabled=false;
            if(Badge.Visibility==Visibility.Visible)text.Text="正在检查…";
            else versionText.Text="正在检查…";
        }
        Updates.Asset asset=null;
        try{
            asset=await app.Releases.Check(manual);
            if(!owner.IsVisible||app.Closing||(!manual&&busy))return;
            ShowOffer(asset);
            if(!manual)return;
            if(asset==null){
                MessageBox.Show(owner,"你正在使用最新版本  "+Updates.VersionText,"桌格更新",MessageBoxButton.OK,MessageBoxImage.Information);
                return;
            }
            string version=asset.Version;
            var details=UI.Stack(UI.Text("当前版本  "+Updates.VersionText+"     →     新版本  "+version,14,UI.Ink,true),
                UI.Para("从 GitHub 的 "+Updates.Project+" 下载 x64 安装包。校验通过后会自动重启桌格，保留分组与设置。").Margin(0,12,0,6));
            if(!UI.Dialog("发现桌格 "+version,details,()=>true,owner,450,"下载并更新"))return;
            text.Text="下载中 0%";
            string file=await Task.Run(()=>Updates.Fetch(asset,p=>owner.Dispatcher.BeginInvoke(new Action(()=>text.Text="下载中 "+p+"%"))));
            if(!owner.IsVisible||app.Closing)return;
            if(app.Copies>0)throw new IOException("请等文件操作结束后再更新。");
            using(var read=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(!Updates.Valid(read,asset))throw new InvalidDataException("下载文件已变化，已取消更新。");
                var process=Process.Start(new ProcessStartInfo(file,"/UPDATE /D="+Path.GetDirectoryName(Win.Exe)){
                    UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(file)});
                if(process==null)throw new IOException("无法启动安装程序。");
                process.Dispose();
            }
        }catch(Exception ex){
            if(!owner.IsVisible||app.Closing)return;
            if(!manual){if(!busy)ShowOffer(null);return;}
            string message=ex is WebException?"无法连接 GitHub，请检查网络后重试。":ex.Message;
            if(MessageBox.Show(owner,message+"\n\n是否打开 GitHub 发布页？","桌格更新",MessageBoxButton.YesNo,MessageBoxImage.Information)==MessageBoxResult.Yes)
                UI.Try(()=>Process.Start(new ProcessStartInfo(Updates.Web){UseShellExecute=true}));
        }finally{
            if(manual){
                busy=false;Badge.IsEnabled=VersionButton.IsEnabled=true;
                versionText.Text=Caption;ShowOffer(asset);
            }
        }
    }
}
}
