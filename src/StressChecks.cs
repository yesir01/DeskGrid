using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Windows.Input;
using System.Runtime.InteropServices;
namespace DeskGrid {
static partial class Verification {
    [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr p,uint f);
    static int Stress(){
        var path=Path.Combine(Root,"stress.txt");
        try{
            using(var p=Process.GetCurrentProcess())
            using(var watch=new System.Threading.Timer(delegate{
                using(var proc=Process.GetCurrentProcess())
                    if(proc.PrivateMemorySize64>1200L*1048576||GetGuiResources(proc.Handle,0)>600)Environment.Exit(90);
            },null,0,40)){
                var h=new Hub{S=State.Initial(Win.Work),Roots=new string[0]};
                int top=35;
                foreach(var g in h.S.Groups){g.Hover=true;g.X=35;g.Y=top;top+=44;}
                h.Bind();h.Desk=new Board(h);h.Running=true;
                var d=h.Desk;d.Render();d.Show();d.Lower();Drain(400);
                using(var guard=new RenderGuard(h,false)){
                    guard.Observe(789,91);Drain(50);
                    if(Program.SoftwareOnly)throw new Exception("false alarm");
                    var history=new SurfaceHistory();
                    for(int i=0;i<4;i++)history.Record(d,550,80);
                    int objects=Math.Max(12,(int)Math.Ceiling(460.0/Math.Max(1,d.SurfaceMiB)));
                    long commit=550L+objects*d.SurfaceMiB;
                    bool rising=history.Record(d,commit,(uint)(80+objects));
                    if(!rising)throw new Exception("missing growth signature");
                    history.Clear();
                    if(history.Record(d,commit,(uint)(80+objects)))throw new Exception("history not cleared");
                    history.Report(d.SurfaceMiB);SurfaceHistory.Describe(d.SurfaceMiB);
                    guard.Observe(commit,(uint)(80+objects),rising);Drain(400);
                    var target=System.Windows.Interop.HwndSource.FromHwnd(d.Handle).CompositionTarget;
                    if(target.RenderMode!=System.Windows.Interop.RenderMode.SoftwareOnly||!d.SoftwareSurface||Program.SoftwareOnly||!h.Running)throw new Exception("fallback failed");
                    if(d.Layer.Children.OfType<GroupView>().Any(v=>v.CacheMode!=null))throw new Exception("bitmap cache retained in software surface mode");
                    if(Frost.Acrylic(new System.Windows.Window()))throw new Exception("acrylic enabled alongside layered board");
                    var pane=d.Layer.Children.OfType<GroupView>().First();
                    pane.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
                    Drain(480);
                    if(!pane.HoverOpen||pane.InTransition||pane.Height<=Box.HeaderHeight||pane.Clip!=null||pane.CacheMode!=null)throw new Exception("hover expand failed in software surface mode");
                    pane.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent});
                    Drain(1100);
                    if(pane.HoverOpen||pane.InTransition||pane.Height!=Box.HeaderHeight)throw new Exception("hover close failed in software surface mode");
                    var hit=d.HoverTarget(pane.TranslatePoint(new System.Windows.Point(22,20),d.Layer));
                    if(hit!=pane)throw new Exception("header hit test failed");
                    pane.RecoverHover(true);Drain(550);
                    if(!pane.HoverOpen||pane.Height<=Box.HeaderHeight)throw new Exception("lost enter recovery failed");
                    pane.RecoverHover(false);Drain(1200);
                    if(pane.HoverOpen)throw new Exception("lost leave recovery failed");
                    var popup=new System.Windows.Window{ShowActivated=false,ShowInTaskbar=false,Width=80,Height=80,Opacity=0};
                    popup.Show();
                    for(int i=0;i<20;i++)guard.Observe(548,79);
                    Drain(150);
                    if(!d.SoftwareSurface)throw new Exception("restored while secondary window visible");
                    popup.Close();
                    for(int i=0;i<20;i++)guard.Observe(548,79);
                    Drain(400);
                    if(target.RenderMode!=System.Windows.Interop.RenderMode.Default||d.SoftwareSurface)throw new Exception("acceleration did not recover");
                    guard.Observe(1050,99,true);Drain(400);
                    for(int i=0;i<119;i++)guard.Observe(548,79);
                    Drain(150);
                    if(!d.SoftwareSurface)throw new Exception("rebound cooldown ignored");
                    guard.Observe(548,79);Drain(400);
                    if(d.SoftwareSurface)throw new Exception("software mode stuck after transient rebound");
                    guard.Observe(1050,99,true);Drain(400);
                    for(int i=0;i<1300;i++)guard.Observe(548,79);
                    Drain(400);
                    if(!d.SoftwareSurface)throw new Exception("repeated acceleration retry");
                }
                using(var monitor=new RenderGuard(h)){
                    Drain(500);
                    monitor.NoteException(new OutOfMemoryException("verification"));
                    string id=monitor.IncidentId;
                    Drain(1800);
                    if(!Journal.Flush(1500))throw new Exception("incident not flushed");
                    string log=ReadJournal();
                    foreach(var label in new[]{"渲染异常","开始","初判","触发前","接近窗口大小","跟踪"})
                        if(!log.Contains(id+" "+label))throw new Exception("missing "+label);
                }
                var views=d.Layer.Children.OfType<GroupView>().Take(3).ToArray();
                if(views.Length!=3)throw new Exception("missing groups");
                var cover=new System.Windows.Window{ShowActivated=false,ShowInTaskbar=false,WindowStyle=System.Windows.WindowStyle.None,ResizeMode=System.Windows.ResizeMode.NoResize,Left=d.Left,Top=d.Top,Width=d.Width,Height=d.Height,Background=System.Windows.Media.Brushes.SlateGray};
                int opened=0;
                for(int n=0;n<15;n++){
                    foreach(var v in views){
                        v.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent});
                        if(v.HoverOpen)opened++;
                        Drain(n%3==0?330:32);
                        v.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent});
                    }
                    cover.Show();
                    var hwnd=new System.Windows.Interop.WindowInteropHelper(cover).Handle;
                    var above=GetWindow(d.Handle,3);
                    if(above!=hwnd)Win.SetWindowPos(hwnd,above,0,0,0,0,19);
                    Drain(450);
                    if(ZRank(hwnd)>=ZRank(d.Handle))throw new Exception("cover not above board");
                    cover.Hide();Drain(120);p.Refresh();
                    File.AppendAllText(path,n+" "+System.Windows.Media.RenderOptions.ProcessRenderMode+" opened="+opened+" MB="+(p.PrivateMemorySize64>>20)+" GDI="+GetGuiResources(p.Handle,0)+Environment.NewLine);
                }
                Drain(5000);cover.Close();
                using(var guard=new RenderGuard(h,false)){
                    guard.Observe(14315,807);Drain(300);
                    guard.Observe(17017,949);Drain(300);
                    if(h.Running||d.IsVisible)throw new Exception("pause failed");
                    File.AppendAllText(path,"PASS pause after continued pressure"+Environment.NewLine);
                }
                d.Close();return opened==45?0:3;
            }
        }catch(Exception ex){File.AppendAllText(path,ex.ToString());return 4;}
    }
}}
