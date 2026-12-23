using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace DeskGrid {
// Bounded history for the seconds before a spike. No pixel data, file paths,
// external process handles or memory contents are collected.
sealed class SurfaceHistory {
    struct Point {
        internal int Time,Position,Size,Paint,Open,Close,Build,Alloc,Release,Native,Render,Region;
        internal long Available;
        internal long Private,Managed;
        internal uint Gdi;
    }
    readonly Point[] ring=new Point[24];
    int next,count;
    internal void Clear(){next=0;count=0;}
    internal static bool Matches(long delta,long objects,int surface){
        return objects>=12&&delta>=384&&SurfaceRatio(delta,objects,surface);
    }
    internal static bool SurfaceRatio(long delta,long objects,int surface){
        if(surface<1||objects<=0)return false;
        long expected=objects*surface;
        return delta*10>=expected*8&&delta*10<=expected*12;
    }
    internal bool Record(Board d,long mb,uint gdi){
        if(d==null)return false;
        var p=new Point{Time=Environment.TickCount,Private=mb,Managed=GC.GetTotalMemory(false)>>20,Gdi=gdi,
            Available=Journal.AvailableCommit(),Open=Journal.Total("Roll.Open"),Close=Journal.Total("Roll.Close"),
            Build=Journal.Total("Frost.BuildPane"),Alloc=Journal.Total("BitmapCache.Alloc"),Release=Journal.Total("BitmapCache.Release"),
            Native=Journal.Total("DComp.Start"),Render=Journal.Total("Board.Render"),Region=Journal.Total("Area.SetRegion"),
            Position=d.PositionEvents,Size=d.ResizeEvents,Paint=d.PaintEvents};
        bool rising=false;
        if(count>=4&&mb>=960){
            var prev=ring[(next+ring.Length-4)%ring.Length];
            rising=prev.Gdi!=0&&unchecked((uint)(p.Time-prev.Time))<=1800&&
                p.Managed-prev.Managed<64&&Matches(mb-prev.Private,(long)gdi-prev.Gdi,d.SurfaceMiB);
        }
        if(!rising&&count>0&&mb>=512){
            var prev=Ago(0);
            long objects=(long)gdi-prev.Gdi,delta=mb-prev.Private;
            rising=prev.Gdi>0&&unchecked((uint)(p.Time-prev.Time))<=600&&
                p.Paint-prev.Paint>=4&&p.Managed-prev.Managed<32&&objects>=6&&delta>=128&&
                SurfaceRatio(delta,objects,d.SurfaceMiB);
        }
        ring[next]=p;next=(next+1)%ring.Length;
        count=Math.Min(count+1,ring.Length);
        return rising;
    }
    Point Ago(int n){return ring[(next+ring.Length-1-n)%ring.Length];}
    internal static string Suspect(long delta,long managed,long gdi,int surface,long available){
        if(delta>=128&&managed>=delta*6/10)return "托管堆增长占主导";
        if(managed<64&&Matches(delta,gdi,surface))return "疑似窗口大小的图形资源累积，需对照区段及缓存计数";
        if(delta>=256&&managed<delta/3)return "非托管提交增长，尚不能定位到具体模块";
        if(available>=0&&available<512)return "系统提交余量低，未观察到本进程同期显著增长";
        return "证据不足，检查异常栈和后续采样";
    }
    internal bool Jump(){
        if(count<2)return false;
        var p=Ago(0);var b=Ago(Math.Min(count-1,4));
        return p.Private>=768&&p.Private-b.Private>=384;
    }
    internal void Report(int surface,string id="test"){
        if(count==0)return;
        var p=Ago(0);var b=Ago(count-1);
        for(int i=1;i<count;i++)if(Ago(i).Private<b.Private)b=Ago(i);
        long delta=p.Private-b.Private,managed=p.Managed-b.Managed,gdi=(long)p.Gdi-b.Gdi;
        Journal.Warn("Incident",id+" 初判="+Suspect(delta,managed,gdi,surface,p.Available)+
            " 观察期="+unchecked((uint)(p.Time-b.Time))+"ms 私有增量="+delta+"MiB 托管增量="+managed+
            "MiB GDI增量="+gdi+" 单窗口约="+surface+"MiB 每新增GDI平均MiB="+
            (gdi>0?((double)delta/gdi).ToString("F2"):"不可用")+" 可用提交MiB="+p.Available+
            " 展开/收起="+(p.Open-b.Open)+"/"+(p.Close-b.Close)+" 原生动画="+(p.Native-b.Native)+
            " 动画缓存分配/释放="+(p.Alloc-b.Alloc)+"/"+(p.Release-b.Release)+
            " 毛玻璃构建="+(p.Build-b.Build)+" 分区重绘="+(p.Render-b.Render)+" 区域设置="+(p.Region-b.Region)+
            " 位置/尺寸/绘制消息="+(p.Position-b.Position)+"/"+(p.Size-b.Size)+"/"+(p.Paint-b.Paint));
        var sb=new StringBuilder(id+" 触发前 相对ms/私有MiB/托管MiB/GDI/可用提交MiB/位置/大小/绘制/展开/收起/分配/释放/原生动画/重绘");
        for(int i=count-1;i>=0;i--){
            var s=Ago(i);
            sb.AppendFormat(" {0}/{1}/{2}/{3}/{4}/{5}/{6}/{7}/{8}/{9}/{10}/{11}/{12}/{13}",
                unchecked(s.Time-p.Time),s.Private,s.Managed,s.Gdi,s.Available,s.Position,s.Size,s.Paint,s.Open,s.Close,s.Alloc,s.Release,s.Native,s.Render);
        }
        Journal.Warn("Surface",sb.ToString());
    }
    // x64 MEMORY_BASIC_INFORMATION. Query address range metadata only.
    [StructLayout(LayoutKind.Sequential)] struct Range {
        internal IntPtr Start,Allocation;
        internal uint InitialProtect,Padding;
        internal UIntPtr Length;
        internal uint State,Protect,Type,Reserved;
    }
    [DllImport("kernel32.dll")]static extern UIntPtr VirtualQuery(IntPtr address,out Range info,UIntPtr size);
    internal static void Describe(int surface,string id="test"){
        int blocks=0,mapped=0,large=0;
        long cursor=0,total=0;
        var size=(UIntPtr)Marshal.SizeOf(typeof(Range));
        var clock=Stopwatch.StartNew();
        Range info;
        while(blocks<60000&&clock.ElapsedMilliseconds<60&&VirtualQuery(new IntPtr(cursor),out info,size)!=UIntPtr.Zero){
            long length=(long)info.Length.ToUInt64();
            long end=info.Start.ToInt64()+length;
            if(end<=cursor)break;
            cursor=end;blocks++;
            if(info.State!=0x1000)continue;
            long mib=(length+524288)>>20;
            if(surface>0&&Math.Abs(mib-surface)<=1){
                total+=length;
                if(info.Type==0x40000)mapped++;
                if(info.Type==0x20000)large++;
            }
        }
        Journal.Warn("Surface",id+" 接近窗口大小的提交区段 私有="+large+" 映射="+mapped+" 总量="+(total>>20)+"MiB 扫描区段="+blocks+" 用时="+clock.ElapsedMilliseconds+"ms 限额截断="+(blocks>=60000||clock.ElapsedMilliseconds>=60));
    }
}
}
