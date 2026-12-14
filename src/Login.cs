using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace DeskGrid {
enum LoginMode { Off, Folder, Immediate }
static partial class Win {
    const string LoginArgs="--login";
    const int InteractiveToken=3,LogonTrigger=9,ExecuteAction=0;
    static string LoginSid{get{using(var id=WindowsIdentity.GetCurrent())return id.User.Value;}}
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
        return string.Equals(path,Exe,StringComparison.OrdinalIgnoreCase);
    }
    static void LegacyLink(bool enable){
        string path=StartupLink;
        if(!enable&&!File.Exists(path))return;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link=null;
        try{
            link=shell.CreateShortcut(path);
            if(File.Exists(path)&&(!SameExe((string)link.TargetPath)||
               (!string.IsNullOrEmpty((string)link.Arguments)&&(string)link.Arguments!=LoginArgs)))
                throw new IOException("启动目录中已有其他同名快捷方式。桌格已保留它。");
            if(enable){
                if(File.Exists(path))return;
                link.TargetPath=Exe;link.WorkingDirectory=Path.GetDirectoryName(Exe);
                link.Arguments=LoginArgs;link.Description="桌格 · 登录时恢复桌面分组";link.Save();
                if(!File.Exists(path))throw new IOException("无法写入启动快捷方式。");
            }else File.Delete(path);
        }finally{
            if(link!=null)Marshal.ReleaseComObject(link);
            Marshal.ReleaseComObject(shell);
        }
    }

    // Only an interactive, least-privilege task for the signed-in user.
    // No boot service, stored password, or change to Windows-wide startup policy.
    internal static object NewLogonDefinition(dynamic scheduler){
        dynamic def=scheduler.NewTask(0);
        string sid=LoginSid;
        def.RegistrationInfo.Description="桌格 DeskGrid · 当前用户登录时立即恢复桌面分组。可在桌格“外观与操作”中关闭。";
        def.RegistrationInfo.Source="DeskGrid";
        def.Principal.UserId=sid;
        def.Principal.LogonType=InteractiveToken;
        def.Principal.RunLevel=0;
        dynamic trigger=def.Triggers.Create(LogonTrigger);
        trigger.UserId=sid;trigger.Delay="PT0S";trigger.Enabled=true;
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
    static object FindLoginTask(dynamic folder){
        dynamic task;
        try{task=folder.GetTask(LoginName);}
        catch(Exception ex){if(ex.HResult==unchecked((int)0x80070002))return null;throw;}
        dynamic def=task.Definition;
        if((string)def.RegistrationInfo.Source!="DeskGrid"||(int)def.Actions.Count!=1||
           (int)def.Actions.Item(1).Type!=ExecuteAction||!SameExe((string)def.Actions.Item(1).Path)||
           (string)def.Actions.Item(1).Arguments!=LoginArgs)
            throw new IOException("已有同名任务指向其他程序或目录，未修改该任务。");
        return task;
    }
    // Verification substitutes a private state for task registration. It never
    // adds, updates or removes scheduled tasks from a test instance.
    internal static bool TestLoginEnabled,TestSchedulerUnavailable=false;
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
            dynamic task=FindLoginTask(folder);
            if(!enable.HasValue)return task!=null&&(bool)task.Enabled;
            if(!enable.Value){
                if(task!=null)folder.DeleteTask(LoginName,0);
                return false;
            }
            if(task==null){
                object def=NewLogonDefinition(service);
                folder.RegisterTaskDefinition(LoginName,def,2,LoginSid,null,InteractiveToken,null);
                task=FindLoginTask(folder);
            }else if(!(bool)task.Enabled)task.Enabled=true;
            if(task==null||!(bool)task.Enabled)throw new IOException("登录任务尚未启用。");
            return true;
        }finally{
            if(folder!=null)Marshal.ReleaseComObject(folder);
            Marshal.ReleaseComObject(service);
        }
    }
    internal static bool ConfirmedLogin(){
        try{if(Scheduled(null))return true;}
        catch(Exception){if(Program.Login&&File.Exists(LoginMarker)&&File.ReadAllText(LoginMarker)=="task")return true;}
        return File.Exists(StartupLink);
    }
    public static LoginMode StartupMode(){
        try{if(Scheduled(null))return LoginMode.Immediate;}
        catch(Exception){
            if(File.Exists(LoginMarker)&&File.ReadAllText(LoginMarker)=="task")return LoginMode.Immediate;
        }
        return File.Exists(StartupLink)?LoginMode.Folder:LoginMode.Off;
    }
    static void RememberLogin(string mode){File.WriteAllText(LoginMarker,mode);}
    public static void DefaultStartup(){
        if(Program.Login)return;
        if(File.Exists(LoginMarker)){
            // v1.5 used "1" for both choices. Only migrate an enabled link.
            if(File.ReadAllText(LoginMarker)!="1")return;
            if(!File.Exists(StartupLink)){RememberLogin("off");return;}
        }
        Startup(true);
    }
    public static void Startup(bool enable){
        if(!enable){
            try{Scheduled(false);}
            catch(Exception){
                if(!File.Exists(LoginMarker)||File.ReadAllText(LoginMarker)!="folder")throw;
            }
            LegacyLink(false);RememberLogin("off");return;
        }
        try{Scheduled(true);}
        catch(Exception ex){
            if(!Program.Test)Program.Log(ex);
            LegacyLink(true);RememberLogin("folder");return;
        }
        // Do not remove the old shortcut until the new task has been read back.
        LegacyLink(false);
        RememberLogin("task");
    }
}
}
