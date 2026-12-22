using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DeskGrid {
// One DirectComposition tree per board. Only active groups have surfaces.
// ABI slots below refer to the original Windows 8 interfaces (not Device2).
sealed class PaneCompositor : IDisposable {
    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter,int driver,IntPtr software,int flags,IntPtr levels,int count,int sdk,out IntPtr device,out int level,out IntPtr context);
    [DllImport("dcomp.dll")] static extern int DCompositionCreateDevice(IntPtr dxgi,ref Guid iid,out IntPtr device);
    delegate int Call(IntPtr self);
    delegate int Make(IntPtr self,out IntPtr value);
    delegate int Target(IntPtr self,IntPtr hwnd,int top,out IntPtr target);
    delegate int Surface(IntPtr self,int w,int h,int format,int alpha,out IntPtr surface);
    delegate int Draw(IntPtr self,IntPtr rect,ref Guid iid,out IntPtr obj,out System.Drawing.Point offset);
    delegate int Link(IntPtr self,IntPtr other);
    delegate int Scalar(IntPtr self,float value);
    delegate int Add(IntPtr self,IntPtr child,int above,IntPtr reference);
    delegate int Cubic(IntPtr self,double at,float c,float v,float a,float jerk);
    delegate int End(IntPtr self,double at,float value);
    [StructLayout(LayoutKind.Sequential)] struct Box3 {public int X,Y,Z,Right,Bottom,Back;}
    delegate void Upload(IntPtr context,IntPtr texture,int sub,ref Box3 box,IntPtr data,int pitch,int depth);
    static T Method<T>(IntPtr p,int slot) where T:class{
        return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),slot*IntPtr.Size),typeof(T));
    }
    static void Ok(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
    static void Drop(ref IntPtr p){if(p!=IntPtr.Zero){Marshal.Release(p);p=IntPtr.Zero;}}
    static void Set(IntPtr p,int slot,IntPtr value){Ok(Method<Link>(p,slot)(p,value));}
    static void Number(IntPtr p,int slot,float value){Ok(Method<Scalar>(p,slot)(p,value));}
    IntPtr device,context,target,root;
    int active;
    internal bool CanHold{get{return active<=8;}}
    // A single texture thrashes when two adjacent groups alternate.
    // Bound the retained BGRA pixels independently of the number of groups.
    sealed class CachedPane {
        internal GroupView View;
        internal object Key;
        internal IntPtr Surface;
        internal int Pixels;
    }
    readonly System.Collections.Generic.List<CachedPane> recent=new System.Collections.Generic.List<CachedPane>();
    internal int CachedPixels{get;private set;}
    internal int Reused{get;private set;}
    void Evict(int index){
        var item=recent[index];recent.RemoveAt(index);
        CachedPixels-=item.Pixels;Drop(ref item.Surface);
    }
    internal void Forget(GroupView view){
        int i=recent.FindIndex(x=>x.View==view);
        if(i>=0)Evict(i);
    }
    readonly DispatcherTimer idle;
    internal PaneCompositor(){idle=UI.Timer(60000,Dispose);}
    internal void Warm(IntPtr hwnd){
        if(hwnd==IntPtr.Zero||device!=IntPtr.Zero||Program.SoftwareOnly)return;
        try{Init(hwnd);idle.Start();}
        catch(Exception ex){Journal.Error("DComp.Warm",ex);}
    }
    void Init(IntPtr hwnd){
        if(device!=IntPtr.Zero)return;
        IntPtr d3d=IntPtr.Zero,dxgi=IntPtr.Zero;
        try{
            int level;
            // WARP uploads the local bitmap. DWM owns playback and composition.
            Ok(D3D11CreateDevice(IntPtr.Zero,5,IntPtr.Zero,32,IntPtr.Zero,0,7,out d3d,out level,out context));
            Guid id=new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            Ok(Marshal.QueryInterface(d3d,ref id,out dxgi));
            id=new Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3");
            Ok(DCompositionCreateDevice(dxgi,ref id,out device));
            Ok(Method<Target>(device,6)(device,hwnd,1,out target));
            Ok(Method<Make>(device,7)(device,out root));
            Set(target,3,root);
        }catch{Dispose();throw;}
        finally{Drop(ref dxgi);Drop(ref d3d);}
    }
    public void Dispose(){
        idle.Stop();
        if(active!=0)return;
        if(scheduled){CompositionTarget.Rendering-=QueueFrame;scheduled=false;}
        if(batch!=null){batch.Abort();batch=null;}
        starting.Clear();stack.Clear();returning.Clear();Exchange=false;
        while(recent.Count>0)Evict(0);
        Drop(ref root);Drop(ref target);Drop(ref device);Drop(ref context);
    }
    // Publish the complete panes, including their titles, in a single
    // commit directly after the live layer has finished rendering.
    readonly System.Collections.Generic.Dictionary<IntPtr,GroupView> starting=new System.Collections.Generic.Dictionary<IntPtr,GroupView>();
    DispatcherOperation batch;
    // Explicit references avoid relying on insertion order when a previous
    // pane reverses direction during the same dispatcher turn.
    readonly System.Collections.Generic.SortedList<long,IntPtr> stack=new System.Collections.Generic.SortedList<long,IntPtr>();
    void Attach(IntPtr visual,int rank){
        long order=(long)rank<<32;
        while(stack.ContainsKey(order))order++;
        int i=0;
        while(i<stack.Count&&stack.Keys[i]<order)i++;
        IntPtr next=i<stack.Count?stack.Values[i]:IntPtr.Zero;
        IntPtr previous=i>0?stack.Values[i-1]:IntPtr.Zero;
        Ok(Method<Add>(root,16)(root,visual,previous!=IntPtr.Zero?1:0,previous!=IntPtr.Zero?previous:next));
        stack.Add(order,visual);
    }
    // Exchange all returning and departing panes in the same frame.
    // Per-pane commits could expose two translucent layers for one refresh.
    readonly System.Collections.Generic.HashSet<GroupView> returning=new System.Collections.Generic.HashSet<GroupView>();
    internal void HandOff(GroupView view){returning.Add(view);ScheduleCommit();}
    internal void CancelHandoff(GroupView view){returning.Remove(view);}
    bool scheduled;
    internal bool Exchange;
    internal bool CanPrepare{get{return active==0&&!scheduled&&batch==null&&recent.Count<8;}}
    // A visible native pane reversing direction has no live pixels to swap.
    // Replace only its clip and texture without waiting for the desktop.
    internal bool TryReverse(IntPtr visual){
        if(Exchange||batch!=null||!scheduled||returning.Count!=0||starting.Count!=1||!starting.ContainsKey(visual))return false;
        Commit();
        CompositionTarget.Rendering-=QueueFrame;scheduled=false;
        starting.Clear();
        return true;
    }
    void ScheduleCommit(){
        if(batch!=null||scheduled)return;
        scheduled=true;
        CompositionTarget.Rendering+=QueueFrame;
    }
    void QueueFrame(object sender,EventArgs args){
        CompositionTarget.Rendering-=QueueFrame;scheduled=false;
        Exchange=false;
        batch=Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Send,new Action(delegate{
            try{
                if(returning.Count!=0){
                    var finished=new System.Collections.Generic.List<GroupView>(returning);
                    foreach(var view in finished)view.ReleaseHandoff();
                }
                GroupView.CompleteLiveFrame();
                batch=null;
                Commit();
            }
            catch(Exception ex){
                batch=null;
                Journal.Error("DComp.Commit",ex);
                var failed=new System.Collections.Generic.List<GroupView>(starting.Values);
                starting.Clear();
                foreach(var view in failed)view.NativeFailed();
                return;
            }
            foreach(var pair in starting)pair.Value.NativeStarted(pair.Key);
            starting.Clear();
        }));
    }
    void Commit(){Ok(Method<Call>(device,3)(device));}
    void Paint(IntPtr surface,GroupView view,int w,int h){
        var canvas=new DrawingVisual();
        var bounds=new Rect((Point)VisualTreeHelper.GetOffset(view),view.RenderSize);
        using(var dc=canvas.RenderOpen()){
            dc.DrawRectangle(new VisualBrush(view){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=bounds,Stretch=Stretch.Fill},null,new Rect(0,0,w,h));
        }
        var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bmp.Render(canvas);
        int pitch=w*4,bytes=pitch*h;
        IntPtr data=Marshal.AllocHGlobal(bytes),surface2D=IntPtr.Zero,texture=IntPtr.Zero;
        try{
            bmp.CopyPixels(new Int32Rect(0,0,w,h),data,bytes,pitch);
            // An empty capture must never replace the live view.
            if(Marshal.ReadByte(data,(h/2)*pitch+(w/2)*4+3)==0)throw new InvalidOperationException("空白局部位图");
            var iid=new Guid("cafcb56c-6ac3-4889-bf47-9e23bbd260ec");
            System.Drawing.Point offset;
            Ok(Method<Draw>(surface,3)(surface,IntPtr.Zero,ref iid,out surface2D,out offset));
            try{
                iid=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
                Ok(Marshal.QueryInterface(surface2D,ref iid,out texture));
                var box=new Box3{X=offset.X,Y=offset.Y,Right=offset.X+w,Bottom=offset.Y+h,Back=1};
                Method<Upload>(context,48)(context,texture,0,ref box,data,pitch,0);
            }finally{
                Drop(ref texture);Drop(ref surface2D);Ok(Method<Call>(surface,4)(surface));
            }
        }finally{Marshal.FreeHGlobal(data);}
    }
    internal void Prepare(IntPtr hwnd,GroupView view){
        if(!CanPrepare||CachedPixels+Math.Ceiling(view.Width*Win.Scale)*Math.Ceiling(view.Height*Win.Scale)>4000000)return;
        Init(hwnd);
        try{
            Texture(view,(int)Math.Ceiling(view.Width*Win.Scale),(int)Math.Ceiling(view.Height*Win.Scale));
            Commit();
        }finally{if(active==0)idle.Start();}
    }
    IntPtr Texture(GroupView view,int w,int h){
        IntPtr surface=IntPtr.Zero;
        try{
            object stamp=view.SurfaceKey();
            int hit=recent.FindIndex(x=>x.View==view&&x.Key.Equals(stamp));
            if(hit>=0){
                var item=recent[hit];recent.RemoveAt(hit);recent.Add(item);
                Reused++;
                Journal.Count("DComp.Reuse");return item.Surface;
            }else{
                Forget(view);
                while(recent.Count>=8||CachedPixels+w*h>4000000)Evict(0);
                Ok(Method<Surface>(device,8)(device,w,h,87,1,out surface));
                Paint(surface,view,w,h);
                recent.Add(new CachedPane{View=view,Key=stamp,Surface=surface,Pixels=w*h});
                CachedPixels+=w*h;surface=IntPtr.Zero;
                Journal.Count("DComp.Paint");return recent[recent.Count-1].Surface;
            }
        }finally{Drop(ref surface);}
    }
    internal IntPtr Show(IntPtr hwnd,GroupView view,Point pos,bool above,double from,double to,double seconds){
        Init(hwnd);idle.Stop();
        IntPtr visual=IntPtr.Zero,clip=IntPtr.Zero,animation=IntPtr.Zero;
        try{
            int w=(int)Math.Ceiling(view.Width*Win.Scale),h=(int)Math.Ceiling(view.Height*Win.Scale);
            Ok(Method<Make>(device,7)(device,out visual));
            Set(visual,15,Texture(view,w,h));
            Number(visual,4,Program.Test?-10000:(float)Math.Round(pos.X*Win.Scale));
            Number(visual,6,(float)Math.Round(pos.Y*Win.Scale));
            Ok(Method<Make>(device,24)(device,out clip));
            Number(clip,4,0);Number(clip,8,w);
            Number(clip,above?10:6,above?h:0);
            // IDCompositionRectangleClip scalar radius setters, in device pixels.
            // The stationary corners already exist in the captured image.
            float radius=(float)(view.RollRadius*Win.Scale);
            int first=above?12:20;
            for(int slot=first;slot<first+8;slot+=2)Number(clip,slot,radius);
            Ok(Method<Make>(device,25)(device,out animation));
            float start=(float)((above?view.Height-from:from)*h/view.Height);
            float end=(float)((above?view.Height-to:to)*h/view.Height);
            // Match GroupView.Progress so a reversal starts at the current edge.
            double a=seconds*.04,d=seconds*.30,v=(end-start)/(.83*seconds);
            var segment=Method<Cubic>(animation,5);
            Ok(segment(animation,0,start,0,(float)(v/(2*a)),0));
            Ok(segment(animation,a,(float)(start+v*a/2),(float)v,0,0));
            Ok(segment(animation,seconds-d,(float)(end-v*d/2),(float)v,(float)(-v/(2*d)),0));
            Ok(Method<End>(animation,8)(animation,seconds,end));
            Set(clip,above?5:9,animation);Set(visual,13,clip);
            Attach(visual,view.StackOrder);
            ScheduleCommit();starting[visual]=view;
            active++;
            return visual;
        }catch{
            Drop(ref visual);if(active==0)Dispose();throw;
        }finally{Drop(ref clip);Drop(ref animation);}
    }
    internal void Remove(ref IntPtr visual,bool defer=false){
        if(visual==IntPtr.Zero)return;
        starting.Remove(visual);
        try{
            int index=stack.IndexOfValue(visual);
            if(index>=0){stack.RemoveAt(index);Set(root,17,visual);}
            if(defer)ScheduleCommit();else if(!scheduled&&batch==null)Commit();
        }
        catch(Exception ex){Journal.Error("DComp",ex);}
        finally{Drop(ref visual);if(--active==0)idle.Start();}
    }
}
partial class Board {
    internal readonly PaneCompositor Compositor=new PaneCompositor();
    internal bool CompositionFailed;
}
}
