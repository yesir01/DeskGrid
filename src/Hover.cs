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
    internal void RecoverHover(){
        FinishStalledRoll(RollSeconds);
        if(!Hover||head==null||blocked||board.Moving||IsMouseCaptureWithin)return;
        if(IsMouseOver&&!expanded)RequestHover();
        else if(!IsMouseOver&&expanded&&(leave==null||!leave.IsEnabled))ScheduleHoverClose();
    }
    int CloseMs{get{return b.HoverCloseMs??app.S.HoverCloseMs;}}
    void CancelHoverClose(){
        deferredClose=false;
        if(leave!=null)leave.Stop();
    }
    bool ReadyToClose(){
        if(!Hover||!expanded||blocked||IsMouseOver||!IsLoaded)return false;
        deferredClose=board.Moving||IsMouseCaptureWithin;
        return !deferredClose;
    }
    void CloseHover(){
        Journal.Debug("Hover",LogName+" 鼠标已移开，收起");
        if(IsKeyboardFocusWithin)board.Focus();
        Roll(false);
    }
    void ScheduleHoverClose(){
        CancelHoverClose();
        if(!ReadyToClose())return;
        // Zero must fold in the leave event itself, without queuing a dispatcher tick.
        if(CloseMs==0){CloseHover();return;}
        if(leave==null){
            leave=new DispatcherTimer(DispatcherPriority.Input);
            leave.Tick+=delegate{
                leave.Stop();
                if(ReadyToClose())CloseHover();
            };
        }
        leave.Interval=TimeSpan.FromMilliseconds(CloseMs);
        leave.Start();
    }
    internal void ResumeHoverClose(){
        if(deferredClose)ScheduleHoverClose();
    }
    internal void TimingChanged(){
        if(leave!=null&&leave.IsEnabled)ScheduleHoverClose();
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
    public static FrameworkElement Global(Hub app){
        State s=app.S;
        var input=Field(s.HoverCloseMs);
        var hint=UI.Text("0 表示立即收起",12,UI.Muted);
        Action restore=delegate{input.Text=s.HoverCloseMs.ToString();input.SelectAll();};
        input.TextChanged+=delegate{
            int ms;bool valid=Read(input.Text,out ms);
            hint.Text=valid?"0 表示立即收起":"请输入 0 到 60000 的整数";
            hint.Foreground=UI.Paint(valid?UI.Muted:"#B53432");
            if(!valid||s.HoverCloseMs==ms)return;
            s.HoverCloseMs=ms;app.Save();
            if(app.Desk!=null)foreach(var v in app.Desk.Layer.Children.OfType<GroupView>())
                if(!v.Group.HoverCloseMs.HasValue)v.TimingChanged();
        };
        input.LostKeyboardFocus+=delegate{input.Text=s.HoverCloseMs.ToString();};
        input.PreviewKeyDown+=delegate(object o,KeyEventArgs e){
            if(e.Key==Key.Enter){restore();e.Handled=true;}
        };
        var reset=UI.Btn("恢复默认",delegate{input.Text="0";});
        return UI.Dock(UI.Row(UI.Text("移开收起延迟").Margin(0,0,12),input,UI.Text("毫秒",12,UI.Muted).Margin(8,0,14)),
            hint,reset);
    }
    public static MenuItem AddMenu(ContextMenu menu,Hub app,Box b){
        int global=app.S.HoverCloseMs;
        int? local=b.HoverCloseMs;
        var timing=UI.Item(menu,"移开收起延迟");
        Action<int?> set=ms=>{b.HoverCloseMs=ms;app.Changed();};
        UI.Item(timing,"跟随全局（"+Label(global)+"）",()=>set(null),!local.HasValue);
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
