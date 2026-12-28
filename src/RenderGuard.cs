using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace DeskGrid {
sealed class RenderGuard : IDisposable {
    [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr p,uint flags);
    readonly Timer timer;
    readonly Dispatcher ui;
    readonly Hub hub;
    readonly SurfaceHistory history=new SurfaceHistory();
    int busy,pending,exceptionPending;
    readonly string prefix=Guid.NewGuid().ToString("N").Substring(0,8);
    int sequence,started,step;
    long peak;
    string incident;
    bool tracking;
    string EnsureId(){
        string id=Volatile.Read(ref incident);
        if(id!=null)return id;
        string created=prefix+"-"+Interlocked.Increment(ref sequence);
        return Interlocked.CompareExchange(ref incident,created,null)??created;
    }
    internal string IncidentId{get{return Volatile.Read(ref incident)??prefix+"-idle";}}
    internal void NoteException(Exception ex){
        string id=EnsureId();
        Interlocked.Exchange(ref exceptionPending,1);
        Journal.Error("Incident",id+" 渲染异常 "+ex.GetType().Name+" HRESULT=0x"+ex.HResult.ToString("X8")+"，详见同时间异常栈");
    }
    volatile bool stopped,temporary,keepSoftware;
    int stable,high,cooldown=20,resetHistory,rebounds;
    long restoredAt;
    internal const long SettleSeconds=2;
    internal static bool Settling(long restoredAt,long now,long frequency){
        return restoredAt!=0&&now-restoredAt<frequency*SettleSeconds;
    }
    public RenderGuard(Hub h,bool monitor=true){
        hub=h;ui=Dispatcher.CurrentDispatcher;
        timer=new Timer(Sample,null,monitor?250:Timeout.Infinite,250);
    }
    internal static bool Excess(long mb,uint gdi){
        return mb>=3072||(mb>=1536&&gdi>=150);
    }
    static readonly uint[] Followup={1000,3000,6000,15000};
    void Sample(object unused){
        if(stopped||Interlocked.Exchange(ref busy,1)!=0)return;
        try{
            using(var p=Process.GetCurrentProcess()){
                long mb=p.PrivateMemorySize64>>20;
                uint gdi=GetGuiResources(p.Handle,0);
                var board=hub.Desk;
                if(Interlocked.Exchange(ref resetHistory,0)!=0)history.Clear();
                bool settling=!temporary&&Settling(Volatile.Read(ref restoredAt),Stopwatch.GetTimestamp(),Stopwatch.Frequency);
                bool rising=history.Record(board,mb,gdi);
                if(settling)rising=false;
                bool fault=Interlocked.Exchange(ref exceptionPending,0)!=0;
                bool begin=board!=null&&!tracking&&(fault||rising||Excess(mb,gdi)||(!settling&&history.Jump()));
                if(begin){
                    EnsureId();tracking=true;
                    step=0;started=Environment.TickCount;peak=mb;
                }
                // Schedule protection before any formatting, disk I/O or range scan.
                Observe(mb,gdi,rising);
                if(board!=null&&tracking){
                    peak=Math.Max(peak,mb);
                    uint age=unchecked((uint)(Environment.TickCount-started));
                    if(begin){
                        Journal.Warn("Incident",incident+" 开始 版本="+Program.ReleaseVersion+" PID="+p.Id+" 触发="+
                            (fault?"渲染异常":rising?"GDI与私有提交同步增长":Excess(mb,gdi)?"高提交":"短时突增")+
                            " 工作集MiB="+(p.WorkingSet64>>20)+" 句柄="+p.HandleCount+" 线程="+p.Threads.Count);
                        history.Report(board.SurfaceMiB,incident);
                        SurfaceHistory.Describe(board.SurfaceMiB,incident);
                        Journal.CaptureIncident(incident);
                        Journal.Flush(100);
                    }
                    if(fault||step<4&&age>=Followup[step]){
                        string id=incident;
                        Journal.Warn("Incident",id+" 跟踪 +"+age+"ms 私有MiB="+mb+" 峰值MiB="+peak+
                            " 托管MiB="+(GC.GetTotalMemory(false)>>20)+" GDI="+gdi+" 可用提交MiB="+Journal.AvailableCommit()+
                            " 窗口临时软件渲染="+temporary+" UI保护待执行="+(Volatile.Read(ref pending)!=0)+" 异常="+fault);
                        if(step<4&&age>=Followup[step]){
                            if(step==1||step==3){SurfaceHistory.Describe(board.SurfaceMiB,id);Journal.CaptureIncident(id);}
                            if(++step==4){
                                Journal.Warn("Incident",id+" 结束 "+(mb>=1024?"提交仍高":temporary?"提交回落，等待恢复渲染":"提交低于1GiB")+" 峰值MiB="+peak);
                                tracking=false;Interlocked.Exchange(ref incident,null);
                            }
                        }
                    }
                }
            }
        }catch(Exception ex){Journal.Warn("RenderGuard",ex.Message);}
        finally{Interlocked.Exchange(ref busy,0);}
    }
    // No dispatcher work during normal rendering. Queue at most one transition.
    internal void Observe(long mb,uint gdi,bool rising=false){
        if(stopped||Volatile.Read(ref pending)!=0)return;
        bool restore=mb<1024&&temporary&&!rising;
        if(!restore)stable=0;
        if(!Excess(mb,gdi))high=0;
        if(restore){
            if(keepSoftware||++stable<cooldown)return;
            stable=0;
        }else{
            if(!Excess(mb,gdi)&&(!rising||temporary))return;
            if(!rising&&mb<3072&&++high<2)return;
            high=0;
        }
        QueueTransition(restore,mb,gdi);
    }
    void QueueTransition(bool restore,long mb,uint gdi){
        Interlocked.Exchange(ref pending,1);
        ui.BeginInvoke(DispatcherPriority.Send,new Action(delegate{
            try{
                if(stopped||hub.Closing||hub.Desk==null)return;
                if(restore){
                    if(!temporary||hub.Desk.Moving||System.Windows.Input.Mouse.Captured!=null||
                       Stopwatch.GetTimestamp()-hub.Desk.LastRoll<Stopwatch.Frequency)return;
                    // Do not recreate the layered GPU surface while another
                    // DeskGrid window is still causing desktop invalidations.
                    foreach(System.Windows.Window window in System.Windows.Application.Current.Windows)
                        if(window!=hub.Desk&&window.IsVisible)return;
                    var source=HwndSource.FromHwnd(hub.Desk.Handle);
                    if(source==null||source.CompositionTarget==null)return;
                    hub.Desk.SoftwareSurface=false;
                    source.CompositionTarget.RenderMode=RenderMode.Default;
                    temporary=false;
                    Volatile.Write(ref restoredAt,Stopwatch.GetTimestamp());
                    Interlocked.Exchange(ref resetHistory,1);
                    hub.Desk.RecoverSurface();
                    Journal.Info("RenderGuard",IncidentId+" 内存稳定，桌面窗口恢复默认加速");
                }else if(hub.Running){
                    Journal.Warn("RenderGuard",IncidentId+" 私有提交 "+mb+"MB GDI "+gdi);
                    if(!Fallback()){
                        Journal.Warn("RenderGuard",IncidentId+" 渲染资源持续不足，暂停桌格并还原系统图标");
                        hub.Pause();
                    }
                }
            }finally{Interlocked.Exchange(ref pending,0);}
        }));
    }
    internal bool Fallback(){
        if(temporary||!hub.Running||hub.Desk==null||Program.SoftwareOnly||
           System.Windows.Media.RenderOptions.ProcessRenderMode==RenderMode.SoftwareOnly)return false;
        var source=HwndSource.FromHwnd(hub.Desk.Handle);
        if(source==null||source.CompositionTarget==null)return false;
        // Reset the layered surface without changing process-wide rendering,
        // the user-selected preferences or DirectComposition settings.
        long restored=Volatile.Read(ref restoredAt);
        bool rebound=restored!=0&&Stopwatch.GetTimestamp()-restored<Stopwatch.Frequency*60L;
        rebounds=rebound?rebounds+1:0;
        // Allow one quiet retry after a transient spike, never an endless loop.
        cooldown=rebound?120:20;
        keepSoftware=rebounds>=2;
        temporary=true;
        hub.Desk.SoftwareSurface=true;
        Interlocked.Exchange(ref resetHistory,1);
        source.CompositionTarget.RenderMode=RenderMode.SoftwareOnly;
        hub.Desk.RecoverSurface();
        if(keepSoftware)Journal.Warn("RenderGuard",IncidentId+" 恢复加速后再次触发保护，本次运行保持软件渲染");
        else Journal.Warn("RenderGuard",IncidentId+" 暂时切换桌面窗口渲染，等待稳定至少 "+cooldown/4+" 秒");
        return true;
    }
    public void Dispose(){stopped=true;timer.Dispose();}
}
}
