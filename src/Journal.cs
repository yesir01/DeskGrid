using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace DeskGrid {
// Background diagnostics log (%LOCALAPPDATA%\DeskGrid\Logs).
// Callers only enqueue text; a dedicated thread owns the file. The heartbeat
// runs on its own timer thread so it keeps reporting memory and UI-thread
// responsiveness even while the dispatcher or the render thread is stuck.
static class Journal {
    internal const long MaxFileBytes=4L*1024*1024;
    internal const int MaxPartsPerDay=6,KeepDays=7;
    internal const int TickMs=5000,FullBeatTicks=12;
    static readonly object sync=new object(),lifetime=new object();
    struct Record {
        internal string Text;
        internal TaskCompletionSource<bool> Flushed;
    }
    static volatile BlockingCollection<Record> queue;
    static readonly ConcurrentDictionary<string,int> counters=new ConcurrentDictionary<string,int>(StringComparer.Ordinal);
    sealed class RateWindow { internal long Next; internal int Skipped; }
    static readonly Dictionary<string,RateWindow> rates=new Dictionary<string,RateWindow>(StringComparer.Ordinal);
    static Thread writer;
    static Timer beat;
    static StreamWriter file;
    static string fileDay;
    static int filePart,dropped;
    static volatile bool running;
    static volatile Dispatcher ui;
    // Dispatcher-side description of the board, groups and caches.
    internal static volatile Func<string> Snapshot;
    internal static volatile Func<bool> IsSessionQuiet;
    internal static volatile bool Verbose=true;
    static volatile string folder,currentFile;
    internal static string Folder{get{return folder??Path.Combine(Store.Home,"Logs");}}
    internal static string CurrentFile{get{return currentFile;}}
    internal static bool Running{get{return running;}}

    public static void Start(Dispatcher dispatcher,bool heartbeat){
        try{
            lock(lifetime){
                if(running||(writer!=null&&writer.IsAlive))return;
                lock(sync){
                    folder=Path.Combine(Store.Home,"Logs");
                    Directory.CreateDirectory(folder);
                    currentFile=fileDay=null;
                }
                Verbose=!File.Exists(Path.Combine(Folder,"quiet.txt"));
                Cleanup();
                var q=new BlockingCollection<Record>(512);
                writer=new Thread(()=>WriteLoop(q)){IsBackground=true,Name="DeskGrid journal",Priority=ThreadPriority.BelowNormal};
                writer.Start();
                queue=q;ui=dispatcher;running=true;
                if(heartbeat){
                    lastPing=lastPong=Stopwatch.GetTimestamp();
                    ticks=0;alarm=false;loggedPrivate=peakPrivate=0;
                    long priv,working;
                    if(Win.TryReadProcessMemory(out priv,out working))loggedPrivate=peakPrivate=priv;
                    beat=new Timer(delegate{Beat(q);},null,TickMs,TickMs);
                }
            }
        }catch{} // A missing log directory or unavailable worker must not prevent startup.
    }
    public static void Stop(string reason){
        try{
            Thread worker;
            lock(lifetime){
                if(!running)return;
                Info("Journal","日志结束："+reason);
                running=false;worker=writer;
                queue.CompleteAdding();
                if(beat!=null){beat.Dispose();beat=null;}
                Snapshot=null;IsSessionQuiet=null;ui=null;
            }
            // Only the writer closes its stream, even if shutdown times out.
            if(worker!=Thread.CurrentThread)worker.Join(1500);
        }catch{}
    }

    // ---- Writing ----
    public static void Debug(string area,string message){if(Verbose)Write("DEBUG",area,message);}
    public static void Info(string area,string message){Write("INFO ",area,message);}
    public static void Warn(string area,string message){Write("WARN ",area,message);}
    public static void Error(string area,string message){Write("ERROR",area,message);}
    public static void Error(string area,Exception ex){Write("ERROR",area,DescribeException(ex));}
    internal static string DescribeException(object ex){
        try{return ex==null?"(null)":ex.ToString();}
        catch{return "无法读取异常详情";}
    }
    // At most one line per key and interval; skipped lines are counted and reported with the next one.
    public static void Rate(string key,int intervalMs,string area,string message){
        if(Verbose)Rate(key,intervalMs,"DEBUG",area,message);
    }
    public static void RateWarn(string key,int intervalMs,string area,string message){Rate(key,intervalMs,"WARN ",area,message);}
    static void Rate(string key,int intervalMs,string level,string area,string message){
        if(key==null)return;
        try{
            int skipped;
            lock(rates){
                long now=Stopwatch.GetTimestamp();
                RateWindow window;
                if(!rates.TryGetValue(key,out window)){if(rates.Count>=1024)rates.Clear();rates[key]=window=new RateWindow();}
                if(now<window.Next){window.Skipped++;return;}
                window.Next=now+(long)(intervalMs*(double)Stopwatch.Frequency/1000);
                skipped=window.Skipped;window.Skipped=0;
            }
            if(skipped>0)message+="  （此前省略 "+skipped+" 条同类记录）";
            Write(level,area,message);
        }catch{}
    }
    // Event counters appear as per-interval deltas in the heartbeat, revealing loops.
    internal static int Total(string key){int n;return counters.TryGetValue(key,out n)?n:0;}
    internal static long AvailableCommit(){
        var m=new MemoryStatus{Length=statusSize};
        return GlobalMemoryStatusEx(ref m)?(long)(m.AvailPage>>20):-1;
    }
    public static void Count(string key){
        try{if(key!=null)counters.AddOrUpdate(key,1,(k,v)=>v+1);}catch{}
    }
    static string Line(string level,string area,string message){
        return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff",CultureInfo.InvariantCulture)+" "+level+" [T"+
            Thread.CurrentThread.ManagedThreadId+"] "+area+"："+message;
    }
    static void Write(string level,string area,string message){
        try{
            string line=Line(level,area,message);
            var q=queue;
            if(!running||q==null){Direct(line);return;}
            if(!q.TryAdd(new Record{Text=line}))Interlocked.Increment(ref dropped);
        }catch{} // Stop may have completed the queue between the check and TryAdd.
    }
    // The writer is the only consumer. Acknowledging a record after Flush also
    // covers a preceding line already dequeued but not yet written.
    internal static bool Flush(int timeoutMs){return WriteAndWait(null,timeoutMs);}
    static bool WriteAndWait(string line,int timeoutMs){
        try{
            var q=queue;
            if(!running||q==null||Thread.CurrentThread==writer)return false;
            var done=new TaskCompletionSource<bool>();
            return q.TryAdd(new Record{Text=line,Flushed=done})&&done.Task.Wait(timeoutMs)&&done.Task.Result;
        }catch{return false;}
    }
    public static void Fatal(string area,string message){
        try{
            string line=Line("FATAL",area,message);
            if(!WriteAndWait(line,1500))Direct(line);
        }catch{}
    }
    static void Direct(string line){
        if(!Monitor.TryEnter(sync,250))return;
        try{
            Directory.CreateDirectory(Folder);
            Emit(line);
            if(file!=null)file.Flush();
        }catch{CloseFile();}
        finally{if(!running)CloseFile();Monitor.Exit(sync);}
    }
    static void CloseFile(){
        if(file!=null){try{file.Dispose();}catch{}file=null;}
    }
    static void WriteLoop(BlockingCollection<Record> q){
        try{
            foreach(var first in q.GetConsumingEnumerable()){
                var item=first;
                lock(sync){
                    try{
                        // Bound each batch even if producers never pause.
                        int remaining=128;
                        do{
                            if(item.Text!=null)Emit(item.Text);
                            if(item.Flushed!=null||--remaining==0)break;
                        }while(q.TryTake(out item));
                        int lost=Interlocked.Exchange(ref dropped,0);
                        if(lost>0)Emit(Line("WARN ","Journal","日志队列已满，丢弃 "+lost+" 条"));
                        if(file!=null)file.Flush();
                        if(item.Flushed!=null)item.Flushed.TrySetResult(true);
                    }catch{
                        CloseFile();
                        if(item.Flushed!=null)item.Flushed.TrySetResult(false);
                    }
                }
            }
        }catch{}
        finally{lock(sync)CloseFile();}
    }
    // Caller holds sync.
    static readonly Encoding utf8=new UTF8Encoding(false);
    static long fileBytes;
    static void Emit(string line){
        string day=DateTime.Now.ToString("yyyyMMdd",CultureInfo.InvariantCulture);
        if(file==null||fileDay!=day||fileBytes>=MaxFileBytes){
            CloseFile();
            if(fileDay!=day){if(fileDay!=null)Cleanup();fileDay=day;filePart=0;}
            for(;;filePart++){
                if(filePart>=MaxPartsPerDay)return; // Daily cap reached; never fill the disk.
                string name=Path.Combine(Folder,"deskgrid-"+day+(filePart==0?"":"-"+filePart)+".log");
                if(File.Exists(name)&&new FileInfo(name).Length>=MaxFileBytes)continue;
                var stream=new FileStream(name,FileMode.Append,FileAccess.Write,FileShare.ReadWrite|FileShare.Delete);
                try{fileBytes=stream.Length;file=new StreamWriter(stream,utf8);}
                catch{stream.Dispose();throw;}
                currentFile=name;break;
            }
        }
        file.WriteLine(line);
        // StreamWriter buffers characters, so BaseStream.Length can lag by several records.
        fileBytes+=utf8.GetByteCount(line)+Environment.NewLine.Length;
    }
    static void Cleanup(){
        try{
            var limit=DateTime.Now.AddDays(-KeepDays);
            foreach(var f in new DirectoryInfo(Folder).GetFiles("deskgrid-*.log"))
                if(f.LastWriteTime<limit)try{f.Delete();}catch{}
        }catch{}
    }

    // ---- Heartbeat ----
    [StructLayout(LayoutKind.Sequential)] struct MemoryStatus {
        public uint Length,Load;
        public ulong TotalPhys,AvailPhys,TotalPage,AvailPage,TotalVirtual,AvailVirtual,AvailExtended;
    }
    [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    static readonly uint statusSize=(uint)Marshal.SizeOf(typeof(MemoryStatus));
    static long lastPing,lastPong;
    static int ticks,beating;
    static long loggedPrivate,peakPrivate;
    static bool alarm;
    static readonly Dictionary<string,int> lastCounters=new Dictionary<string,int>(StringComparer.Ordinal);
    static string MB(long bytes){return (bytes/1048576.0).ToString("0",CultureInfo.InvariantCulture)+"MB";}
    static double Seconds(long from,long to){return (to-from)/(double)Stopwatch.Frequency;}
    static void Beat(BlockingCollection<Record> source){
        if(Interlocked.Exchange(ref beating,1)!=0)return;
        try{
            if(!running||source!=queue)return; // A disposed timer may already have queued a callback.
            long now=Stopwatch.GetTimestamp();
            // A ping queued at the previous tick must have been answered by now.
            double lag=Interlocked.Read(ref lastPong)<Interlocked.Read(ref lastPing)?Seconds(lastPing,now):0;
            if(lag>=TickMs/1000.0)RateWarn("ui.hang",30000,"Watchdog","界面线程已约 "+lag.ToString("0",CultureInfo.InvariantCulture)+" 秒没有响应");
            var d=ui;
            if(d!=null&&!d.HasShutdownStarted&&Interlocked.Read(ref lastPong)>=Interlocked.Read(ref lastPing)){
                Interlocked.Exchange(ref lastPing,now);
                d.BeginInvoke(DispatcherPriority.Normal,new Action(delegate{Interlocked.Exchange(ref lastPong,Stopwatch.GetTimestamp());}));
            }
            long priv,working;
            if(!Win.TryReadProcessMemory(out priv,out working))return;
            if(loggedPrivate==0)loggedPrivate=priv;
            if(priv>peakPrivate)peakPrivate=priv;
            ticks++;
            bool rising=loggedPrivate>0&&priv-loggedPrivate>=150L*1048576;
            bool high=priv>=1024L*1048576;
            if(rising||(high&&(!alarm||loggedPrivate<1024L*1048576))){
                alarm=true;
                Warn("Memory","进程私有内存 "+MB(priv)+"（上次记录 "+MB(loggedPrivate)+"），立即记录详细状态");
                Report(true,lag,priv,working);
            }else if(ticks==1||ticks%(alarm?2:FullBeatTicks)==0){
                if(!high)alarm=false;
                Report(alarm,lag,priv,working);
            }
        }catch(Exception ex){
            try{RateWarn("journal.beat",60000,"Journal","心跳失败："+ex.Message);}catch{}
        }finally{Interlocked.Exchange(ref beating,0);}
    }
    static void Report(bool detailed,double lag,long priv,long working){
        var sb=new StringBuilder();
        using(var p=Process.GetCurrentProcess()){
            loggedPrivate=priv;
            sb.Append("私有 ").Append(MB(priv)).Append(" 峰值 ").Append(MB(peakPrivate))
              .Append(" 工作集 ").Append(MB(working)).Append(" 托管堆 ").Append(MB(GC.GetTotalMemory(false)))
              .Append(" GC=").Append(GC.CollectionCount(0)).Append('/').Append(GC.CollectionCount(1)).Append('/').Append(GC.CollectionCount(2))
              .Append(" 句柄 ").Append(p.HandleCount).Append(" 线程 ").Append(p.Threads.Count);
            try{sb.Append(" GDI ").Append(Win.GetGuiResources(Win.CurrentProcessHandle,0))
                  .Append(" USER ").Append(Win.GetGuiResources(Win.CurrentProcessHandle,1));}catch{}
        }
        if(detailed||File.Exists(Path.Combine(Folder,"gpu.txt")))sb.Append(Gpu.Describe());
        var m=new MemoryStatus{Length=statusSize};
        if(GlobalMemoryStatusEx(ref m))
            sb.Append(" | 系统内存占用 ").Append(m.Load).Append("% 可用 ").Append(MB((long)m.AvailPhys)).Append('/').Append(MB((long)m.TotalPhys))
              .Append(" 提交可用 ").Append(MB((long)m.AvailPage));
        if(lag>0)sb.Append(" | 界面线程延迟 ").Append(lag.ToString("0.0",CultureInfo.InvariantCulture)).Append("s");
        Info("Heartbeat",sb.ToString());
        string delta=CounterDelta();
        if(delta!="")Info("Counters",delta);
        var quiet=IsSessionQuiet;
        if(!detailed&&quiet!=null&&quiet())return;
        if(detailed||Verbose)SnapshotFromUi();
    }
    internal static string CounterDelta(){
        lock(lastCounters){
            var parts=new List<string>();
            foreach(var pair in counters.ToArray().OrderBy(x=>x.Key,StringComparer.Ordinal)){
                int before;lastCounters.TryGetValue(pair.Key,out before);
                lastCounters[pair.Key]=pair.Value;
                if(pair.Value!=before)parts.Add(pair.Key+"+"+(pair.Value-before));
            }
            return string.Join(" ",parts);
        }
    }
    internal static void CaptureIncident(string id){
        ThreadPool.QueueUserWorkItem(delegate{
            try{
                SnapshotFromUi(id+" ");
                string gpu=Gpu.Describe();
                Warn("Incident",id+(string.IsNullOrEmpty(gpu)?" GPU计数不可用":gpu));
            }catch(Exception ex){Warn("Incident",id+" 快照异常 "+ex.GetType().Name);}
        });
    }
    internal static void SnapshotFromUi(){SnapshotFromUi("");}
    static void SnapshotFromUi(string prefix){
        var d=ui;var s=Snapshot;
        if(d==null||s==null||d.HasShutdownStarted)return;
        try{
            var op=d.BeginInvoke(DispatcherPriority.Send,new Func<string>(delegate{
                try{return s();}catch(Exception ex){return "快照失败："+ex.GetType().Name;}
            }));
            if(op.Wait(TimeSpan.FromMilliseconds(1500))==DispatcherOperationStatus.Completed)Info("State",prefix+(string)op.Result);
            else{op.Abort();Warn("State",prefix+"界面线程繁忙，1.5 秒内未返回状态快照");}
        }catch(Exception ex){RateWarn("journal.snapshot",60000,"State","快照失败："+ex.Message);}
    }

    // GPU memory per process (Windows 10 1709+ performance counters). On
    // integrated graphics "Shared Usage" is ordinary system RAM.
    static class Gpu {
        static List<PerformanceCounter> shared,dedicated;
        static int age;
        static readonly object gate=new object();
        internal static string Describe(){lock(gate)return ReadUsage();}
        static string ReadUsage(){
            try{
                if(shared==null||age++%60==0)Open();
                if(shared.Count==0)return "";
                long s=0,dd=0;
                foreach(var c in shared)s+=c.RawValue;
                foreach(var c in dedicated)dd+=c.RawValue;
                return " | GPU 共享 "+MB(s)+" 专用 "+MB(dd);
            }catch(Exception){
                // Broken counter registrations: retry only occasionally.
                Close();shared=new List<PerformanceCounter>();dedicated=new List<PerformanceCounter>();
                return "";
            }
        }
        static void Open(){
            Close();
            shared=new List<PerformanceCounter>();dedicated=new List<PerformanceCounter>();
            if(!PerformanceCounterCategory.Exists("GPU Process Memory"))return;
            string prefix="pid_"+Win.CurrentProcessId+"_";
            foreach(string name in new PerformanceCounterCategory("GPU Process Memory").GetInstanceNames()){
                if(!name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
                shared.Add(new PerformanceCounter("GPU Process Memory","Shared Usage",name,true));
                dedicated.Add(new PerformanceCounter("GPU Process Memory","Dedicated Usage",name,true));
            }
        }
        static void Close(){
            if(shared!=null)foreach(var c in shared)c.Dispose();
            if(dedicated!=null)foreach(var c in dedicated)c.Dispose();
        }
    }
}
}
