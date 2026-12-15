using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace DeskGrid {
static class Editor {
    public static UIElement Field(string label,UIElement input){return UI.Stack(UI.Text(label,12,UI.Muted).Margin(0,6,0,6),input).Margin(0,0,0,7);}
    public static void RuleDialog(Hub a,Rule rule){
        var boxes=a.S.Manual.ToList();
        var kind=UI.Choice(Rule.Kinds,Array.IndexOf(Rule.Kinds,rule.Kind));
        var edit=new TextBox{Text=rule.Value,MaxLength=500};
        var note=UI.Para("");
        Action update=delegate{
            edit.IsEnabled=kind.SelectedIndex!=2&&kind.SelectedIndex!=6;
            note.Text=new[]{"多种后缀用逗号分隔，如 pdf, docx, txt。","支持关键词和通配符，如 截图*, *报告*.pdf。","匹配桌面上的所有文件夹。","按最后修改时间匹配。填 0 仅包含今天。","按创建时间匹配。填 0 仅包含今天。","按完整路径或 .lnk 快捷方式指向的位置匹配。","匹配所有尚未被前面规则接收的项目。"}[kind.SelectedIndex];
        };
        kind.SelectionChanged+=delegate{update();};update();
        var target=UI.Choice(boxes.Select(t=>a.S.Label(t)),Math.Max(0,boxes.FindIndex(t=>t.Id==rule.To)));
        var enabled=UI.Check("启用这条规则",rule.Enabled);
        var content=UI.Stack(Field("匹配方式",kind),Field("条件",edit),note,Field("移入分组",target),enabled);
        UI.Dialog(a.S.Rules.Contains(rule)?"编辑规则":"新建规则",content,delegate{
            int value;
            if(edit.IsEnabled&&string.IsNullOrWhiteSpace(edit.Text)){UI.Error("请填写匹配条件。");return false;}
            if((kind.SelectedIndex==3||kind.SelectedIndex==4)&&(!int.TryParse(edit.Text,out value)||value<0)){UI.Error("请输入非负整数天数。");return false;}
            rule.Kind=Rule.Kinds[kind.SelectedIndex];rule.Value=edit.IsEnabled?edit.Text.Trim():"";rule.To=boxes[target.SelectedIndex].Id;
            rule.Enabled=enabled.IsChecked==true;if(!a.S.Rules.Contains(rule))a.S.Rules.Add(rule);a.Changed();return true;
        },a.Settings,465,"保存规则");
    }
    public static void Privacy(Hub a){
        var s=a.S;
        var label=UI.Check("分组与标签名称",s.HideTitle);
        var image=UI.Check("文件图标",s.HidePicture);
        var name=UI.Check("文件名称",s.HideName);
        var mode=UI.Choice(new[]{"单击分组后显示，离开桌面时遮罩","鼠标悬停时显示此分组","始终遮罩，需手动关闭隐私模式"},s.RevealMode);
        UI.Dialog("隐私遮罩",UI.Stack(UI.Para("需要隐藏的内容"),label,image,name,Field("临时显示方式",mode),UI.Para("单独设置的私密分组也使用此设置。遮罩仅用于屏幕显示，不提供文件访问保护。")),delegate{
            if(label.IsChecked!=true&&image.IsChecked!=true&&name.IsChecked!=true){UI.Error("请至少勾选一项。");return false;}
            s.HideTitle=label.IsChecked==true;s.HidePicture=image.IsChecked==true;s.HideName=name.IsChecked==true;s.RevealMode=mode.SelectedIndex;
            a.Desk.Revealed=false;a.Changed();return true;
        },a.Settings,455,"应用");
    }
    public static void Shortcuts(Hub a){
        string[] names={"快速查看","隐藏分组","绘制分组","上一页","下一页","隐私模式","搜索项目"};
        int[] values=new[]{0,37,39}.Concat(Enumerable.Range(65,26)).Concat(Enumerable.Range(48,10)).Concat(Enumerable.Range(112,12)).ToArray();
        var lists=new ComboBox[7];
        var p=UI.Stack(UI.Para("选择 Ctrl + Alt 组合键。若已被占用，可改用其他字母、数字、功能键或停用该项。"));
        for(int i=0;i<7;i++){
            var c=UI.Choice(values.Select(k=>Hub.Shortcut(k)),Math.Max(0,Array.IndexOf(values,a.S.Shortcuts[i])));
            c.MinWidth=165;lists[i]=c;p.Children.Add(UI.Dock(null,UI.Text(names[i]),c).Margin(0,5,0,5));
        }
        UI.Dialog("自定义快捷键",p,delegate{
            var keys=lists.Select(c=>values[c.SelectedIndex]).ToArray();
            if(keys.Any(k=>k!=0&&keys.Count(v=>v==k)>1)){UI.Error("快捷键重复，请为每项操作选择不同的组合。");return false;}
            a.S.Shortcuts=keys;a.Hotkeys();a.Changed();return true;
        },a.Settings);
    }
    static Slider SliderRow(StackPanel host,string label,double min,double max,double current,string units){
        var val=UI.Text(current+units,12,UI.Blue,true);val.Width=52;val.TextAlignment=TextAlignment.Right;
        var left=UI.Text(label);left.Width=90;
        var slider=new Slider{Minimum=min,Maximum=max,Value=current,TickFrequency=1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center};
        slider.ValueChanged+=delegate{val.Text=slider.Value+units;};host.Children.Add(UI.Dock(left,slider,val).Margin(0,10,0,10));return slider;
    }
    public static void Appearance(Hub a,Box b){
        var sample=new Border{Height=85,Padding=new Thickness(18),Background=UI.Paint(b.Color),CornerRadius=new CornerRadius(b.Radius)};
        var title=UI.Text(b.Tab.Name,15,UI.White,true);
        var icon=UI.Glyph("\uE8B7",29,UI.White);
        sample.Child=UI.Row(icon.Margin(0,0,15),title);
        var outer=new Border{Child=sample,Background=new LinearGradientBrush(Color.FromRgb(101,154,204),Color.FromRgb(208,188,235),18),Padding=new Thickness(12),CornerRadius=new CornerRadius(12)};
        var bg=new TextBox{Text=b.Color,MaxLength=7,Width=96};
        var accent=new TextBox{Text=b.Tab.Color,MaxLength=7,Width=96,ToolTip="留空使用默认颜色"};
        var tiles=UI.Row();
        foreach(string c in State.Colors.Concat(new[]{"#24262E","#89294C","#F0F4FF"})){
            var pick=UI.Btn("",delegate{bg.Text=c;});pick.Background=UI.Paint(c);pick.MinHeight=0;pick.Width=27;pick.Height=27;pick.ToolTip=c;tiles.Children.Add(pick.Margin(0,0,5));
        }
        var dark=UI.Check("深色文字",b.Light);var tint=UI.Check("图标统一着色",b.Tint);
        var panel=UI.Stack(outer,UI.Dock(null,tiles,bg).Margin(0,18,0,8),
            UI.Dock(UI.Text("当前标签色  ·  #RRGGBB"),UI.Row(),accent).Margin(0,3,0,6));
        var opacity=SliderRow(panel,"不透明度",8,100,b.Opacity,"%");
        var strength=SliderRow(panel,"模糊半径",8,48,b.Blur," px");
        var round=SliderRow(panel,"圆角",0,30,b.Radius," px");
        var size=SliderRow(panel,"图标大小",20,72,b.Size," px");
        var apply=UI.Check("应用到所有分组",false);
        var glass=UI.Check("毛玻璃",b.Glass);
        var wallpaper=UI.Check("只混合壁纸色调",b.Wallpaper);
        panel.Children.Add(UI.Row(glass.Margin(0,6,22,6),wallpaper));
        wallpaper.ToolTip="使用本机静态壁纸的低分辨率色彩，混合分组背景。";
        panel.Children.Add(UI.Row(dark.Margin(0,6,22),tint.Margin(0,6,22),apply));
        Action preview=delegate{
            bool enabled=glass.IsChecked==true;
            strength.IsEnabled=enabled;wallpaper.IsEnabled=!enabled;
            if(State.IsColor(bg.Text))sample.Background=Material.Background(new Box{X=b.X,Y=b.Y,W=b.W,H=b.H,Color=bg.Text,Opacity=opacity.Value,Wallpaper=wallpaper.IsChecked==true,Glass=enabled,Blur=(int)strength.Value});
            sample.CornerRadius=new CornerRadius(round.Value);
            icon.FontSize=Math.Min(52,size.Value);
            title.Foreground=UI.Paint(dark.IsChecked==true?UI.Ink:UI.White);
            icon.Foreground=tint.IsChecked==true&&State.IsColor(accent.Text)?UI.Paint(accent.Text):title.Foreground;
        };
        glass.Click+=delegate{preview();};strength.ValueChanged+=delegate{preview();};
        wallpaper.Click+=delegate{preview();};bg.TextChanged+=delegate{preview();};accent.TextChanged+=delegate{preview();};tint.Click+=delegate{preview();};dark.Click+=delegate{preview();};
        round.ValueChanged+=delegate{preview();};opacity.ValueChanged+=delegate{preview();};size.ValueChanged+=delegate{preview();};preview();
        UI.Dialog("外观与图标",panel,delegate{
            if(!State.IsColor(bg.Text)||(accent.Text!=""&&!State.IsColor(accent.Text))){UI.Error("请输入 #RRGGBB 形式的颜色值。");return false;}
            b.Tab.Color=accent.Text;
            foreach(Box box in a.S.Groups.Where(q=>q==b||apply.IsChecked==true)){
                box.Color=bg.Text;box.Opacity=opacity.Value;box.Radius=round.Value;box.Size=size.Value;
                box.Glass=glass.IsChecked==true;box.Blur=(int)strength.Value;
                box.Wallpaper=wallpaper.IsChecked==true;box.Light=dark.IsChecked==true;box.Tint=tint.IsChecked==true;
            }
            a.Changed();return true;
        },a.Settings,494,"应用");
    }
}
}
