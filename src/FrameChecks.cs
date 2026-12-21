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
        foreach(var g in h.S.Groups){g.Hover=true;g.X=35;g.W=450;g.H=224;}
        h.Bind();h.Desk=new Board(h);h.Running=true;
        var d=h.Desk;d.Render();d.Show();d.Lower();Drain(500);
        var v=d.Layer.Children.OfType<GroupView>().OrderByDescending(x=>h.Bins[x.Group.Tab.Id].Count).First();
        using(var watch=new System.Threading.Timer(delegate{
            using(var proc=Process.GetCurrentProcess())
                if(proc.PrivateMemorySize64>1200L*1048576)Environment.Exit(90);
        },null,0,40))
        using(var guard=Updates.VersionText=="2.4.4"?null:new RenderGuard(h)){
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
                if(n>=2)File.AppendAllText(Path.Combine(Root,"frames.txt"),(open?"open ":"close ")+string.Join(" ",gaps.Select(x=>x.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)))+Environment.NewLine);
            }
        }
        d.Close();return 0;
    }
}}
