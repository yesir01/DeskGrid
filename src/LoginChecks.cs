using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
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
        var denied=new IconPreference(path,()=>value,v=>{throw new UnauthorizedAccessException();});
        try{denied.Apply();}catch(UnauthorizedAccessException){}
        Check(denied.Owned&&icons.Restore()&&value==0,"recovery receipt survives an interrupted shell update");
        Check(Win.CanKeep(true,true,true,true)&&!Win.CanKeep(false,true,true,true)&&!Win.CanKeep(true,false,true,true)&&
            !Win.CanKeep(true,true,false,true)&&!Win.CanKeep(true,true,true,false),"logoff keeps icons hidden only with enabled healthy desktop, auto-start and consent");
    }
    static void LoginFrameChecks(Hub h){
        Check(Win.DirectDesktop&&h.DirectEnabled,"direct desktop enabled for healthy startup");
        var raw=LoginFrame.Render(h.Desk);
        Check(raw!=null&&raw.Length>1024,"render only visible group surfaces for login");
        long expected=64;
        foreach(var view in h.Desk.Layer.Children.OfType<GroupView>())
            expected+=16+4L*(int)Math.Round(view.ActualWidth*Win.Scale)*(int)Math.Round(view.ActualHeight*Win.Scale);
        Check(raw.LongLength==expected,"login preview uses one exact-size frame with no spare pixel buffers");
        var encoded=LoginFrame.Encode(raw);
        Check(!encoded.Take(32).SequenceEqual(raw.Take(32))&&LoginFrame.Read(encoded,false)==h.S.Visible.Count(),
            "current-user protected login frame decodes all groups");
        h.S.Private=true;
        Check(LoginFrame.Render(h.Desk)==null,"privacy mode suppresses login preview");
        h.S.Private=false;
        h.S.Groups[0].Private=true;
        Check(!LoginFrame.Eligible(h.Desk),"private group suppresses login preview");
        h.S.Groups[0].Private=false;
        string original=File.ReadAllText(Store.FileName);
        try{
            File.AppendAllText(Store.FileName," ");
            Check(LoginFrame.Read(encoded,false)==0,"layout change rejects stale login frame");
        }finally{File.WriteAllText(Store.FileName,original);}
        encoded[encoded.Length-1]^=1;
        bool rejected=false;
        try{LoginFrame.Read(encoded,false);}catch(System.Security.Cryptography.CryptographicException){rejected=true;}
        Check(rejected,"damaged login frame cannot be displayed");
    }
    static void LoginChecks(){
        if(!Program.Test)throw new InvalidOperationException();
        // Build the real Windows definition in memory only. Registration is tested
        // against the private test state and never touches the user's task folder.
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
                (string)trigger.UserId==(string)def.Principal.UserId&&!string.IsNullOrEmpty((string)trigger.UserId),
                "logon uses the current interactive account without elevation");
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
            Win.TestSchedulerUnavailable=true;
            Win.Startup(true);
            Check(Win.StartupMode()==LoginMode.Folder&&File.Exists(Win.StartupLink),"unavailable scheduler preserves a startup shortcut");
            Win.Startup(false);Check(!File.Exists(Win.StartupLink),"folder fallback can be turned off");
            Win.Startup(true);File.WriteAllText(marker,"1");Win.TestSchedulerUnavailable=false;
            Win.DefaultStartup();
            Check(Win.StartupMode()==LoginMode.Immediate&&!File.Exists(Win.StartupLink),"migrates an enabled shortcut to a single logon task");
            Win.Startup(false);Win.DefaultStartup();
            Check(Win.StartupMode()==LoginMode.Off&&!File.Exists(Win.StartupLink),"disabled logon stays disabled after restart");
        }finally{
            Win.TestSchedulerUnavailable=false;Win.TestLoginEnabled=false;Store.Home=home;
        }
    }
    static void DelayedReadChecks(string data,string pub){
        var delayed=new TaskCompletionSource<Hub.FileScan>();
        var session=new Hub{Roots=new[]{data,pub}};
        try{
            session.Start(delayed.Task);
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
                paused.Start(second.Task);paused.Pause();second.SetResult(result);Drain(220);
                Check(!paused.Running&&!paused.Desk.IsVisible,"late startup scan cannot undo a manual pause");
            }finally{paused.Cleanup();paused.Desk.Close();}
            var problem=new Hub.FileScan();problem.Errors.Add("test scan failure");
            var failed=new Hub{Roots=new[]{data,pub}};
            try{
                failed.Start(Task.FromResult(problem));Drain(120);
                Check(!failed.DirectEnabled&&failed.Status!="","failed startup scan cannot retain hidden icons");
            }finally{failed.Cleanup();failed.Desk.Close();}
        }finally{session.Cleanup();session.Desk.Close();}
    }
}
}
