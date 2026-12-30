using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace DeskGrid {
partial class GroupView {
    bool deferredClose,manualClose;
    void RequestHover(){
        if(!Hover||head==null)return;
        if(manualClose||blocked||board.DraggingGroups||board.Sizing!=null){
            Journal.Rate("hover.skip."+b.Id,3000,"Hover",LogName+" 暂不展开："+(manualClose?"本次已手动收起 ":"")+
                (blocked?"菜单打开中 ":"")+(board.DraggingGroups?"正在拖动分组 ":"")+(board.Sizing!=null?"正在调整尺寸":""));
            return;
        }
        CancelHoverClose();
        if(!expanded){
            Journal.Debug("Hover",LogName+" 请求展开");
            Roll(true);
        }
    }
    // A native shell menu pumps dispatcher messages without a WPF ContextMenu.
    internal bool MenuOpen{get{return nativeMenuOpen||activeMenu!=null&&activeMenu.IsOpen;}}
    internal void CheckHoverHealth(){
        FinishStalledRoll(RollSeconds);
        if(blocked&&!MenuOpen){activeMenu=null;HoverMenu(false);}
    }
    internal void NormalizeAfterWake(){
        CancelBand();
        if(!MenuOpen){activeMenu=null;blocked=false;}
        manualClose=false;CancelHoverClose();
        ReleaseHandoff();StopRoll();
        if(Composing)EndComposition();
        if(CacheMode!=null)ReleasePane();
        board.Compositor.Forget(this);
        Opacity=1;Clip=null;
        // An interrupted upward close still has the expanded pane's origin.
        if(Hover&&(!expanded||!IsMouseOver))Expand(false);
        else{
            Height=Folded?Box.HeaderHeight:b.H;
            TitleLayout();Canvas.SetTop(this,ScreenTop-board.Bounds.Y);UpdateMaterial();
        }
        InvalidateVisual();
    }
    internal void RecoverHover(bool? hit=null){
        if(!Hover||head==null||blocked||board.Moving||IsMouseCaptureWithin)return;
        bool over=hit??IsMouseOver;
        if(!over)manualClose=false;
        if(over){if(!expanded||deferredClose||(leave!=null&&leave.IsEnabled))RequestHover();}
        else if(expanded&&(leave==null||!leave.IsEnabled))ScheduleHoverClose(hit==false);
    }
    int CloseMs{get{return b.HoverCloseMs??app.S.HoverCloseMs;}}
    void CancelHoverClose(){
        deferredClose=false;
        if(leave!=null)leave.Stop();
    }
    bool ReadyToClose(bool outside=false){
        if(!Hover||!expanded||blocked||(!outside&&IsMouseOver)||!IsLoaded)return false;
        deferredClose=board.Moving||IsMouseCaptureWithin;
        return !deferredClose;
    }
    void CloseHover(){
        Journal.Debug("Hover",LogName+" 鼠标已移开，收起");
        if(IsKeyboardFocusWithin)board.Focus();
        Roll(false);
    }
    void ScheduleHoverClose(bool outside=false){
        CancelHoverClose();
        if(!ReadyToClose(outside))return;
        // Zero must fold in the leave event itself, without queuing a dispatcher tick.
        if(CloseMs==0){CloseHover();return;}
        if(leave==null){
            leave=new DispatcherTimer(DispatcherPriority.Input);
            leave.Tick+=delegate{
                leave.Stop();
                GroupView target;
                if(IsLoaded&&board.TryCurrentHoverTarget(out target)&&target!=this&&ReadyToClose(true))CloseHover();
            };
        }
        leave.Interval=TimeSpan.FromMilliseconds(CloseMs);
        leave.Start();
    }
    internal void ResumeHoverClose(){
        if(deferredClose)ScheduleHoverClose();
    }
    internal void HoverMenu(bool open){
        blocked=open;UpdateHeader();
        if(open)CancelHoverClose();else ScheduleHoverClose();
    }
}

static class HoverSettings {
    static string Label(int ms){return ms==0?"立即收起":ms+" 毫秒";}
    static bool Read(string text,out int ms){
        return int.TryParse(text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out ms)&&ms<=State.MaxHoverCloseMs;
    }
    static TextBox Field(int ms){
        return new TextBox{Name="HoverCloseMs",Width=90,Text=ms.ToString(),TextAlignment=TextAlignment.Right,
            VerticalContentAlignment=VerticalAlignment.Center,ToolTip="输入 0 到 60000 之间的整数，1000 毫秒等于 1 秒"};
    }
    public static MenuItem AddMenu(ContextMenu menu,Hub app,Box b){
        int global=app.S.HoverCloseMs;
        int? local=b.HoverCloseMs;
        var timing=UI.Item(menu,"移开收起延迟");
        Action<int?> set=ms=>{b.HoverCloseMs=ms;app.Changed();};
        UI.Item(timing,"默认（"+Label(global)+"）",()=>set(null),!local.HasValue);
        UI.Item(timing,"立即收起",()=>set(0),local==0);
        UI.Item(timing,local>0?"自定义（"+Label(local.Value)+"）…":"自定义…",delegate{
            var input=Field(local??global);
            input.Loaded+=delegate{input.Focus();input.SelectAll();};
            var hint=UI.Para("输入 0 到 60000 之间的整数。0 表示立即收起，1000 表示等待 1 秒。");
            int value=0;
            var content=UI.Stack(UI.Row(UI.Text("移开后等待").Margin(0,0,12),input,UI.Text("毫秒").Margin(8)),hint.Margin(0,12));
            if(UI.Dialog("此分组的收起延迟",content,delegate{
                if(Read(input.Text,out value))return true;
                hint.Foreground=UI.Paint("#B53432");input.Focus();input.SelectAll();return false;
            }))set(value);
        },local>0);
        return timing;
    }
}
}
