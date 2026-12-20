using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Controls;

namespace DeskGrid {
static partial class Verification {
    static void IconPreferenceChecks(){
        if(!Program.Test)throw new InvalidOperationException();
        string path=Win.Receipt;
        int? value=0;int writes=0;
        Action<int?> set=v=>{value=v;writes++;};
        var icons=new IconPreference(path,()=>value,set);
        Check(icons.Apply()&&value==1&&File.ReadAllText(path)=="0","native icons preference saved before hiding");
        icons=new IconPreference(path,()=>value,set);
        Check(icons.Apply()&&writes==1,"native icons stay hidden on next login without overwriting the original");
        Check(icons.Restore()&&value==0&&!icons.Owned,"pause restores original visible icons");
        value=null;
        Check(icons.Apply()&&icons.Restore()&&value==null,"originally absent preference restored exactly");
        value=1;writes=0;
        Check(!icons.Apply()&&!icons.Restore()&&value==1&&writes==0&&!icons.Owned,"pre-existing user choice to hide icons is preserved");
        value=0;
        value=0;icons.Apply();
        bool failed=false;
        try{icons.Restore(delegate{throw new IOException("Explorer unavailable");});}catch(IOException){failed=true;}
        Check(failed&&icons.Owned,"retain recovery receipt until Explorer confirms visibility");
        Check(icons.Restore(delegate{value=1;})&&value==0&&!icons.Owned,"recheck preference after Explorer updates");
        var denied=new IconPreference(path,()=>value,v=>{throw new UnauthorizedAccessException();});
        try{denied.Apply();}catch(UnauthorizedAccessException){}
        Check(denied.Owned&&icons.Restore()&&value==0,"recovery receipt survives an interrupted shell update");
        Check(Win.CanKeep(true,true,true,true)&&!Win.CanKeep(false,true,true,true)&&!Win.CanKeep(true,false,true,true)&&
            !Win.CanKeep(true,true,false,true)&&!Win.CanKeep(true,true,true,false),"logoff keeps icons hidden only with enabled healthy desktop, auto-start and consent");
    }
    static void LoginChecks(){
        if(!Program.Test)throw new InvalidOperationException();
        // Build the real Windows definition in memory only. Registration is tested
        // against the private test state and never touches the user's task folder or registry.
        string expectedAccount;
        using(var id=WindowsIdentity.GetCurrent())expectedAccount=!string.IsNullOrEmpty(id.Name)?id.Name:id.User.Value;
        dynamic scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        try{
            scheduler.Connect();
            dynamic def=Win.NewLogonDefinition(scheduler);
            dynamic trigger=def.Triggers.Item(1);
            dynamic action=def.Actions.Item(1);
            string delay=(string)trigger.Delay;
            Check((int)def.Triggers.Count==1&&(int)trigger.Type==9&&(bool)trigger.Enabled&&
                (string.IsNullOrEmpty(delay)||delay=="PT0S"),"logon definition has one user logon trigger and no delay");
            Check((int)def.Principal.LogonType==3&&(int)def.Principal.RunLevel==0&&
                (string)trigger.UserId==expectedAccount&&(string)def.Principal.UserId==expectedAccount,
                "logon uses the current interactive account name without elevation");
            Check((int)def.Actions.Count==1&&(int)action.Type==0&&(string)action.Path==Win.Exe&&
                (string)action.Arguments=="--login"&&(string)action.WorkingDirectory==Path.GetDirectoryName(Win.Exe),
                "logon starts DeskGrid directly with no scripts");
            Check(!(bool)def.Settings.Hidden&&!(bool)def.Settings.DisallowStartIfOnBatteries&&
                !(bool)def.Settings.StopIfGoingOnBatteries&&(int)def.Settings.MultipleInstances==2&&
                (string)def.Settings.ExecutionTimeLimit=="PT0S","logon definition permits laptops and long sessions and ignores duplicate starts");
        }finally{Marshal.ReleaseComObject(scheduler);}
        Check(!Program.SignalSettings(true)&&Program.SignalSettings(false),"duplicate logon does not open settings, manual launch still does");
        string home=Store.Home;
        Store.Home=Path.Combine(home,"login-migration");
        try{
            Directory.CreateDirectory(Store.Home);
            IconPreferenceChecks();
            string marker=Path.Combine(Store.Home,"login-initialized.txt");
            File.WriteAllText(marker,"1");Win.DefaultStartup();
            Check(Win.StartupMode()==LoginMode.Off,"preserves disabled 1.5 startup without creating a new task");
            // 1) Task scheduler blocked (e.g. 360 / EDR): falls back cleanly to HKCU\...\Run registry!
            Win.TestSchedulerUnavailable=true;
            Win.TestRegistryUnavailable=false;
            Win.Startup(true);
            Check(Win.StartupMode()==LoginMode.Registry&&Win.RegistryRun(null)&&!File.Exists(Win.StartupLink)&&Win.DirectDesktop,
                "unavailable scheduler falls back to HKCU Run registry without needing Startup shortcut");
            // 2) Both scheduler and registry blocked: falls back to native IShellLinkW Startup shortcut!
            Win.TestRegistryUnavailable=true;
            Win.Startup(true);
            Check(Win.StartupMode()==LoginMode.Folder&&File.Exists(Win.StartupLink),"unavailable scheduler and registry falls back to native IShellLinkW shortcut");
            Win.Startup(false);
            Check(!File.Exists(Win.StartupLink)&&!Win.DirectDesktop,"folder fallback and direct desktop turn off together");
            // 3) Upgrade from fallback to dual-channel (Task + Registry Run) when available again!
            Win.Startup(true);
            Win.TestSchedulerUnavailable=false;Win.TestRegistryUnavailable=false;
            Win.DefaultStartup();
            Check(Win.StartupMode()==LoginMode.Immediate&&Win.RegistryRun(null)&&!File.Exists(Win.StartupLink),
                "DefaultStartup upgrades fallback to dual-channel task + registry Run and cleans old shortcut");
            Win.Startup(false);Win.DefaultStartup();
            Check(Win.StartupMode()==LoginMode.Off&&!Win.RegistryRun(null)&&!File.Exists(Win.StartupLink),
                "disabled logon stays disabled across all three channels after restart");
        }finally{
            Win.TestSchedulerUnavailable=false;Win.TestRegistryUnavailable=false;
            Win.TestLoginEnabled=false;Win.TestRegistryCommand=null;Win.DirectDesktop=true;
            Store.Home=home;
        }
    }
    static void DelayedReadChecks(string data,string pub){
        var delayed=new TaskCompletionSource<Hub.FileScan>();
        var session=new Hub{Roots=new[]{data,pub}};
        try{
            bool ready=false;
            session.TestIconsHidden=()=>ready;
            session.Start(delayed.Task);
            Drain(90);
            Check(session.WaitingForIcons&&!session.Desk.IsVisible,"board waits for Explorer to confirm hidden icons");
            ready=true;
            Drain(120);
            Check(session.Running&&session.ReadingInitial&&session.Desk.IsVisible&&
                session.Desk.Layer.Children.OfType<GroupView>().Count()==5,
                "saved layout displays while the first file scan is still pending");
            var result=new Hub.FileScan();
            result.Files.AddRange(Entry.Read(data,true));
            result.Files.AddRange(Entry.Read(pub,true));
            delayed.SetResult(result);Drain(240);
            Check(!session.ReadingInitial&&session.Files.Count==61&&session.Bins.Values.Sum(items=>items.Count)==61&&session.Desk.IsVisible,
                "initial files populate the visible layout without a restart");
            session.Pause();
            var second=new TaskCompletionSource<Hub.FileScan>();
            var paused=new Hub{Roots=new[]{data,pub}};
            try{
                paused.TestIconsHidden=()=>false;paused.Start(second.Task);paused.Pause();paused.TestIconsHidden=()=>true;second.SetResult(result);Drain(220);
                Check(!paused.Running&&!paused.Desk.IsVisible,"late startup scan cannot undo a manual pause");
            }finally{paused.Cleanup();paused.Desk.Close();}
            var problem=new Hub.FileScan();problem.Errors.Add("test scan failure");
            var failed=new Hub{Roots=new[]{data,pub}};
            try{
                failed.Start(Task.FromResult(problem));Drain(120);
                Check(!failed.DirectEnabled&&!failed.Desk.IsVisible&&failed.Status!="","failed startup scan cannot retain hidden icons");
                failed.Enable();Drain(450);
                Check(failed.Running&&failed.Desk.IsVisible&&failed.Status=="","manual resume retries failed scan and recovers");
            }finally{failed.Cleanup();failed.Desk.Close();}
        }finally{session.Cleanup();session.Desk.Close();}
    }
}
}
