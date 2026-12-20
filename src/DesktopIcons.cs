using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DeskGrid {
// Own only a setting we actually changed. The receipt must outlive a logoff
// and an Explorer restart. A user who already hides icons has no receipt.
sealed class IconPreference {
    readonly string receipt;
    readonly Func<int?> read;
    readonly Action<int?> write;
    internal IconPreference(string path,Func<int?> get,Action<int?> set){
        receipt=path;read=get;write=set;
    }
    internal bool Owned{get{return File.Exists(receipt);}}
    internal bool Apply(){
        int? before=read();
        if(before==1)return Owned;
        if(before.HasValue&&before.Value!=0)throw new InvalidDataException("无法识别桌面图标偏好。");
        if(!Owned){
            using(var file=new FileStream(receipt,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                file.WriteByte((byte)(before.HasValue?'0':'-'));file.Flush(true);
            }
        }
        write(1);
        if(read()!=1)throw new IOException("无法保存登录图标设置。");
        return true;
    }
    internal bool Restore(Action verify=null){
        if(!Owned)return false;
        string saved=File.ReadAllText(receipt);
        if(saved!="0"&&saved!="-")throw new InvalidDataException("无法读取原图标偏好。");
        int? before=saved=="0"?(int?)0:null;
        if(read()!=before)write(before);
        if(read()!=before)throw new IOException("原图标偏好尚未恢复。");
        if(verify!=null){
            verify();
            if(read()!=before)write(before);
            if(read()!=before)throw new IOException("资源管理器尚未恢复原图标设置。");
        }
        File.Delete(receipt);
        return true;
    }
}

static partial class Win {
    const string Advanced=@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    const int HideIconsMask=0x4000,HideIconsField=1<<12,ShuttingDown=0x2000;
    [StructLayout(LayoutKind.Sequential,Size=32)]struct ShellState{public int Flags;}
    [DllImport("shell32.dll",ExactSpelling=true)]static extern void SHGetSetSettings(ref ShellState state,int mask,bool set);
    [DllImport("user32.dll")]internal static extern int GetSystemMetrics(int which);
    static int? ReadIcons(){
        if(Program.Test)throw new InvalidOperationException();
        using(var key=Registry.CurrentUser.OpenSubKey(Advanced)){
            if(key==null)throw new IOException("无法读取 Windows 桌面设置。");
            object value=key.GetValue("HideIcons");
            if(value==null)return null;
            if(!(value is int))throw new InvalidDataException("图标设置类型未知。");
            return (int)value;
        }
    }
    static void SetIcons(int? value){
        if(Program.Test)throw new InvalidOperationException();
        // Tell the shell about just SSF_HIDEICONS. Verify the durable value as
        // well, including the case where no explicit preference existed.
        var state=new ShellState{Flags=value==1?HideIconsField:0};
        SHGetSetSettings(ref state,HideIconsMask,true);
        if(ReadIcons()==value)return;
        using(var key=Registry.CurrentUser.OpenSubKey(Advanced,true)){
            if(key==null)throw new IOException("无法写入 Windows 桌面设置。");
            if(!value.HasValue)key.DeleteValue("HideIcons",false);
            else key.SetValue("HideIcons",value.Value,RegistryValueKind.DWord);
        }
    }
    internal static string Receipt{get{return Path.Combine(Store.Home,"native-icons.before");}}
    static IconPreference Preference{get{return new IconPreference(Receipt,ReadIcons,SetIcons);}}
    // This is a preference of the local Windows account, never a setting
    // inherited from another user's imported layout.
    static string OptOut{get{return Path.Combine(Store.Home,"native-at-logon.txt");}}
    internal static bool DirectDesktop{
        get{return !File.Exists(OptOut);}
        set{if(value)File.Delete(OptOut);else File.WriteAllText(OptOut,"1");}
    }
    internal static bool CanKeep(bool enabled,bool auto,bool hide,bool healthy){
        return enabled&&auto&&hide&&healthy;
    }
    static bool leaving;
    static IntPtr hidden;
    static Process guard;
    internal static bool ManagingIcons{get{return hidden!=IntPtr.Zero;}}
    internal static bool Persisting{get{return File.Exists(Receipt);}}
    static string Marker(int id){return Path.Combine(Store.Home,"icons-"+id+".txt");}
    static int CurrentPid{get{using(var p=Process.GetCurrentProcess())return p.Id;}}
    static void Arm(IntPtr list){
        int id=CurrentPid;
        if(guard==null||guard.HasExited){
            if(guard!=null)guard.Dispose();
            guard=Process.Start(new ProcessStartInfo(Exe,"--restore-on-exit "+id){UseShellExecute=false,CreateNoWindow=true});
            if(guard==null)throw new IOException("无法启动图标恢复进程。");
        }
        if(hidden!=list||!File.Exists(Marker(id)))File.WriteAllText(Marker(id),list.ToInt64().ToString());
        hidden=list;
    }
    internal static void PrepareRecovery(){
        if(!Program.Test&&Persisting)try{Arm(IconList());}catch(Exception ex){Program.Log(ex);}
    }
    public static void ClearMarker(){if(!Program.Test)File.Delete(Marker(CurrentPid));}
    internal static void EndSession(bool keep){
        if(Program.Test||!keep||!Persisting)return;
        leaving=true;
        try{ClearMarker();}catch(Exception ex){Program.Log(ex);}
    }
    static void ShowOriginal(IntPtr previous,bool owned){
        // Explorer applies visibility asynchronously. Keep the recovery
        // receipt until the current desktop list is actually visible.
        for(int i=0;i<10;i++){
            IntPtr list=IconList();
            if(!owned&&list!=previous)return;
            if(list!=IntPtr.Zero){
                if(IsWindowVisible(list)){
                    System.Threading.Thread.Sleep(60);
                    if(IconList()==list&&IsWindowVisible(list))return;
                }else ShowWindowAsync(list,8);
            }
            System.Threading.Thread.Sleep(50);
        }
        throw new IOException("未能确认 Windows 桌面图标已显示，保留恢复记录。");
    }
    internal static void RestoreRequested(){
        if(Program.Test)return;
        if(!Preference.Restore(()=>ShowOriginal(IntPtr.Zero,true))){
            SetIcons(0);
            ShowOriginal(IntPtr.Zero,true);
        }
    }
    internal static bool IconsHidden(){
        if(Program.Test)return true;
        IntPtr list=IconList();
        return list!=IntPtr.Zero&&!IsWindowVisible(list);
    }
    public static void NativeIcons(bool hide,bool durable=false){
        if(Program.Test||leaving)return;
        try{
            var preference=Preference;
            if(!hide){
                bool restored=preference.Restore(()=>ShowOriginal(hidden,true));
                if(!restored&&hidden!=IntPtr.Zero)ShowOriginal(hidden,false);
                hidden=IntPtr.Zero;ClearMarker();return;
            }
            IntPtr list=IconList();
            if(!durable&&preference.Owned)preference.Restore();
            if(list==IntPtr.Zero)return;
            bool visible=IsWindowVisible(list);
            if(!visible&&hidden!=list&&!preference.Owned&&ReadIcons()==1)return;
            Arm(list);
            if(durable){
                try{preference.Apply();}
                catch(Exception ex){Program.Log(ex);preference.Restore();}
            }
            if(visible||IsWindowVisible(list))ShowWindowAsync(list,0);
        }catch(Exception ex){Program.Log(ex);}
    }
    static void Recover(string path,bool restore){
        long value;
        IntPtr previous=File.Exists(path)&&long.TryParse(File.ReadAllText(path),out value)?new IntPtr(value):IntPtr.Zero;
        bool owned=restore&&Preference.Restore(()=>ShowOriginal(previous,true));
        if(!owned&&previous!=IntPtr.Zero)ShowOriginal(previous,false);
        File.Delete(path);
    }
    public static void RecoverMarkers(){
        if(Program.Test||!Directory.Exists(Store.Home))return;
        try{
            Preference.Restore(()=>ShowOriginal(IntPtr.Zero,true));
            foreach(string path in Directory.GetFiles(Store.Home,"icons-*.txt")){
                int pid;
                if(int.TryParse(Path.GetFileNameWithoutExtension(path).Substring(6),out pid))Recover(path,false);
            }
        }catch(Exception ex){Program.Log(ex);}
    }
    public static void Guard(int id){
        try{
            string marker=Marker(id);
            using(Process p=Process.GetProcessById(id)){
                if(!string.Equals(p.MainModule.FileName,Exe,StringComparison.OrdinalIgnoreCase)||id==CurrentPid)return;
                p.WaitForExit();
            }
            if(!File.Exists(marker)||GetSystemMetrics(ShuttingDown)!=0)return;
            System.Threading.EventWaitHandle main;
            if(System.Threading.EventWaitHandle.TryOpenExisting(@"Local\DeskGrid.Show.v1",out main)){
                main.Dispose();return;
            }
            Recover(marker,true);
        }catch(Exception ex){Program.Log(ex);}
    }
}
}
