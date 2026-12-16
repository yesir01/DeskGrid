using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace DeskGrid {
enum LoginMode { Off, Folder, Registry, Immediate }
static partial class Win {
    const string LoginArgs="--login";
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedRunKey=@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    const string RunValueName="DeskGrid";
    const int InteractiveToken=3,LogonTrigger=9,ExecuteAction=0,CreateOrUpdate=6;
    static string LoginSid{get{using(var id=WindowsIdentity.GetCurrent())return id.User.Value;}}
    static string LoginAccount{
        get{
            using(var id=WindowsIdentity.GetCurrent()){
                string name=id.Name;
                return !string.IsNullOrEmpty(name)?name:id.User.Value;
            }
        }
    }
    internal static string LoginName{get{return "DeskGrid-Logon-"+LoginSid;}}
    static string LoginMarker{get{return Path.Combine(Store.Home,"login-initialized.txt");}}
    internal static string StartupLink{
        get{
            string folder=Program.Test?Store.Home:Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if(string.IsNullOrEmpty(folder))throw new IOException("无法定位当前用户的启动目录。");
            return Path.Combine(folder,"DeskGrid.lnk");
        }
    }
    static bool SameExe(string path){
        return !string.IsNullOrEmpty(path)&&string.Equals(path.Trim().Trim('"'),Exe,StringComparison.OrdinalIgnoreCase);
    }
    static string ExtractCommandExe(string command){
        if(string.IsNullOrWhiteSpace(command))return "";
        string text=command.Trim();
        if(text.StartsWith("\"",StringComparison.Ordinal)){
            int end=text.IndexOf('"',1);
            return end>1?text.Substring(1,end-1):"";
        }
        int space=text.IndexOf(' ');
        return space>0?text.Substring(0,space):text;
    }
    static bool ApprovedRunDisabled(){
        try{
            using(var key=Registry.CurrentUser.OpenSubKey(ApprovedRunKey,false)){
                if(key==null)return false;
                var bytes=key.GetValue(RunValueName) as byte[];
                // Odd low bit (e.g. 0x01, 0x03) indicates disabled in Windows Startup settings.
                return bytes!=null&&bytes.Length>=4&&(bytes[0]&1)!=0;
            }
        }catch{return false;}
    }
    internal static bool TestLoginEnabled,TestSchedulerUnavailable=false,TestRegistryUnavailable=false;
    internal static string TestRegistryCommand;
    static string RunCommand{get{return "\""+Exe+"\" "+LoginArgs;}}
    internal static bool RegistryRun(bool? enable){
        if(Program.Test){
            if(TestRegistryUnavailable)throw new IOException("Test registry unavailable");
            if(enable.HasValue)TestRegistryCommand=enable.Value?RunCommand:null;
            return SameExe(ExtractCommandExe(TestRegistryCommand));
        }
        if(!enable.HasValue){
            try{
                if(ApprovedRunDisabled())return false;
                using(var key=Registry.CurrentUser.OpenSubKey(RunKey,false)){
                    if(key==null)return false;
                    string raw=key.GetValue(RunValueName) as string;
                    return SameExe(ExtractCommandExe(raw));
                }
            }catch{return false;}
        }
        using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
            if(key==null)throw new IOException("无法打开当前用户的注册表启动项。");
            if(enable.Value){
                key.SetValue(RunValueName,RunCommand,RegistryValueKind.String);
                return !ApprovedRunDisabled();
            }
            key.DeleteValue(RunValueName,false);
            return false;
        }
    }
    static void LegacyLink(bool enable){
        string path=StartupLink;
        if(!enable){
            if(File.Exists(path))File.Delete(path);
            return;
        }
        object comLink=null;
        try{
            comLink=new ShellLink();
            var link=(IShellLinkW)comLink;
            link.SetPath(Exe);
            link.SetWorkingDirectory(Path.GetDirectoryName(Exe));
            link.SetArguments(LoginArgs);
            link.SetDescription("桌格 · 登录时恢复桌面分组");
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)comLink).Save(path,true);
            if(!File.Exists(path))throw new IOException("无法写入启动快捷方式。");
        }finally{
            if(comLink!=null)Marshal.ReleaseComObject(comLink);
        }
    }

    // Only an interactive, least-privilege task for the signed-in user.
    // No boot service, stored password, or change to Windows-wide startup policy.
    internal static object NewLogonDefinition(dynamic scheduler){
        dynamic def=scheduler.NewTask(0);
        string user=LoginAccount;
        def.RegistrationInfo.Description="桌格 DeskGrid · 当前用户登录时立即恢复桌面分组。可在桌格“外观与操作”中关闭。";
        def.RegistrationInfo.Source="DeskGrid";
        def.Principal.UserId=user;
        def.Principal.LogonType=InteractiveToken;
        def.Principal.RunLevel=0;
        dynamic trigger=def.Triggers.Create(LogonTrigger);
        trigger.UserId=user;trigger.Delay="PT0S";trigger.Enabled=true;
        dynamic action=def.Actions.Create(ExecuteAction);
        action.Path=Exe;action.Arguments=LoginArgs;
        action.WorkingDirectory=Path.GetDirectoryName(Exe);
        dynamic options=def.Settings;
        options.Enabled=true;options.Hidden=false;
        options.DisallowStartIfOnBatteries=false;options.StopIfGoingOnBatteries=false;
        options.RunOnlyIfIdle=false;options.RunOnlyIfNetworkAvailable=false;
        options.ExecutionTimeLimit="PT0S";options.MultipleInstances=2;
        options.Priority=5;
        return def;
    }
    static object FindLoginTask(dynamic folder,out bool matchesCurrent){
        matchesCurrent=false;
        dynamic task;
        try{task=folder.GetTask(LoginName);}
        catch(Exception ex){if(ex.HResult==unchecked((int)0x80070002))return null;throw;}
        try{
            dynamic def=task.Definition;
            matchesCurrent=(string)def.RegistrationInfo.Source=="DeskGrid"&&(int)def.Actions.Count==1&&
                (int)def.Actions.Item(1).Type==ExecuteAction&&SameExe((string)def.Actions.Item(1).Path)&&
                (string)def.Actions.Item(1).Arguments==LoginArgs;
        }catch{matchesCurrent=false;}
        return task;
    }
    // Verification substitutes a private state for task registration. It never
    // adds, updates or removes scheduled tasks from a test instance.
    static bool Scheduled(bool? enable){
        if(Program.Test){
            if(TestSchedulerUnavailable)throw new IOException("Test scheduler unavailable");
            if(enable.HasValue)TestLoginEnabled=enable.Value;
            return TestLoginEnabled;
        }
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        dynamic folder=null;
        try{
            service.Connect();folder=service.GetFolder(@"\");
            bool matchesCurrent;
            dynamic task=FindLoginTask(folder,out matchesCurrent);
            if(!enable.HasValue)return task!=null&&matchesCurrent&&(bool)task.Enabled;
            if(!enable.Value){
                if(task!=null)folder.DeleteTask(LoginName,0);
                return false;
            }
            if(task==null||!matchesCurrent){
                object def=NewLogonDefinition(service);
                folder.RegisterTaskDefinition(LoginName,def,CreateOrUpdate,null,null,InteractiveToken,null);
                task=FindLoginTask(folder,out matchesCurrent);
            }else if(!(bool)task.Enabled)task.Enabled=true;
            if(task==null||!matchesCurrent||!(bool)task.Enabled)throw new IOException("登录任务尚未启用。");
            return true;
        }finally{
            if(folder!=null)Marshal.ReleaseComObject(folder);
            Marshal.ReleaseComObject(service);
        }
    }
    internal static bool ConfirmedLogin(){
        return StartupMode()!=LoginMode.Off;
    }
    public static LoginMode StartupMode(){
        try{if(Scheduled(null))return LoginMode.Immediate;}
        catch(Exception){
            if(Program.Login&&File.Exists(LoginMarker)&&File.ReadAllText(LoginMarker)=="task")return LoginMode.Immediate;
        }
        try{if(RegistryRun(null))return LoginMode.Registry;}catch{}
        return File.Exists(StartupLink)?LoginMode.Folder:LoginMode.Off;
    }
    static void RememberLogin(string mode){
        Directory.CreateDirectory(Store.Home);
        File.WriteAllText(LoginMarker,mode);
    }
    public static void DefaultStartup(){
        if(Program.Login)return;
        if(File.Exists(LoginMarker)){
            string state=File.ReadAllText(LoginMarker).Trim();
            if(state=="off")return;
            // v1.5 used "1" for both choices. Only migrate an enabled link.
            if(state=="1"&&!File.Exists(StartupLink)){RememberLogin("off");return;}
            if(state!="1"&&StartupMode()==LoginMode.Immediate&&RegistryRun(null))return;
        }
        Startup(true);
    }
    public static void Startup(bool enable){
        DirectDesktop=enable;
        if(!enable){
            Exception last=null;
            try{Scheduled(false);}catch(Exception ex){last=ex;}
            try{RegistryRun(false);}catch(Exception ex){last=ex;}
            try{LegacyLink(false);}catch(Exception ex){last=ex;}
            RememberLogin("off");
            if(StartupMode()!=LoginMode.Off&&last!=null)throw last;
            return;
        }
        bool regOk=false,taskOk=false;
        Exception taskErr=null,regErr=null;
        try{regOk=RegistryRun(true);}catch(Exception ex){regErr=ex;if(!Program.Test)Program.Log(ex);}
        try{taskOk=Scheduled(true);}catch(Exception ex){taskErr=ex;if(!Program.Test)Program.Log(ex);}
        if(taskOk||regOk){
            try{LegacyLink(false);}catch{}
            RememberLogin(taskOk?"task":"run");
            return;
        }
        try{
            LegacyLink(true);
            RememberLogin("folder");
        }catch(Exception linkErr){
            if(!Program.Test)Program.Log(linkErr);
            throw taskErr??regErr??linkErr;
        }
    }
}
}
