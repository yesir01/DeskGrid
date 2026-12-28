using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Media;
namespace DeskGrid {
static partial class Verification {
    static int Frames(){
        string data=Path.Combine(Root,"Items");
        AddFiles(data,Enumerable.Range(1,22).Select(i=>"Item"+i+".txt").ToArray());
        var h=new Hub{S=State.Initial(Win.Work),Roots=new[]{data}};
        h.Files=Entry.Read(data,true).ToList();
        bool software=Environment.GetEnvironmentVariable("DESKGRID_SW_FRAMES")=="1";
        int row=0;
        foreach(var g in h.S.Groups){
            g.Hover=true;g.X=35;g.W=450;g.H=224;
            if(software){g.X+=row*45;g.Y=35+row++*44;g.Glass=true;}
        }
        h.Bind();h.Desk=new Board(h);h.Running=true;
        var d=h.Desk;d.Render();d.Show();d.Lower();Drain(500);
        var v=d.Layer.Children.OfType<GroupView>().OrderByDescending(x=>h.Bins[x.Group.Tab.Id].Count).First();
        using(var watch=new System.Threading.Timer(delegate{
            using(var proc=Process.GetCurrentProcess())
                if(proc.PrivateMemorySize64>1200L*1048576)Environment.Exit(90);
        },null,0,40))
        using(var guard=Updates.VersionText=="2.4.4"?null:new RenderGuard(h,!software)){
            if(software){
                if(!guard.Fallback())return 6;
                Drain(350);
                var panes=d.Layer.Children.OfType<GroupView>().ToArray();
                var times=new System.Collections.Generic.List<long>();
                int peak=0;
                for(int pass=0;pass<8;pass++){
                    foreach(var pane in panes.Where(x=>x!=v)){
                        pane.RecoverHover(true);Drain(45);pane.RecoverHover(false);
                        peak=Math.Max(peak,panes.Count(x=>x.InTransition));
                    }
                    var clock=Stopwatch.StartNew();
                    v.RecoverHover(true);
                    while(v.InTransition&&clock.ElapsedMilliseconds<1500)Drain(10);
                    times.Add(clock.ElapsedMilliseconds);
                    if(!v.HoverOpen||v.InTransition)return 7;
                    v.RecoverHover(false);Drain(500);
                }
                File.WriteAllText(Path.Combine(Root,"sweep.txt"),"peak="+peak+" ms="+string.Join(",",times));
                if(peak>1||times.OrderBy(t=>t).ElementAt(4)>400||times.Max()>600)return 8;
            }
            var samples=new System.Collections.Generic.List<double>();
            for(int n=0;n<26;n++){
                bool open=n%2==0;
                TimeSpan prev=TimeSpan.Zero;
                var gaps=new System.Collections.Generic.List<double>();
                EventHandler handler=delegate(object sender,EventArgs e){
                    if(!v.InTransition)return;
                    var t=((RenderingEventArgs)e).RenderingTime;
                    if(prev!=TimeSpan.Zero&&t>prev)gaps.Add((t-prev).TotalMilliseconds);
                    prev=t;
                };
                CompositionTarget.Rendering+=handler;
                v.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=open?Mouse.MouseEnterEvent:Mouse.MouseLeaveEvent});
                Drain(450);
                CompositionTarget.Rendering-=handler;
                if(v.InTransition||v.HoverOpen!=open||gaps.Count==0)return 5;
                if(n>=2)samples.AddRange(gaps);
                if(n>=2)File.AppendAllText(Path.Combine(Root,"frames.txt"),(open?"open ":"close ")+string.Join(" ",gaps.Select(x=>x.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)))+Environment.NewLine);
                if(n==25&&samples.Average()>(software?65:40))return 9;
            }
        }
        d.Close();return 0;
    }
}}
