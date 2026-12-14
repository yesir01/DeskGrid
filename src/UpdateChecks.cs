using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Web.Script.Serialization;
namespace DeskGrid {
static partial class Verification {
    static void UpdateChecks(Center center){
        Check(Descend<Button>(center).Any(b=>b.Name=="CheckUpdates"&&b.IsVisible),"GitHub update button visible in sidebar");
        const string name="DeskGrid-Setup-2.10.0-x64.exe";
        var asset=new Updates.Asset{name=name,size=3,browser_download_url=Updates.Web+"/download/v2.10.0/"+name,
            digest="sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"};
        string json=new JavaScriptSerializer().Serialize(new Updates.Release{tag_name="v2.10.0",assets=new[]{asset}});
        var installed=new Version("2.9.0");string v;
        Check(Updates.Parse(json,installed,out v).name==name&&v=="2.10.0","GitHub numeric release comparison");
        Check(Updates.Parse(json,new Version("2.10.0"),out v)==null&&Updates.Parse(json,new Version("3.0.0"),out v)==null,"skip current version and downgrade");
        foreach(string bad in new[]{json.Replace("sha256:","md5:"),json.Replace("github.com","example.com"),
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
