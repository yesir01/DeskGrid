using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
namespace DeskGrid {
// Only the copy in the selected directory may respond to a setup request.
static class SetupBridge {
    internal static string Channel(string file){
        using(var sha=SHA256.Create()){
            return @"Local\DeskGrid.Setup."+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(file).ToUpperInvariant()))).Replace("-","");
        }
    }
    static bool SignalExists(string name,bool send){
        EventWaitHandle signal;
        if(!EventWaitHandle.TryOpenExisting(name,out signal))return false;
        using(signal){if(send)signal.Set();}
        return true;
    }
    static bool Stop(string target){
        if(!SignalExists(@"Local\DeskGrid.Show.v1",false))return true;
        if(!SignalExists(Channel(target),true))return false;
        for(int i=0;i<100;i++){
            Thread.Sleep(100);
            if(!SignalExists(@"Local\DeskGrid.Show.v1",false))return true;
        }
        return false;
    }
    internal static bool Accepts(string target,Version next){
        if(!File.Exists(target))return !Directory.Exists(target);
        if((File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0)return false;
        var info=FileVersionInfo.GetVersionInfo(target);
        return info.FileDescription=="桌格 DeskGrid"&&info.OriginalFilename=="DeskGrid.exe"&&new Version(info.FileVersion)<=next;
    }
    internal static int Install(string directory){
        try{
            if(!Path.IsPathRooted(directory)||directory.StartsWith(@"\\"))return 2;
            string dir=Path.GetFullPath(directory).TrimEnd('\\');
            var target=Path.Combine(dir,"DeskGrid.exe");
            if(dir.Length<=3||string.Equals(Win.Exe,target,StringComparison.OrdinalIgnoreCase)||
                !Accepts(target,typeof(Program).Assembly.GetName().Version))return 2;
            Directory.CreateDirectory(dir);
            string stage=Path.Combine(dir,"DeskGrid-"+Guid.NewGuid().ToString("N")+".tmp");
            try{
                File.Copy(Win.Exe,stage,false);
                if(!Stop(target))return 3;
                for(int retry=0;;retry++){
                    try{
                        if(File.Exists(target)){
                            if(!Accepts(target,typeof(Program).Assembly.GetName().Version))return 2;
                            File.Replace(stage,target,null,true);
                        }else File.Move(stage,target);
                        break;
                    }catch(IOException){if(retry>45)throw;Thread.Sleep(100);}
                    catch(UnauthorizedAccessException){if(retry>45)throw;Thread.Sleep(100);}
                }
            }finally{if(File.Exists(stage))File.Delete(stage);}
            Store.CleanLegacySnapshots();
            try{
                var init=Process.Start(new ProcessStartInfo(target,"--init-startup"){UseShellExecute=false,CreateNoWindow=true});
                if(init!=null)using(init)init.WaitForExit(5000);
            }catch(Exception ex){Program.Log(ex);}
            return 0;
        }catch(Exception ex){Program.Log(ex);return 4;}
    }
    internal static int Remove(){
        try{
            if(!Stop(Win.Exe))return 3;
            if(Directory.Exists(Store.Home)){
                Win.RecoverMarkers();LoginFrame.Forget();
                Win.UnregisterStartup();
            }
            return 0;
        }catch(Exception ex){Program.Log(ex);return 4;}
    }
}
static partial class Win {
    internal static void UnregisterStartup(){
        bool restore=ConfirmedLogin();
        Startup(false);
        if(restore&&File.Exists(LoginMarker))File.Delete(LoginMarker);
    }
}
}
