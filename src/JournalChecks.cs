using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace DeskGrid {
static partial class Verification {
    // Share the open writer and reject invalid UTF-8 instead of replacing bad bytes.
    static string ReadJournal(){
        using(var stream=new FileStream(Journal.CurrentFile,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var reader=new StreamReader(stream,new UTF8Encoding(false,true),false))return reader.ReadToEnd();
    }
    sealed class UnprintableException:Exception {
        public override string ToString(){throw new InvalidOperationException();}
    }
    static void JournalChecks(){
        int start=0,count=0;
        for(int i=0;i<12;i++)Check(!Board.PaintBurst(i*16,ref start,ref count),"ordinary paints pass through");
        for(int i=0;i<5;i++)Check(Board.PaintBurst(500+i*6,ref start,ref count)==(i==4),"merge only burst tail");
        Check(!Board.PaintBurst(600,ref start,ref count)&&SurfaceHistory.SurfaceRatio(1379,66,19)&&
            !SurfaceHistory.SurfaceRatio(512,6,19),"reset paint window and reject unrelated growth");
        Check(SurfaceHistory.Suspect(13526,-10,716,19,788).Contains("图形资源")&&
            SurfaceHistory.Suspect(512,460,0,19,1200).Contains("托管堆")&&
            SurfaceHistory.Suspect(512,0,0,19,1200).Contains("非托管")&&
            SurfaceHistory.Suspect(0,0,0,19,200).Contains("系统提交")&&
            SurfaceHistory.Suspect(0,0,0,19,3000).Contains("证据不足"),"incident attribution distinguishes five evidence patterns");
        Check(SurfaceHistory.Matches(14315-789,807-91,19)&&SurfaceHistory.Matches(44890-38529,2400-2071,19)&&
            !SurfaceHistory.Matches(500,2,19)&&!SurfaceHistory.Matches(420,100,19)&&!SurfaceHistory.Matches(300,16,19),
            "surface growth matches historical GDI slope and ignores unrelated allocations");
        Check(!RenderGuard.Excess(789,91)&&!RenderGuard.Excess(1257,186)&&
            RenderGuard.Excess(1600,160)&&RenderGuard.Excess(14315,807)&&RenderGuard.Excess(4096,0),
            "render guard detects excessive private commit with or without GDI metrics");
        Check(!RenderGuard.Settling(0,1000,100)&&RenderGuard.Settling(1000,1199,100)&&
            !RenderGuard.Settling(1000,1200,100),"render guard settles for two seconds after restoring default mode");
        string checks=Path.Combine(Path.GetDirectoryName(Win.Exe),"checks");
        Check(Program.Test&&Path.GetDirectoryName(Root)==checks&&Path.GetFileName(Root).StartsWith("run-")&&
            Journal.Running&&Journal.Folder==Path.Combine(Root,"Logs"),"journal runs in the private verification profile");
        Journal.Info("Verify","中文落盘：悬停展开与毛玻璃");
        Check(Journal.Flush(2000)&&Path.GetDirectoryName(Journal.CurrentFile)==Journal.Folder&&
            ReadJournal().Contains("中文落盘：悬停展开与毛玻璃"),"writer flushes a readable UTF-8 Chinese message under Logs");

        Journal.CounterDelta();
        Parallel.For(0,64,i=>Journal.Count("Verify.Events"));
        Check(Journal.CounterDelta()=="Verify.Events+64"&&Journal.CounterDelta()=="","concurrent event counts are reported once");
        Journal.Count("Verify.Events");
        Check(Journal.CounterDelta()=="Verify.Events+1","counters report the increment since the previous sample");

        for(int i=0;i<4;i++)Journal.Rate("verify.rate",200,"VerifyRate","短时间重复");
        Thread.Sleep(230);
        Journal.Rate("verify.rate",200,"VerifyRate","再次放行");
        Parallel.For(0,32,i=>Journal.Rate("verify.parallel",60000,"VerifyParallel","并发节流"));
        Check(Journal.Flush(2000),"rate records reach the writer");
        var lines=ReadJournal().Split('\n');
        var rate=lines.Where(s=>s.Contains("VerifyRate：")).ToArray();
        Check(rate.Length==2&&rate[0].Contains("短时间重复")&&rate[1].Contains("再次放行")&&rate[1].Contains("省略 3 条"),
            "one record per interval and the next reports exactly three omissions");
        Check(lines.Count(s=>s.Contains("VerifyParallel："))==1,"concurrent callers share a single rate window");

        Journal.Error("VerifyException",new UnprintableException());
        Journal.Info("Verify","致命错误前的记录");
        Journal.Fatal("Verify","同步写入测试");
        string text=ReadJournal();
        int before=text.IndexOf("致命错误前的记录",StringComparison.Ordinal);
        Check(before>=0&&text.IndexOf("同步写入测试",StringComparison.Ordinal)>before,
            "fatal returns after preceding records and its own message are flushed in order");
        Check(text.Contains("VerifyException："),"a failing exception formatter cannot interrupt logging");
    }
    static void JournalStateChecks(Hub h){
        string board=h.Desk.DiagnosticState(),hub=h.DiagnosticState();
        Check(!string.IsNullOrWhiteSpace(board)&&board.Contains("分组视图=5")&&hub.Contains(board),
            "live board and hub diagnostics include the five group views");
        // Exercise the heartbeat's dispatcher path without starting a timer.
        Journal.Snapshot=delegate{h.Desk.Dispatcher.VerifyAccess();return h.DiagnosticState();};
        try{
            var pending=Task.Run((Action)Journal.SnapshotFromUi);
            var watch=Stopwatch.StartNew();
            while(!pending.IsCompleted&&watch.ElapsedMilliseconds<2000)Drain(15);
            Check(pending.Status==TaskStatus.RanToCompletion&&Journal.Flush(2000)&&ReadJournal().Contains("State：运行=True"),
                "background snapshot request reads WPF state on its dispatcher");
        }finally{Journal.Snapshot=null;}
    }
    static void JournalFileChecks(){
        string first=Journal.CurrentFile;
        string block=new string('x',65536);
        for(long i=0;i<Journal.MaxFileBytes;i+=block.Length)Journal.Info("VerifyVolume",block);
        Journal.Info("VerifyVolume","下一卷");
        Check(Journal.Flush(2000)&&new FileInfo(first).Length>=Journal.MaxFileBytes&&
            Journal.CurrentFile==Path.ChangeExtension(first,null)+"-1.log"&&ReadJournal().Contains("下一卷"),
            "exceeding the actual 4 MB threshold rolls into -1.log");
        Journal.Stop("结束落盘测试");
        Journal.Info("Verify","停止后写入");
        Journal.Fatal("Verify","停止后的致命记录");
        string text=ReadJournal();
        Check(!Journal.Running&&text.Contains("结束落盘测试")&&text.Contains("停止后写入")&&text.Contains("停止后的致命记录"),
            "stop drains queued records and late writes respect the current volume");

        string quiet=Path.Combine(Root,"Logs","quiet.txt");
        File.WriteAllText(quiet,"");
        try{
            Journal.Start(Dispatcher.CurrentDispatcher,false);
            Journal.Debug("Verify","静默时的调试记录");
            Journal.RateWarn("verify.quiet",1000,"Verify","静默时的警告");
            Check(Journal.Flush(2000)&&!ReadJournal().Contains("静默时的调试记录")&&ReadJournal().Contains("静默时的警告"),
                "quiet.txt disables debug logging but keeps warnings after restart");
        }finally{File.Delete(quiet);}
    }
}
}
