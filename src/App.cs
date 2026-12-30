using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Microsoft.Win32;
using System.Reflection;
[assembly:AssemblyTitle("桌格 DeskGrid")]
[assembly:AssemblyDescription("Windows 桌面分区与文件夹入口")]
[assembly:AssemblyVersion(DeskGrid.Program.ReleaseVersion+".0")]
[assembly:AssemblyFileVersion(DeskGrid.Program.ReleaseVersion)]
[assembly:AssemblyInformationalVersion(DeskGrid.Program.ReleaseVersion)]
namespace DeskGrid {
static class Program {
    internal const string ReleaseVersion="2.5.4";
    internal static bool Test,Login,SoftwareOnly;
    internal static bool SignalSettings(bool login){return !login;}
    [STAThread] static int Main(string[] args){
        if(args.Length==2&&args[0]=="--install-product")return SetupBridge.Install(args[1]);
        if(args.Length==1&&args[0]=="--unregister-product")return SetupBridge.Remove();
        if(args.Length==1&&args[0]=="--init-startup"){
            try{Directory.CreateDirectory(Store.Home);Win.DefaultStartup();}catch(Exception ex){Log(ex);}
            return 0;
        }
        int pid;
        if(args.Length==2&&args[0]=="--restore-on-exit"&&int.TryParse(args[1],out pid)){Win.Guard(pid);return 0;}
        if(args.Length==1&&args[0]=="--pause"){
            EventWaitHandle ev;
            if(EventWaitHandle.TryOpenExisting(@"Local\DeskGrid.Pause.v1",out ev)){using(ev)ev.Set();}
            else Win.RecoverMarkers();
            return 0;
        }
        Test=args.Length==1&&args[0]=="--verify";
#if VERIFY
        if(!Test)return 2;
#else
        if(Test)return 2;
#endif
        Login=args.Length==1&&args[0]=="--login";
        if(Test)Store.Home=Path.Combine(Path.GetDirectoryName(Win.Exe),"checks","run-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Hub h=null;bool owner=false;
        try{
            Directory.CreateDirectory(Store.Home);
            bool first;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\DeskGrid."+(Test?Guid.NewGuid().ToString():"Show.v1"),out first)){
                if(!first){if(SignalSettings(Login))signal.Set();return 0;}
                SoftwareOnly=File.Exists(Path.Combine(Store.Home,"software.txt"));
                // On tier 2, let WPF composite overlapping panes on the GPU.
                if(SoftwareOnly||((System.Windows.Media.RenderCapability.Tier>>16)<2&&!File.Exists(Path.Combine(Store.Home,"hardware.txt"))))
                    System.Windows.Media.RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
                try{StartJournal();}catch{} // Diagnostics are optional even during startup.
                if(!Test){
                    owner=true;
                    PrepareStartup();
                    Win.PrepareRecovery();
                }
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
#if VERIFY
                if(Test){UI.Theme();return Verification.Run(app);}
#endif
                h=new Hub();
                UI.Theme();
                Journal.Snapshot=h.DiagnosticState;
                Journal.IsSessionQuiet=()=>h!=null&&h.SessionLocked;
                app.SessionEnding+=delegate(object o,SessionEndingCancelEventArgs e){Journal.Info("App","系统会话结束："+e.ReasonSessionEnding);h.EndSession();};
                app.Exit+=delegate(object o,ExitEventArgs e){h.Cleanup();Journal.Stop("程序退出，代码 "+e.ApplicationExitCode);};
                using(var guard=new RenderGuard(h)){
                    bool renderFailed=false;
                    app.DispatcherUnhandledException+=delegate(object obj,DispatcherUnhandledExceptionEventArgs e){
                        Log(e.Exception);e.Handled=true;
                        var com=e.Exception as System.Runtime.InteropServices.COMException;
                        bool lowMem=e.Exception is OutOfMemoryException||
                            (com!=null&&(com.ErrorCode==unchecked((int)0x88980003)||com.ErrorCode==unchecked((int)0x8007000E)));
                        if(lowMem)guard.NoteException(e.Exception);
                        if(lowMem&&renderFailed&&!h.Running)return;
                        if(lowMem&&h!=null&&!h.Closing&&!SoftwareOnly){
                            try{if(guard.Fallback())return;}catch(Exception recEx){Log(recEx);}
                        }
                        if(lowMem)renderFailed=true;
                        Journal.Error("App","未处理的界面异常，桌面分区已暂停");
                        if(h!=null)h.Running=false;
                        Win.NativeIcons(false);
                        if(h!=null&&h.Desk!=null)h.Desk.Hide();
                        UI.Error("操作未完成，已暂停并尝试还原桌面图标。\n"+e.Exception.Message);
                    };
                    h.Signal=signal;h.Start();
                    return app.Run();
                }
            }
        }catch(Exception ex){
            Log(ex);if(owner){LoginFrame.Close();Win.NativeIcons(false);}if(!Test)UI.Error("启动失败\n"+ex.Message);return 1;
        }finally{
            if(owner){LoginFrame.Close();Win.NativeIcons(false);}
            Journal.Stop(Test?"验证结束":"主程序结束");
        }
    }
    static void PrepareStartup(){
        // The CLR records a list of methods, not desktop content. On later
        // launches it can prepare that code concurrently with startup.
        try{
            System.Runtime.ProfileOptimization.SetProfileRoot(Store.Home);
            System.Runtime.ProfileOptimization.StartProfile("DeskGrid-startup.profile");
        }catch(Exception){ /* A read-only profile must not prevent startup. */ }
    }
    public static void Log(Exception ex){
        try{File.AppendAllText(Path.Combine(Store.Home,"error.log"),DateTime.Now+" "+ex+Environment.NewLine,Encoding.UTF8);}catch{}
        Journal.Error("Exception",ex);
    }
    static void StartJournal(){
        Journal.Start(System.Windows.Threading.Dispatcher.CurrentDispatcher,!Test);
        AppDomain.CurrentDomain.UnhandledException+=delegate(object o,UnhandledExceptionEventArgs e){
            try{Journal.Fatal("Crash",(e.IsTerminating?"进程即将终止：":"未处理异常：")+Journal.DescribeException(e.ExceptionObject));}catch{}
        };
        TaskScheduler.UnobservedTaskException+=delegate(object o,UnobservedTaskExceptionEventArgs e){
            try{Journal.Warn("Task","未观察的后台任务异常："+Journal.DescribeException(e.Exception.GetBaseException()));}catch{}
        };
        try{
            using(var p=Process.GetCurrentProcess())
                Journal.Info("App","桌格 DeskGrid "+ReleaseVersion+" 启动  PID "+p.Id+"  参数 ["+string.Join(" ",Environment.GetCommandLineArgs().Skip(1))+"]  "+
                    Environment.OSVersion.VersionString+"  CLR "+Environment.Version+"  64位="+Environment.Is64BitProcess+"  数据目录 "+Store.Home);
            Journal.Info("Display","DPI 缩放 "+Win.Scale+"  渲染级别 Tier "+(System.Windows.Media.RenderCapability.Tier>>16)+
                "  渲染模式 "+System.Windows.Media.RenderOptions.ProcessRenderMode+"  屏幕 "+
                string.Join("; ",Forms.Screen.AllScreens.Select(s=>s.DeviceName+(s.Primary?"*":"")+" "+s.Bounds.Width+"x"+s.Bounds.Height+"@"+s.Bounds.X+","+s.Bounds.Y+" 工作区 "+s.WorkingArea.Width+"x"+s.WorkingArea.Height)));
        }catch(Exception ex){Journal.Warn("App","启动信息读取失败："+ex.Message);}
        if(!Test)Task.Run(delegate{
            try{
                const string adapters=@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
                using(var root=Registry.LocalMachine.OpenSubKey(adapters))
                    if(root!=null)foreach(string name in root.GetSubKeyNames()){
                        if(name.Length!=4||!name.All(char.IsDigit))continue;
                        try{
                            using(var key=root.OpenSubKey(name)){
                                var desc=key==null?null:key.GetValue("DriverDesc") as string;
                                if(!string.IsNullOrEmpty(desc))Journal.Info("Display","显卡 "+desc+"  驱动 "+key.GetValue("DriverVersion"));
                            }
                        }catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}
                    }
            }catch(Exception ex){Journal.Warn("Display","显卡信息读取失败："+ex.Message);}
        });
    }
}
partial class Hub {
    public State S;
    public Board Desk;
    public Center Settings;
    internal readonly ReleaseCheck Releases=new ReleaseCheck();
    public IconBank Icons=new IconBank();
    public EventWaitHandle Signal,PauseSignal,SetupSignal;
    public bool Running;
    public volatile bool Closing,SessionLocked;
    bool displayOff,allTargetsWatched;
    int lockedTicks,interactiveChecks;
    internal bool ReadingInitial;
    int watchQueued;
    DateTime retryUntil;
    public string Status="",Conflicts="";
    public int Missing,Copies;
    public Dictionary<string,List<Entry>> Bins=new Dictionary<string,List<Entry>>();
    public List<Entry> Files=new List<Entry>();
    public string[] Roots={Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)};
    public List<FileSystemWatcher> Watches=new List<FileSystemWatcher>();
    Forms.NotifyIcon tray;
    DispatcherTimer save,refresh,tick,idleTrim;
    HwndSource messages;
    static readonly Guid ConsoleDisplay=new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
    static readonly Guid SessionDisplay=new Guid("02731015-4510-4526-99e6-e5a17ebd1aea");
    IntPtr consoleNotification,sessionNotification;
    bool busy,rerun,autoKnown,autoEnabled,scanFailed;
    internal bool DirectEnabled{get{return Win.CanKeep(Win.DirectDesktop,autoEnabled,true,Running&&Status=="");}}
    public void UpdateLogin(){
        autoEnabled=Win.ConfirmedLogin();
        autoKnown=true;
        SyncNativeIcons();
        if(!Program.Test)LoginFrame.Forget();
    }
    public void EndSession(){
        if(!Program.Test){
            // Save the final layout before logoff or shutdown.
            if(save.IsEnabled)Flush();
            Win.EndSession(!autoKnown?Running&&!WaitingForIcons:DirectEnabled);
        }
        Cleanup();
    }
    bool trimRequested;
    int trimming;
    internal void ScheduleIdleTrim(bool trimWorkingSet){
        if(Program.Test||Closing)return;
        trimRequested|=trimWorkingSet;
        if(idleTrim==null)idleTrim=UI.Timer(1800,TrimIdle);
        idleTrim.Again();
    }
    internal bool CanTrim(){
        if(Closing||ReadingInitial||Copies!=0||UI.OpenMenuCount!=0||System.Windows.Input.Mouse.Captured!=null)return false;
        foreach(Window window in Application.Current.Windows)
            if(window!=Desk&&window.IsVisible)return false;
        return Desk==null||(!Desk.Moving&&!Desk.Drawing&&Desk.Sizing==null&&!Desk.IsPeek&&
            !Desk.Layer.Children.OfType<GroupView>().Any(v=>v.InTransition||v.HandingOff||v.MenuOpen));
    }
    void TrimIdle(){
        idleTrim.Stop();
        bool requested=trimRequested;trimRequested=false;
        if(Closing||requested&&!SessionLocked&&!displayOff)return;
        if(!CanTrim()){
            // An open window schedules its own trim on close.
            if(Settings==null&&UI.OpenMenuCount==0&&Desk!=null&&
                Desk.Layer.Children.OfType<GroupView>().Any(v=>v.InTransition||v.HandingOff))ScheduleIdleTrim(requested);
            return;
        }
        Frost.ReleaseScratch();
        if((SessionLocked||displayOff)&&Desk!=null)Desk.Compositor.Dispose();
        Icons.TrimExpired();
        Func<long,bool> stillCold=null;
        if(requested)stillCold=working=>SessionLocked||displayOff;
        if(!TryTrimMemory(true,stillCold,null))ScheduleIdleTrim(requested);
    }
    // WPF finalizers may themselves need the dispatcher. Only the worker
    // waits, then asks the UI to revalidate activity before evicting pages.
    internal bool TryTrimMemory(bool collect,Func<long,bool> mayEvict,Action<bool> completed){
        if(Closing||Program.Test||Interlocked.CompareExchange(ref trimming,1,0)!=0)return false;
        var dispatcher=Application.Current.Dispatcher;
        Task.Run(delegate{
            bool trimmed=false;
            try{
                if(collect){
                    GC.Collect(2,GCCollectionMode.Optimized,false);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(2,GCCollectionMode.Optimized,false);
                }
                if(Closing||mayEvict==null)return;
                long commit,working;
                if(!Win.TryReadProcessMemory(out commit,out working))return;
                if(!dispatcher.Invoke(()=>CanTrim()&&mayEvict(working),DispatcherPriority.Background)||Closing)return;
                trimmed=Board.EmptyWorkingSet(Win.CurrentProcessHandle);
                if(trimmed)Journal.Info("Memory","已请求回收空闲驻留页，原工作集 "+(working>>20)+"MB，私有提交 "+(commit>>20)+"MB");
                else Journal.Warn("Memory","空闲工作集回收失败 "+Marshal.GetLastWin32Error());
            }catch(Exception ex){if(!Closing)Journal.Error("Memory.Idle",ex);}
            finally{
                Interlocked.Exchange(ref trimming,0);
                if(completed!=null&&!Closing)UI.Later(()=>completed(trimmed));
            }
        });
        return true;
    }
    int counter,wallpaperRevision;
    DateTime day;
    readonly string[] hotNames={"快速查看","隐藏 / 显示","绘制分组","上一页","下一页","隐私模式","查找项目"};
    public static string Shortcut(int k){return k==0?"已停用":"Ctrl + Alt + "+(k==37?"←":k==39?"→":k>=48&&k<=57?((char)k).ToString():((Forms.Keys)k).ToString());}
    public string KeyName(int i){return Shortcut(S.Shortcuts[i]);}
    public Hub(){
        save=UI.Timer(360,Flush);refresh=UI.Timer(350,Scan);tick=UI.Timer(600,Tick);
    }
    public void Start(Task<FileScan> initial=null){
        bool first=!File.Exists(Store.FileName);
        if(!first)try{S=Store.Read(Store.FileName);}
        catch(Exception ex){
            Program.Log(ex);File.Copy(Store.FileName,Path.Combine(Store.Home,"layout-damaged-"+DateTime.Now.Ticks+".json"));
            try{S=Store.Read(Store.FileName+".bak");Status="已从备份恢复配置。";}
            catch{first=true;UI.Error("配置文件无法读取。已保留原文件，请从快照恢复。");}
        }
        if(first)S=State.Initial(Win.Work);
        if(initial==null)initial=ReadFiles();
        Desk=new Board(this);
        if(Program.Test)Desk.Opacity=0;
        else PauseSignal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\DeskGrid.Pause.v1");
        if(!Program.Test)SetupSignal=new EventWaitHandle(false,EventResetMode.AutoReset,SetupBridge.Channel(Win.Exe));
        messages=new HwndSource(new HwndSourceParameters("DeskGrid hotkeys"){Width=0,Height=0,WindowStyle=0,ParentWindow=new IntPtr(-3)});
        UI.UseSoftwareRender(messages);
        messages.AddHook(Handle);
        consoleNotification=RegisterDisplay(ConsoleDisplay);
        sessionNotification=RegisterDisplay(SessionDisplay);
        SystemEvents.DisplaySettingsChanged+=ScreenChanged;
        SystemEvents.SessionSwitch+=SessionSwitched;
        SystemEvents.PowerModeChanged+=PowerChanged;
        ReadingInitial=true;
        ObserveScan(initial);
        tick.Start();
        if(first){if(!Program.Test){Win.NativeIcons(false);LoginFrame.Forget();}Show(0);}
        else ApplyDesktop();
        // Paint the saved layout before starting the shell integrations and
        // disk watchers. A slow desktop directory must never block the board.
        UI.Later(delegate{
            if(Closing)return;
            if(!Program.Test)Task.Run(()=>{Store.CleanLegacySnapshots();Updates.CleanupOldDownloads();LoginFrame.Forget();});
            SetupTray();
            Watch();
            try{Win.DefaultStartup();}catch(Exception ex){
                Program.Log(ex);
                if(Running)Desk.Banner("请在外观与操作中检查开机自启设置");
                else if(Settings!=null){Status="未能自动设置开机自启，可在“外观与操作”中手动开启。";Settings.Rebuild();}
            }
            UpdateLogin();
        });
    }
    public void Enable(){
        if(scanFailed&&!busy){ReadingInitial=true;Scan();}
        ApplyDesktop();
        Flush();
    }
    void ApplyDesktop(){
        if(Closing||S==null)return;
        try{
            Journal.Info("App","启用桌面分区："+S.Groups.Count+" 个分组（悬停 "+S.Groups.Count(g=>g.Hover||S.AllHover)+"，毛玻璃 "+S.Groups.Count(g=>g.Glass)+"），收起延迟 "+S.HoverCloseMs+"ms");
        }catch{}
        Running=true;Desk.Hidden=false;
        retryUntil=DateTime.UtcNow.AddSeconds(12);
        day=DateTime.Today;
        if(scanFailed&&!ReadingInitial){Pause();if(!Program.Test)Show(0);return;}
        StopIconWait();
        // Explorer processes ShowWindowAsync on its own thread. Do not expose
        // the layered window until the icon list has actually disappeared.
        iconWait=UI.Timer(35,TryShowDesktop);
        iconWait.Start();
        TryShowDesktop();
    }
    DispatcherTimer iconWait;
    internal bool WaitingForIcons{get{return iconWait!=null;}}
#if VERIFY
    internal Func<bool> TestIconsHidden;
#endif
    void StopIconWait(){
        if(iconWait!=null)iconWait.Stop();
        iconWait=null;
    }
    void TryShowDesktop(){
        if(!WaitingForIcons||Closing||!Running){StopIconWait();return;}
        bool ready=Win.IconsHidden();
#if VERIFY
        if(TestIconsHidden!=null)ready=TestIconsHidden();
#endif
        if(!ready){
            if(DateTime.UtcNow>=retryUntil){
                Status="未能确认 Windows 桌面图标已隐藏，已暂停分区。请检查资源管理器后重新启用。";
                Journal.Warn("Desktop",Status);Pause();if(!Program.Test)Show(0);return;
            }
            Win.NativeIcons(true,autoKnown?DirectEnabled:Win.Persisting);
            return;
        }
        StopIconWait();
        Journal.Info("Desktop","已确认系统图标隐藏，显示桌面分区");
        Desk.Position();Desk.Render();
        if(!Desk.IsVisible){Desk.BeforeFirstShow();Desk.Show();}
        Desk.Area.Apply(Desk.Handle);
        Desk.Lower();Hotkeys();
        UI.Later(SyncNativeIcons);
        if(Settings!=null)Settings.Rebuild();
    }
    public void SyncNativeIcons(){
        if(Program.Test||Closing||!Running||WaitingForIcons)return;
        if(autoKnown)Win.NativeIcons(true,DirectEnabled);
    }
    public void Pause(){
        Journal.Info("App","暂停桌面分区");
        Running=false;StopIconWait();LoginFrame.Close();Desk.Hide();Desk.Peek(false);Win.NativeIcons(false);Hotkeys();
        if(Settings!=null)Settings.Rebuild();
    }
    IntPtr RegisterDisplay(Guid setting){
        var token=Win.RegisterPowerSettingNotification(messages.Handle,ref setting,0);
        if(token==IntPtr.Zero)Journal.Warn("Power","未能注册屏幕状态通知 "+setting+"，错误 "+Marshal.GetLastWin32Error());
        return token;
    }
    void PowerChanged(object sender,PowerModeChangedEventArgs e){
        if(e.Mode==PowerModes.Resume)RequestWakeRecovery("系统休眠恢复");
    }
    internal void RequestWakeRecovery(string reason){
        if(Closing||Desk==null)return;
        Journal.Info("Power","请求唤醒恢复："+reason);
        Desk.ScheduleWakeRecovery(reason);
    }
    void DisplayStateChanged(IntPtr data){
        // POWERBROADCAST_SETTING has a 16-byte GUID, DWORD byte count,
        // then inline data at byte 20 (no pointer-sized padding on x64).
        if(data==IntPtr.Zero||Marshal.ReadInt32(data,16)<1)return;
        var setting=(Guid)Marshal.PtrToStructure(data,typeof(Guid));
        if(setting!=ConsoleDisplay&&setting!=SessionDisplay)return;
        byte value=Marshal.ReadByte(data,20);
        if(value==0&&!displayOff){
            displayOff=true;
            Journal.Info("Power","屏幕关闭");
            UI.Later(delegate{if(!Closing&&displayOff&&Desk!=null)Desk.OnDisplayOff();});
        }else if(value==1||displayOff&&value==2){
            displayOff=false;
            if(SessionLocked&&Win.IsInteractiveDesktopActive()){
                SessionLocked=false;
                Journal.Info("Session","亮屏时检测到交互桌面，解除残留锁屏状态");
            }
            RequestWakeRecovery("屏幕点亮");
        }
    }
    public void SessionSwitched(object sender,SessionSwitchEventArgs args){
        Journal.Info("Session","会话切换："+args.Reason);
        if(Closing)return;
        if(args.Reason==SessionSwitchReason.SessionLock){
            lockedTicks=interactiveChecks=0;SessionLocked=true;
            UI.Later(delegate{if(SessionLocked)ScheduleIdleTrim(true);});
        }else if(args.Reason==SessionSwitchReason.SessionUnlock||
                 args.Reason==SessionSwitchReason.RemoteConnect||
                 args.Reason==SessionSwitchReason.RemoteDisconnect||
                 args.Reason==SessionSwitchReason.ConsoleConnect||
                 args.Reason==SessionSwitchReason.SessionLogon||
                 (int)args.Reason==15){ // WTS_SESSION_DESKTOP_READY
            SessionLocked=false;
            RequestWakeRecovery("会话恢复 "+args.Reason);
        }
    }
    public void ScreenChanged(object sender,EventArgs args){
        try{
            Journal.Info("Display","系统通知显示设置变化："+string.Join("; ",Forms.Screen.AllScreens.Select(s=>s.DeviceName+" "+s.Bounds.Width+"x"+s.Bounds.Height+"@"+s.Bounds.X+","+s.Bounds.Y)));
        }catch(Exception ex){Journal.Error("Display",ex);}
        UI.Later(delegate{if(!Closing)Desk.SchedulePosition(checkDisplay:true);});
    }
    void Tick(){
        if(SetupSignal!=null&&SetupSignal.WaitOne(0)){
            if(Copies==0&&!Closing&&!Application.Current.Windows.OfType<Window>().Any(w=>w.IsVisible&&w!=Desk&&w!=Settings)){
                Quit();return;
            }
        }
        if(PauseSignal!=null&&PauseSignal.WaitOne(0)){Pause();Show(0);}
        if(Signal!=null&&Signal.WaitOne(0))Show(0);
        if(SessionLocked){
            if(++lockedTicks%8==0){
                interactiveChecks=Win.IsInteractiveDesktopActive()?interactiveChecks+1:0;
                if(interactiveChecks>=2){
                    SessionLocked=false;
                    RequestWakeRecovery("检测到交互桌面已恢复");
                }
            }
            return;
        }
        if(!Running||WaitingForIcons)return;
        Desk.Maintain();
        if(DateTime.UtcNow<retryUntil){
            if(Status==""&&!Win.ManagingIcons)SyncNativeIcons();
            if(!busy&&Status!=""&&counter%4==3)Scan();
        }
        if(day!=DateTime.Today){day=DateTime.Today;Scan();}
        if(++counter%10==0){
            try{
                Frost.Update();
                if(wallpaperRevision!=Frost.Revision){
                    wallpaperRevision=Frost.Revision;
                    foreach(var view in Desk.Layer.Children.OfType<GroupView>())view.UpdateMaterial();
                }
            }catch(Exception ex){Program.Log(ex);}
            if(counter%100==0)UpdateLogin();
            SyncNativeIcons();
            if(counter%(Watches.Count==0||!allTargetsWatched?100:500)==0)Scan();
        }
    }
    public void Save(){
        S.RememberDisplay();
        if(!Program.Test&&(Running||File.Exists(Store.FileName)))save.Again();
    }
    public void Flush(){
        save.Stop();if(Program.Test)return;
        try{Store.Save(S,Store.FileName);}
        catch(Exception ex){Program.Log(ex);UI.Error("布局保存失败\n"+ex.Message);}
    }
    public void Changed(bool rescan=false){
        // Bulk changes (including a restored layout) already request a scan.
        // Never probe a whole imported set of local drives on the dispatcher.
        Save();Bind(!rescan&&!ReadingInitial);
        Journal.Count("Hub.Changed");
        if(Running)Desk.Render();
        if(Settings!=null)Settings.Rebuild();
        if(rescan){Watch();refresh.Again();}
    }
    internal Dictionary<string,Entry> ExternalPins=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
    internal HashSet<string> MissingPins=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public void Bind(){Bind(!ReadingInitial);}
    void Bind(bool allowLocal){
        int n;bool incomplete=false;
        Bins=S.Classify(Files,out n,ExternalPins,MissingPins,allowLocal,delegate{incomplete=true;});
        Missing=n;
        if(incomplete&&Running&&!Closing&&!busy&&!refresh.IsEnabled)refresh.Again();
    }
    void StopWatch(){foreach(var w in Watches)w.Dispose();Watches.Clear();}
    public void Watch(){
        StopWatch();
        allTargetsWatched=true;
        var paths=Roots.Concat(S.Groups.SelectMany(b=>b.Tabs).Select(t=>t.Folder)).Concat(Desk.Folders.Values)
          .Where(p=>!string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach(string path in paths){
            FileSystemWatcher w=null;
            try{
                if(path.StartsWith(@"\\")||!Directory.Exists(path))continue;
                if(Watches.Count==64){allTargetsWatched=false;break;}
                w=new FileSystemWatcher(path){NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite};
                w.Changed+=OnChange;w.Created+=OnChange;w.Deleted+=OnChange;w.Renamed+=OnRename;
                w.Error+=delegate{
                    UI.Later(delegate{
                        if(Closing||!Watches.Contains(w))return;
                        allTargetsWatched=false;
                        Watch();refresh.Again();
                    });
                };
                w.EnableRaisingEvents=true;Watches.Add(w);
            }catch(Exception ex){
                allTargetsWatched=false;
                if(w!=null)w.Dispose();
                Program.Log(ex);
            }
        }
    }
    void OnChange(object sender,FileSystemEventArgs e){
        if(Interlocked.CompareExchange(ref watchQueued,1,0)!=0)return;
        UI.Later(delegate{
            Interlocked.Exchange(ref watchQueued,0);
            if(!Closing&&!refresh.IsEnabled)refresh.Start();
        });
    }
    void OnRename(object sender,RenamedEventArgs e){
        UI.Later(delegate{
            if(Closing)return;
            if(busy)discardBeforeRename=true;
            if(ApplyRename(e.OldFullPath,e.FullPath,Directory.Exists(e.FullPath)))Save();
            refresh.Again();
        });
    }
    internal sealed class FileScan {
        internal readonly List<Entry> Files=new List<Entry>();
        internal readonly List<string> Errors=new List<string>();
        internal readonly HashSet<string> Pins=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string,Entry> ExternalPins=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
        internal readonly HashSet<string> MissingPins=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }
    internal Task<FileScan> ReadFiles(){
        // Only the dispatcher reads the mutable layout. Workers own all scan results.
        string[] roots=Roots.ToArray();
        var result=new FileScan();
        if(S!=null)result.Pins.UnionWith(S.Manual.SelectMany(t=>t.Pins));
        bool targets=S!=null&&S.Rules.Any(r=>r.Enabled&&r.Kind=="目标路径");
        return Task.Run(delegate{
            foreach(string root in roots.Distinct(StringComparer.OrdinalIgnoreCase)){
                if(string.IsNullOrEmpty(root))continue;
                try{result.Files.AddRange(Entry.Read(root,true));}
                catch(Exception ex){result.Errors.Add(ex.Message);}
            }
            if(result.Pins.Count!=0){
                var desktop=new HashSet<string>(result.Files.Select(e=>e.Path),StringComparer.OrdinalIgnoreCase);
                foreach(string path in result.Pins){
                    if(desktop.Contains(path))continue;
                    try{result.ExternalPins[path]=new Entry(path);}
                    catch{result.MissingPins.Add(path);}
                }
            }
            if(targets)foreach(var item in result.Files.Concat(result.ExternalPins.Values))
                if(item.Ext==".lnk")item.Target();
            return result;
        });
    }
    internal bool ApplyRename(string source,string target,bool directory){
        bool changed=S.RenameReferences(source,target,directory);
        if(directory&&Desk!=null){
            foreach(var key in Desk.Folders.Keys.ToArray()){
                string next=State.Remap(Desk.Folders[key],source,target,true);
                if(next!=Desk.Folders[key]){Desk.Folders[key]=next;changed=true;}
            }
            foreach(var stack in Desk.Back.Values.Concat(Desk.Forward.Values)){
                var paths=stack.Reverse().Select(p=>State.Remap(p,source,target,true)).ToArray();
                stack.Clear();foreach(var p in paths)stack.Push(p);
            }
            if(changed&&!Program.Test)Watch();
        }
        return changed;
    }
    internal void AfterRename(string source,string target,bool directory){
        ApplyRename(source,target,directory);
        Save();
        // A scan already in flight still describes the old filesystem.
        if(busy)discardBeforeRename=true;
        try{
            if(Running&&Desk!=null&&!WaitingForIcons){
                // Update the live tiles before the asynchronous desktop scan finishes.
                foreach(var view in Desk.Layer.Children.OfType<GroupView>().ToList())
                    view.ShowRename(source,target);
            }
        }catch(Exception ex){Journal.Error("Rename.Preview",ex);}
        Scan();
    }
    bool discardBeforeRename;
    public void Scan(){
        refresh.Stop();if(Closing)return;
        Journal.Count("Hub.Scan");
        if(busy){rerun=true;return;}
        ObserveScan(ReadFiles());
    }
    void ObserveScan(Task<FileScan> scan){
        busy=true;
        if(scan.IsCompleted)FinishScan(scan);
        else scan.ContinueWith(task=>UI.Later(()=>FinishScan(task)));
    }
    void FinishScan(Task<FileScan> scan){
        busy=false;if(Closing)return;
        if(discardBeforeRename){
            discardBeforeRename=false;rerun=false;
            Scan();return;
        }
        var result=scan.Status==TaskStatus.RanToCompletion?scan.Result:new FileScan();
        if(scan.IsFaulted)result.Errors.Add(scan.Exception.GetBaseException().Message);
        if(scan.IsCanceled)result.Errors.Add("读取已取消");
        bool updateSurface=ReadingInitial||Status!=""||result.Errors.Count>0;
        // A pin added after this scan started may already have been read once by Bind.
        // Keep that answer until a scan covering the new pin replaces it.
        foreach(string path in S.Manual.SelectMany(t=>t.Pins)){
            if(result.Pins.Contains(path))continue;
            Entry known;
            if(ExternalPins.TryGetValue(path,out known))result.ExternalPins[path]=known;
            else if(MissingPins.Contains(path))result.MissingPins.Add(path);
        }
        ExternalPins=result.ExternalPins;MissingPins=result.MissingPins;
        Files=result.Files;Status=string.Join(" ",result.Errors);ReadingInitial=false;Bind(false);
        scanFailed=result.Errors.Count>0&&Files.Count==0;
        if(Running&&scanFailed){Pause();if(!Program.Test)Show(0);}
        if(Running&&!WaitingForIcons){
            if(updateSurface){Desk.Render();UI.Later(SyncNativeIcons);}
            else Desk.Refresh();
        }
        if(Settings!=null)Settings.Counts();
        if(rerun){rerun=false;refresh.Again();}
    }
    public void Show(int index){
        if(Desk!=null&&Desk.IsPeek)Desk.Peek(false);
        if(Settings==null)Settings=new Center(this,index);
        else Settings.Go(index);
        if(Program.Test){Settings.Opacity=0;Settings.ShowActivated=false;Settings.ShowInTaskbar=false;}
        Settings.Show();Settings.WindowState=WindowState.Normal;if(!Program.Test)Settings.Activate();
    }
    public void Switch(int step){
        int n=S.Pages.Count;
        if(n<2)return;
        S.Current=S.Pages[(S.Pages.IndexOf(S.Active)+n+step)%n].Id;Desk.Hidden=false;Changed();Desk.Banner(S.Active.Name);
    }
    public void AddPage(){
        string label=UI.Ask("新建桌面页","桌面 "+(S.Pages.Count+1),Settings);if(label==null)return;
        var page=new Page{Name=label};S.Pages.Add(page);S.Current=page.Id;NewBox("新分组","",null);Desk.Hidden=false;Changed();
    }
    public Box NewBox(string name,string folder,Rect? area){
        Rect r=Win.AtCursor();int offset=(S.Visible.Count()%7)*24;
        var b=new Box{Page=S.Current,X=r.X+60+offset,Y=r.Y+60+offset,Color=State.Colors[S.Groups.Count%State.Colors.Length]};
        if(area.HasValue){Rect a=area.Value;b.X=a.X;b.Y=a.Y;b.W=a.Width;b.H=a.Height;r=Win.Near(a.TopLeft);}
        b.Fit(r);b.Tabs.Add(new Shelf{Name=name,Folder=folder});S.Groups.Add(b);return b;
    }
    public void Create(bool portal,Box asTab=null,Rect? rect=null,string folder=null){
        if(portal&&folder==null){folder=Win.PickFolder();if(folder==null)return;}
        string name=portal?new DirectoryInfo(folder).Name:UI.Ask(asTab==null?"新建分组":"添加标签",asTab==null?"新分组":"新标签",Settings);
        if(string.IsNullOrWhiteSpace(name))return;
        if(asTab==null)NewBox(name,folder??"",rect);
        else{asTab.Tabs.Add(new Shelf{Name=name,Folder=folder??""});asTab.Selected=asTab.Tabs.Count-1;}
        Desk.Hidden=false;Changed(portal);
    }
    public void Delete(Box b,Shelf t){
        if(t.Folder==""&&S.Manual.Count()==1){UI.Error("请保留至少一个普通标签，用于接收桌面项目。");return;}
        if(!UI.Confirm("移除「"+t.Name+"」及指向它的规则？\n只移除分组引用，原文件会保留。"))return;
        S.RemoveTab(b,t);Desk.Folders.Remove(t.Id);Changed(true);
    }
    public void Replace(State next){
        next.Validate();S=next;
        Desk.Folders.Clear();Desk.Queries.Clear();Desk.Back.Clear();Desk.Forward.Clear();Desk.Revealed=false;Desk.RevealOne=null;Desk.Hidden=false;Desk.Position();Changed(true);Hotkeys();
        if(Running)UI.Later(SyncNativeIcons);
    }
    public void Privacy(){
        S.Private=!S.Private;Desk.Revealed=false;Desk.RevealOne=null;Changed();
        if(Running)Desk.Banner(S.Private?"已开启隐私遮罩":"已关闭隐私遮罩");
    }
    void SetupTray(){
        if(Program.Test)return;
        tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Win.Exe),Text="桌格 DeskGrid · 双击打开设置",Visible=true};
        tray.DoubleClick+=delegate{Show(0);};
        var menu=new Forms.ContextMenuStrip{ShowImageMargin=false};
        tray.ContextMenuStrip=menu;
        menu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e){FillTray(menu);e.Cancel=false;};
    }
    void TrayCommand(Forms.ContextMenuStrip menu,string title,Action run,int key=-1){
        var item=new Forms.ToolStripMenuItem(title,null,delegate{UI.Later(run);});
        if(key>=0&&Running&&S.Hotkeys&&S.Shortcuts[key]!=0&&!Conflicts.Contains(hotNames[key]))
            item.ShortcutKeyDisplayString=KeyName(key).Replace(" + ","+");
        menu.Items.Add(item);
    }
    internal void FillTray(Forms.ContextMenuStrip menu){
        while(menu.Items.Count>0){var old=menu.Items[0];menu.Items.RemoveAt(0);old.Dispose();}
        TrayCommand(menu,"打开桌格设置",()=>Show(0));
        if(Running){
            menu.Items.Add(new Forms.ToolStripSeparator());
            TrayCommand(menu,Desk.IsPeek?"退出快速查看":"快速查看",()=>Desk.Peek(!Desk.IsPeek),0);
            TrayCommand(menu,"查找项目",Desk.Find,6);
            TrayCommand(menu,Desk.Hidden?"显示分组":"隐藏分组",Desk.Toggle,1);
            TrayCommand(menu,S.Private?"关闭隐私模式":"开启隐私模式",Privacy,5);
        }
        menu.Items.Add(new Forms.ToolStripSeparator());
        TrayCommand(menu,"打开日志文件夹",OpenLogs);
        TrayCommand(menu,Running?"暂停分区":"启用桌面分区",delegate{if(Running)Pause();else Enable();});
        if(!Program.Test&&!Win.Persisting&&!Win.ManagingIcons&&Win.IconsHidden())
            TrayCommand(menu,"恢复 Windows 桌面图标并退出",delegate{
                if(Copies>0){UI.Error("正在处理文件，请在操作完成后退出。");return;}
                if(Running)Pause();
                UI.Try(delegate{Win.RestoreRequested();Quit();});
            });
        TrayCommand(menu,"退出桌格",Quit);
    }
    internal void OpenLogs(){
        try{
            Directory.CreateDirectory(Journal.Folder);
            string current=Journal.CurrentFile;
            if(File.Exists(current))
                Process.Start("explorer.exe","/select,\""+current+"\"");
            else Process.Start("explorer.exe","\""+Journal.Folder+"\"");
        }catch(Exception ex){Program.Log(ex);UI.Error("无法打开日志文件夹\n"+ex.Message);}
    }
    // Called by the journal heartbeat on the dispatcher. Read-only.
    internal string DiagnosticState(){
        var sb=new StringBuilder();
        sb.Append("运行=").Append(Running).Append(" 锁屏=").Append(SessionLocked).Append(" 状态=").Append(Status==""?"正常":Status)
          .Append(" 渲染模式=").Append(System.Windows.Media.RenderOptions.ProcessRenderMode)
          .Append(" 图标缓存=").Append(Icons.CachedCount).Append(" 待取图标=").Append(Icons.PendingCount)
          .Append(" 监视目录=").Append(Watches.Count).Append(" 桌面文件=").Append(Files.Count)
          .Append(" 窗口=").Append(Application.Current==null?0:Application.Current.Windows.Count)
          .Append(" 壁纸缓存=").Append(Frost.CacheSummary);
        if(Desk!=null)sb.Append(" | ").Append(Desk.DiagnosticState());
        return sb.ToString();
    }
    public void Hotkeys(){
        if(messages==null)return;Conflicts="";
        for(int i=0;i<S.Shortcuts.Length;i++)Win.UnregisterHotKey(messages.Handle,130+i);
        for(int i=0;i<S.Shortcuts.Length;i++){
            if(Running&&S.Hotkeys&&S.Shortcuts[i]!=0&&!Win.RegisterHotKey(messages.Handle,130+i,0x4003,(uint)S.Shortcuts[i]))
                Conflicts+=hotNames[i]+"  ";
        }
    }
    internal IntPtr Handle(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(msg==0x0218&&!Closing){ // WM_POWERBROADCAST
            long code=w.ToInt64();
            if(code==0x0012||code==0x0007)RequestWakeRecovery("电源恢复 0x"+code.ToString("X"));
            else if(code==0x8013)DisplayStateChanged(l);
        }
        if(msg==0x312&&Running){
            handled=true;
            switch(w.ToInt64()-130){
                case 0:Desk.Peek(!Desk.IsPeek);break;
                case 1:Desk.Toggle();break;
                case 2:Desk.Draw();break;
                case 3:Switch(-1);break;
                case 4:Switch(1);break;
                case 5:Privacy();break;
                case 6:Desk.Find();break;
            }
        }
        return IntPtr.Zero;
    }
    public void Quit(){if(Copies>0){UI.Error("正在处理文件，请在操作完成后退出。");return;}Journal.Info("App","用户退出");Cleanup();Application.Current.Shutdown();}
    public void Cleanup(){
        if(Closing)return;Closing=true;tick.Stop();refresh.Stop();Icons.Stop();
        if(idleTrim!=null)idleTrim.Stop();
        if(Desk!=null)Desk.StopWakeRecovery();
        StopIconWait();LoginFrame.Close();
        if(Desk!=null&&Desk.IsVisible)Desk.Hide();
        Win.NativeIcons(false);
        if(save.IsEnabled)Flush();StopWatch();
        if(consoleNotification!=IntPtr.Zero)Win.UnregisterPowerSettingNotification(consoleNotification);
        if(sessionNotification!=IntPtr.Zero)Win.UnregisterPowerSettingNotification(sessionNotification);
        if(messages!=null){Running=false;Hotkeys();messages.Dispose();messages=null;}
        if(SetupSignal!=null)SetupSignal.Dispose();
        if(PauseSignal!=null)PauseSignal.Dispose();
        if(tray!=null){
            tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Icon.Dispose();tray.Dispose();
        }
        SystemEvents.DisplaySettingsChanged-=ScreenChanged;
        SystemEvents.SessionSwitch-=SessionSwitched;
        SystemEvents.PowerModeChanged-=PowerChanged;
    }
}
}
