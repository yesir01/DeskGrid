using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;

namespace DeskGrid {
static class UI {
    internal const string Ink="#1B2540",Muted="#63718B",Blue="#5054D6",White="#FFFFFF",Tint="#EDF0FF",Line="#E3E7F0";
    public static FontFamily Font=new FontFamily("Microsoft YaHei UI");
    public static FontFamily Symbols=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
    static bool renderHooksInstalled;
    static readonly HashSet<ContextMenu> openMenus=new HashSet<ContextMenu>();
    internal static int OpenMenuCount{get;private set;}
    internal static void UseSoftwareRender(HwndSource source){
        if(source==null||source.IsDisposed||source.CompositionTarget==null||source.RootVisual is Board)return;
        if(source.CompositionTarget.RenderMode!=RenderMode.SoftwareOnly)
            source.CompositionTarget.RenderMode=RenderMode.SoftwareOnly;
    }
    internal static void UseSoftwareRender(DependencyObject visual){
        if(visual!=null)UseSoftwareRender(PresentationSource.FromDependencyObject(visual) as HwndSource);
    }
    static void PopupOpened(object sender,EventArgs e){UseSoftwareRender(((Popup)sender).Child);}
    static void WatchPopup(Popup popup){
        if(popup==null)return;
        // IsSubmenuOpen and IsDropDownOpen can change before the template
        // has opened its native popup. Cover both orders.
        popup.Opened-=PopupOpened;
        popup.Opened+=PopupOpened;
        if(popup.IsOpen)UseSoftwareRender(popup.Child);
    }
    static void RenderPopupPart(Control control){
        if(control.Template!=null)WatchPopup(control.Template.FindName("PART_Popup",control) as Popup);
    }
    static void MenuClosed(object sender,RoutedEventArgs e){
        if(sender==e.OriginalSource)ReleaseMenu((ContextMenu)sender);
    }
    static void MenuUnloaded(object sender,RoutedEventArgs e){
        // The host or PopupRoot can be the unload source while the menu fades out.
        var menu=(ContextMenu)sender;
        if(!menu.IsOpen)ReleaseMenu(menu);
    }
    static void ReleaseMenu(ContextMenu menu){
        if(openMenus.Remove(menu))menu.Unloaded-=MenuUnloaded;
        openMenus.RemoveWhere(delegate(ContextMenu other){
            if(other.IsOpen||other.IsLoaded)return false;
            other.Unloaded-=MenuUnloaded;
            return true;
        });
        OpenMenuCount=openMenus.Count;
    }
    static void InstallRenderHooks(){
        if(renderHooksInstalled)return;
        renderHooksInstalled=true;
        // SourceInitialized and Popup.Opened are CLR events in WPF. Attach them
        // at window creation and template load, with routed fallbacks for popups
        // that WPF creates outside the visual tree or opens before Loaded.
        EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.SizeChangedEvent,new SizeChangedEventHandler(delegate(object sender,SizeChangedEventArgs e){
            if(!(sender is Board))UseSoftwareRender((Window)sender);
        }));
        // A standalone Popup can open without its own Loaded event. On
        // .NET 4.8 the first layout of its HWND root precedes presentation.
        var popupRoot=typeof(Popup).Assembly.GetType("System.Windows.Controls.Primitives.PopupRoot");
        if(popupRoot!=null&&typeof(FrameworkElement).IsAssignableFrom(popupRoot))
            EventManager.RegisterClassHandler(popupRoot,FrameworkElement.SizeChangedEvent,new SizeChangedEventHandler(delegate(object sender,SizeChangedEventArgs e){
                UseSoftwareRender((FrameworkElement)sender);
            }));
        EventManager.RegisterClassHandler(typeof(Popup),FrameworkElement.LoadedEvent,new RoutedEventHandler(delegate(object sender,RoutedEventArgs e){
            WatchPopup((Popup)sender);
        }));
        EventManager.RegisterClassHandler(typeof(MenuItem),MenuItem.SubmenuOpenedEvent,new RoutedEventHandler(delegate(object sender,RoutedEventArgs e){
            if(sender==e.OriginalSource)RenderPopupPart((MenuItem)sender);
        }),true);
        EventManager.RegisterClassHandler(typeof(ContextMenu),ContextMenu.OpenedEvent,new RoutedEventHandler(delegate(object sender,RoutedEventArgs e){
            if(sender!=e.OriginalSource)return;
            var menu=(ContextMenu)sender;
            UseSoftwareRender(menu);
            if(openMenus.Add(menu)){
                menu.Unloaded+=MenuUnloaded;
                OpenMenuCount=openMenus.Count;
            }
        }),true);
        EventManager.RegisterClassHandler(typeof(ContextMenu),ContextMenu.ClosedEvent,new RoutedEventHandler(MenuClosed),true);
        EventManager.RegisterClassHandler(typeof(ToolTip),ToolTip.OpenedEvent,new RoutedEventHandler(delegate(object sender,RoutedEventArgs e){
            UseSoftwareRender((ToolTip)sender);
        }),true);
    }
    public static void Theme(){
        InstallRenderHooks();
        using(Stream stream=typeof(UI).Assembly.GetManifestResourceStream("Theme.xaml"))
            Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
    }
    public static SolidColorBrush Paint(string hex,double alpha=1){
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)){Opacity=alpha};b.Freeze();return b;
    }
    public static TextBlock Text(string value,double size=13,string color=Ink,bool bold=false){
        return new TextBlock{Text=value,FontSize=size,Foreground=Paint(color),VerticalAlignment=VerticalAlignment.Center,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    public static TextBlock Para(string s){var t=Text(s,12,Muted);t.TextWrapping=TextWrapping.Wrap;t.LineHeight=21;t.Margin=new Thickness(0,4,0,6);return t;}
    public static TextBlock Glyph(string code,double size=16,string color=Ink){
        var t=Text(code,size,color);t.FontFamily=Symbols;t.TextAlignment=TextAlignment.Center;t.TextTrimming=TextTrimming.None;return t;
    }
    public static StackPanel Stack(params UIElement[] items){
        var p=new StackPanel();foreach(var i in items)if(i!=null)p.Children.Add(i);return p;
    }
    public static StackPanel Row(params UIElement[] items){var p=Stack(items);p.Orientation=Orientation.Horizontal;return p;}
    public static DockPanel Dock(UIElement left,UIElement mid,UIElement right=null){
        var d=new DockPanel();
        if(left!=null){DockPanel.SetDock(left,System.Windows.Controls.Dock.Left);d.Children.Add(left);}
        if(right!=null){DockPanel.SetDock(right,System.Windows.Controls.Dock.Right);d.Children.Add(right);}
        if(mid!=null)d.Children.Add(mid);
        return d;
    }
    public static DockPanel Column(UIElement top,UIElement main,UIElement bottom=null){
        var p=new DockPanel();
        if(top!=null){DockPanel.SetDock(top,System.Windows.Controls.Dock.Top);p.Children.Add(top);}
        if(bottom!=null){DockPanel.SetDock(bottom,System.Windows.Controls.Dock.Bottom);p.Children.Add(bottom);}
        if(main!=null)p.Children.Add(main);return p;
    }
    public static T Margin<T>(this T item,double l,double t=0,double r=0,double b=0) where T:FrameworkElement{item.Margin=new Thickness(l,t,r,b);return item;}
    public static Border Card(UIElement content,int pad=16){
        return new Border{CornerRadius=new CornerRadius(12),Background=Paint("#FFFFFF",.82),Padding=new Thickness(pad),Child=content,BorderBrush=Paint(Line),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,12)};
    }
    public static Button Btn(string text,Action run,bool primary=false,string glyph=null){
        var b=new Button{Content=text,HorizontalContentAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        if(primary){b.Background=Paint(Blue);b.Foreground=Brushes.White;}
        if(glyph!=null)b.Content=Row(Glyph(glyph,14,primary?White:Ink).Margin(0,0,7),Text(text,13,primary?White:Ink));
        if(run!=null)b.Click+=delegate{run();};return b;
    }
    public static Button Icon(string glyph,string hint,Action run,string color=Muted,int side=30){
        var b=Btn("",run);b.Content=Glyph(glyph,14,color);b.Width=side;b.MinHeight=0;b.Height=side;b.Background=Brushes.Transparent;b.Padding=new Thickness(0);b.ToolTip=hint;b.Focusable=false;return b;
    }
    public static CheckBox Check(string text,bool val,Action<bool> change=null){
        var b=new CheckBox{IsChecked=val,Content=text,VerticalContentAlignment=VerticalAlignment.Center};
        if(change!=null)b.Click+=delegate{change(b.IsChecked==true);};return b;
    }
    public static ComboBox Choice(IEnumerable<string> names,int selected,Action<int> changed=null){
        var c=new ComboBox();foreach(var name in names)c.Items.Add(name);c.SelectedIndex=selected;
        c.DropDownOpened+=delegate{RenderPopupPart(c);};
        if(changed!=null)c.SelectionChanged+=delegate{if(c.SelectedIndex>=0)changed(c.SelectedIndex);};return c;
    }
    public static MenuItem Item(ItemsControl menu,string label,Action run=null,bool? selected=null,string glyph=null){
        var it=new MenuItem{Header=label};
        if(run!=null)it.Click+=delegate(object sender,RoutedEventArgs e){e.Handled=true;run();};
        if(selected!=null){it.IsCheckable=true;it.IsChecked=selected.Value;}
        if(glyph!=null)it.Icon=Glyph(glyph,14,Muted);
        menu.Items.Add(it);return it;
    }
    public static void Sep(ItemsControl menu){menu.Items.Add(new Separator());}
    public static ContextMenu Menu(){
        var menu=new ContextMenu{Placement=PlacementMode.MousePoint};
        PresentationSource.AddSourceChangedHandler(menu,delegate(object sender,SourceChangedEventArgs e){
            UseSoftwareRender(e.NewSource as HwndSource);
        });
        return menu;
    }
    public static void Error(string message){MessageBox.Show(message,"桌格 DeskGrid",MessageBoxButton.OK,MessageBoxImage.Information);}
    public static bool Confirm(string message){return MessageBox.Show(message,"桌格 DeskGrid",MessageBoxButton.OKCancel,MessageBoxImage.Question)==MessageBoxResult.OK;}
    public static void Try(Action run){try{run();}catch(Exception ex){Error(ex.Message);}}
    public static DispatcherTimer Timer(int ms,Action run){
        var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};t.Tick+=delegate{run();};return t;
    }
    public static void Again(this DispatcherTimer t){t.Stop();t.Start();}
    public static void Later(Action run){var a=Application.Current;if(a!=null&&!a.Dispatcher.HasShutdownStarted)a.Dispatcher.BeginInvoke(DispatcherPriority.Background,run);}
    public static void WindowStyleFor(Window w,string title,double width,double height){
        if(!(w is Board))w.SourceInitialized+=delegate{UseSoftwareRender(HwndSource.FromHwnd(new WindowInteropHelper(w).Handle));};
        w.Title=title;w.Width=width;w.Height=height;w.FontFamily=Font;w.FontSize=13;
        w.UseLayoutRounding=true;w.Background=Paint("#F6F8FC");w.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        TextOptions.SetTextFormattingMode(w,TextFormattingMode.Display);
    }
    public static bool Dialog(string title,UIElement content,Func<bool> accept,Window owner=null,double width=440,string ok="确定"){
        var w=new Window();WindowStyleFor(w,title,width,420);
        w.Background=Brushes.White;w.SizeToContent=SizeToContent.Height;w.ResizeMode=ResizeMode.NoResize;w.MaxHeight=Win.Work.Height-20;
        if(owner!=null&&owner.IsVisible){w.Owner=owner;w.WindowStartupLocation=WindowStartupLocation.CenterOwner;w.ShowInTaskbar=false;}
        Button cancel=Btn("取消",delegate{w.DialogResult=false;});cancel.IsCancel=true;
        Button yes=Btn(ok,delegate{if(accept())w.DialogResult=true;},true);yes.IsDefault=true;
        StackPanel bar=Row(cancel.Margin(0,0,8),yes);bar.HorizontalAlignment=HorizontalAlignment.Right;
        var header=Text(title,19,Ink,true).Margin(0,0,0,18);
        var sc=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var sheet=new Border{Child=Column(header,sc,bar.Margin(0,22)),Padding=new Thickness(24,22,24,22),Background=Brushes.White};
        w.Content=sheet;w.SourceInitialized+=delegate{if(Frost.Acrylic(w))sheet.Background=Paint("#F9FAFF",.74);};
        w.Closed+=delegate{
            if(Program.Test||Application.Current==null)return;
            var board=Application.Current.Windows.OfType<Board>().FirstOrDefault();
            if(board!=null)board.App.ScheduleIdleTrim(false);
        };
#if VERIFY
        if(Program.Test)Verification.PrepareDialog(w);
#endif
        return w.ShowDialog()==true;
    }
    public static string Ask(string title,string initial,Window owner=null){
        var tb=new TextBox{Text=initial,MaxLength=80};tb.Loaded+=delegate{tb.Focus();tb.SelectAll();};
        return Dialog(title,tb,()=>!string.IsNullOrWhiteSpace(tb.Text),owner)?tb.Text.Trim():null;
    }
    public static void Clip(string text){Try(()=>Clipboard.SetText(text));}
}
}
