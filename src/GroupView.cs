using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace DeskGrid {
partial class GroupView:Border {
    Board board;Hub app;Box b;Shelf tab;
    public Box Group{get{return b;}}
    public Rect OnScreen{get{return new Rect(Canvas.GetLeft(this)+board.Bounds.X,Canvas.GetTop(this)+board.Bounds.Y,Width,Height);}}
    public void HoldForDrag(){
        CancelHoverClose();
        if(Hover)Expand(false);
    }
    public void ResumeHover(){if(Hover&&!board.Covered(b))Expand(IsMouseOver);}
    public void UpdateMaterial(){if(b.Glass||b.Wallpaper)Background=Material.Background(b,Height,ScreenTop);}
    public void Marked(bool on){
        BorderBrush=on?UI.Paint("#A6F6FF"):(b.Glass?Frost.Rim():UI.Paint("#FFFFFF",.24));
        BorderThickness=new Thickness(on?2:1);RefreshFit();
    }
    bool Portal{get{return tab.Folder!="";}}
    string color,dim;
    string Folder{get{string p;return board.Folders.TryGetValue(tab.Id,out p)?p:tab.Folder;}}
    string Query{get{string s;return board.Queries.TryGetValue(tab.Id,out s)?s:"";}}
    bool Hover{get{return b.Hover||app.S.AllHover;}}
    bool Folded{get{return (b.Fold||Hover)&&!expanded;}}
    bool expanded,blocked,opensAbove;
    Border head;
    readonly List<TextBlock> titleLabels=new List<TextBlock>();
    Thumb grip;
    System.Windows.Shapes.Path dots;
    double ScreenTop{get{return opensAbove?b.Y+Box.HeaderHeight-Height:b.Y;}}
    void TitleLayout(){
        if(head==null)return;
        DockPanel.SetDock(head,opensAbove?Dock.Bottom:Dock.Top);
        head.CornerRadius=Folded?new CornerRadius(b.Radius):opensAbove?new CornerRadius(0,0,b.Radius,b.Radius):new CornerRadius(b.Radius,b.Radius,0,0);
        grip.Visibility=dots.Visibility=Folded?Visibility.Collapsed:Visibility.Visible;
        grip.VerticalAlignment=dots.VerticalAlignment=opensAbove?VerticalAlignment.Top:VerticalAlignment.Bottom;
        grip.Cursor=Hover?Cursors.SizeWE:opensAbove?Cursors.SizeNESW:Cursors.SizeNWSE;
        dots.RenderTransformOrigin=new Point(.5,.5);
        dots.RenderTransform=opensAbove?new ScaleTransform(1,-1):Transform.Identity;
        dots.Margin=opensAbove?new Thickness(0,5,5,0):new Thickness(0,0,5,5);
    }
    TextBlock count;
    TextBox search;
    StackPanel tools;
    ScrollViewer scroll;
    WrapPanel wrap;
    Grid body=new Grid();
    List<Entry> items=new List<Entry>(),shown=new List<Entry>();
    Dictionary<string,Border> tiles=new Dictionary<string,Border>(StringComparer.OrdinalIgnoreCase);
    HashSet<string> selected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    int last=-1,version,drawn;
    string error="";
    DispatcherTimer leave,delay;
    public GroupView(Board d,Box box){
        board=d;app=d.App;b=box;tab=b.Tab;
        Width=b.W;Height=Folded?Box.HeaderHeight:b.H;
        CornerRadius=new CornerRadius(b.Radius);BorderThickness=new Thickness(1);
        BorderBrush=UI.Paint("#FFFFFF",.23);Background=Material.Background(b,Height,ScreenTop);
        ClipToBounds=true;Focusable=true;
        color=b.Light?UI.Ink:UI.White;dim=b.Light?"#31405D":"#DCE5F9";
        PreviewMouseRightButtonDown+=delegate{pressedShift=ShellMenu.Shift;};
        if(board.Covered(b)){Cover();return;}
        if(Hover)PrepareRoll();
        Grid all=new Grid();Child=all;
        head=(Border)Header();
        tools=new StackPanel();
        if(Portal)tools.Children.Add(Nav());
        search=new TextBox{Text=Query,MinHeight=27,FontSize=12,ToolTip="输入名称进行筛选，按 Esc 清空",Padding=new Thickness(8,3,8,3),Visibility=Query==""?Visibility.Collapsed:Visibility.Visible}.Margin(10,4,10,4);
        search.TextChanged+=delegate{board.Queries[tab.Id]=search.Text;board.Offsets[tab.Id]=0;
            if(Portal&&app.S.DeepSearch){version++;if(delay==null)delay=UI.Timer(300,delegate{delay.Stop();Refresh();});delay.Again();}
            else Filter();};
        search.PreviewKeyDown+=delegate(object o,KeyEventArgs e){if(e.Key==Key.Escape){Search(false);e.Handled=true;}};
        tools.Children.Add(search);
        wrap=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(7,6,6,10)};
        scroll=new ScrollViewer{Content=wrap,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,CanContentScroll=false,PanningMode=PanningMode.VerticalOnly};
        scroll.ScrollChanged+=delegate(object o,ScrollChangedEventArgs e){
            if(scroll.IsLoaded&&scroll.ActualHeight>0){
                board.Offsets[tab.Id]=scroll.VerticalOffset;
                if(scroll.ScrollableHeight-scroll.VerticalOffset<150&&drawn<shown.Count)More();
            }
        };
        body.Children.Add(scroll);
        all.Children.Add(UI.Column(head,UI.Column(tools,body)));
        grip=new Thumb{Width=17,Height=17,Cursor=Cursors.SizeNWSE,Opacity=0,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom};
        dots=new System.Windows.Shapes.Path{Data=Geometry.Parse("M0,11 L11,0 M5,11 L11,5 M10,11 L11,10"),Stroke=UI.Paint(dim,.8),StrokeThickness=1.35,Width=13,Height=13,VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Right,IsHitTestVisible=false}.Margin(0,0,5,5);
        AddGrips(all);
        TitleLayout();

        MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){if(!e.Handled){e.Handled=true;if(NativeClick)NativeMenu(null);else Menu();}};
        MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){if(!e.Handled){Focus();ClearSelection();e.Handled=true;}};
        KeyDown+=Keys;
        AllowDrop=true;DragOver+=Over;Drop+=Dropped;
        MouseEnter+=delegate{manualClose=false;RequestHover();};
        // A capture or a view rebuild can swallow the first MouseEnter.
        PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
            if(Hover&&!expanded&&e.LeftButton==MouseButtonState.Released&&e.RightButton==MouseButtonState.Released)RequestHover();
        };
        MouseLeave+=delegate{manualClose=false;ScheduleHoverClose();};
        LostMouseCapture+=delegate{ResumeHoverClose();};
        Unloaded+=delegate{if(board.Sizing==this)CancelResize();CancelHoverClose();StopRoll();ReleasePane();if(delay!=null)delay.Stop();version++;};
        Refresh();
    }
    public static List<Entry> TreeSearch(string root,string query,Func<bool> cancel){
        var results=new List<Entry>();var queue=new Queue<string>();queue.Enqueue(root);
        while(queue.Count>0&&!cancel()&&results.Count<1000){
            string dir=queue.Dequeue();
            try{
                foreach(var e in Entry.Read(dir)){
                    if(cancel()||results.Count>=1000)break;
                    if(Rule.MatchText(e.Name,query))results.Add(e);
                    if(e.Dir&&(File.GetAttributes(e.Path)&FileAttributes.ReparsePoint)==0)queue.Enqueue(e.Path);
                }
            }catch(IOException){if(dir==root)throw;}catch(UnauthorizedAccessException){if(dir==root)throw;}
        }
        return results;
    }
    void Expand(bool on){
        StopRoll();
        if(!on)ReleasePane();
        expanded=on;Height=Folded?Box.HeaderHeight:b.H;
        opensAbove=false;
        if(on&&Hover)FitContents();
        TitleLayout();Canvas.SetTop(this,ScreenTop-board.Bounds.Y);UpdateMaterial();Panel.SetZIndex(this,on?55:0);
    }
    UIElement Header(){
        var header=new Border{Height=38,Background=UI.Paint(b.Light?"#FFFFFF":"#050D21",b.Glass?.115:.20),CornerRadius=new CornerRadius(b.Radius,b.Radius,0,0)};
        count=UI.Text("",11,dim);count.Opacity=.86;
        var actions=UI.Row(count.Margin(5,0,4),UI.Icon("\uE721","搜索  Ctrl+F",()=>Search(search.Visibility!=Visibility.Visible),color,26),
            UI.Icon(b.Fold||Hover?"\uE70D":"\uE70E","展开或收起",Fold,color,26),
            UI.Icon("\uE712","分组菜单",Menu,color,27)).Margin(0,0,6);
        actions.Cursor=Cursors.Arrow;
        var tabs=UI.Row();
        foreach(Shelf t in b.Tabs){
            bool active=tab==t;
            var title=UI.Text(t.Name,13,active?color:dim,active);title.MaxWidth=Math.Max(60,Math.Min(b.W-164,b.Tabs.Count>1?125:440));
            titleLabels.Add(title);
            var mark=new Border{Width=4,Height=13,CornerRadius=new CornerRadius(2),Background=UI.Paint(t.Color!=""?t.Color:(b.Light?"#5059C9":"#BBD4FF"))}.Margin(0,0,7);
            var label=new Border{Child=UI.Row(mark,title),Background=active&&b.Tabs.Count>1?UI.Paint("#FFFFFF",.16):Brushes.Transparent,CornerRadius=new CornerRadius(6),
                Padding=new Thickness(9,5,9,5),Tag=t,ToolTip=t.Name,Cursor=active?(CanMove?Cursors.SizeAll:Cursors.Arrow):Cursors.Hand,VerticalAlignment=VerticalAlignment.Center};
            label.DragEnter+=delegate(object sender,DragEventArgs e){if(!active&&e.Data.GetDataPresent(DataFormats.FileDrop))Select(t);};
            if(active)label.Loaded+=delegate{label.BringIntoView();};
            tabs.Children.Add(label);
        }
        var strip=new ScrollViewer{Content=tabs,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalAlignment=HorizontalAlignment.Stretch};
        strip.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e){if(b.Tabs.Count>1){Select(b.Tabs[(b.Selected+b.Tabs.Count+(e.Delta<0?1:-1))%b.Tabs.Count]);e.Handled=true;}};
        header.Child=UI.Dock(null,strip,actions).Margin(4);
        WireMove(header);
        return header;
    }
    bool CanMove{get{return !b.Locked&&!app.S.Lock;}}
    void WireMove(Border header){
        header.Cursor=CanMove?Cursors.SizeAll:Cursors.Arrow;
        Point start=new Point();
        bool pending=false,drag=false;
        Action click=null;
        header.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
            if(e.Handled||board.Moving)return;
            Shelf target=null;
            for(DependencyObject obj=e.OriginalSource as DependencyObject;obj!=null&&obj!=header;
                obj=obj is Visual?VisualTreeHelper.GetParent(obj):LogicalTreeHelper.GetParent(obj)){
                if(obj is Button)return;
                var br=obj as Border;
                if(br!=null&&br.Tag is Shelf)target=(Shelf)br.Tag;
            }
            e.Handled=true;Focus();
            // Rebuilding the view on mouse-down would discard this gesture.
            // Commit a tab switch, multi-selection or fold only on a real click.
            click=null;
            if(target!=null&&target!=tab)click=()=>Select(target);
            else if((Keyboard.Modifiers&ModifierKeys.Control)!=0)click=()=>board.Mark(b);
            else if(e.ClickCount==2)click=Fold;
            if(!CanMove&&click==null)return;
            start=e.GetPosition(board.Layer);
            drag=false;
            pending=CaptureMouse();
            if(!pending)click=null;
        };
        Action<Vector> track=delta=>{
            if(!drag){
                if(!CanMove||delta.Length<Board.MoveThreshold)return;
                click=null;
                board.BeginMove(b);
                drag=board.DraggingGroups;
            }
            if(drag)board.MovingBy(delta);
        };
        PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
            if(!pending||!IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
            e.Handled=true;
            track(e.GetPosition(board.Layer)-start);
        };
        PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
            if(!pending||!IsMouseCaptured)return;
            e.Handled=true;
            var delta=e.GetPosition(board.Layer)-start;
            track(delta);
            bool commit=drag;
            var invoke=click;
            pending=drag=false;click=null;
            ReleaseMouseCapture();
            if(commit)board.FinishMove(b);
            else if(invoke!=null&&delta.Length<Board.MoveThreshold)invoke();
        };
        LostMouseCapture+=delegate(object sender,MouseEventArgs e){
            if(!pending||e.OriginalSource!=this)return;
            bool abort=drag;
            pending=drag=false;click=null;
            if(abort)board.AbortMove();
        };
    }
    void Keys(object sender,KeyEventArgs e){
        if(search.IsKeyboardFocused)return;
        bool ctrl=(Keyboard.Modifiers&ModifierKeys.Control)!=0;
        if(ctrl&&e.Key==Key.F)Search(true);
        else if(ctrl&&e.Key==Key.A){foreach(Entry t in shown)selected.Add(t.Path);Highlight();}
        else if(ctrl&&e.Key==Key.C)CopyFiles();
        else if(e.Key==Key.Enter&&selected.Count==1)Launch(shown.First(t=>selected.Contains(t.Path)));
        else if(e.Key==Key.Back&&Portal)History(false);
        else if(e.Key==Key.Delete&&Keyboard.Modifiers==ModifierKeys.None&&selected.Count!=0){
            if(!e.IsRepeat)DeleteSelected(selected.ToArray());
        }
        else if(e.Key==Key.F2)Rename();
        else if(e.Key==Key.Escape)ClearSelection();
        else return;e.Handled=true;
    }
    void Fold(){
        if(Hover){
            // The chevron and double-click toggle only this visit. Keep the saved mode.
            CancelHoverClose();manualClose=expanded;Roll(!expanded);return;
        }
        b.Fold=!b.Fold;app.Changed();
    }
    void Select(Shelf t){b.Selected=b.Tabs.IndexOf(t);app.Changed();}
    void Search(bool show){
        if(show){search.Visibility=Visibility.Visible;search.Focus();search.SelectAll();}
        else{search.Text="";search.Visibility=Visibility.Collapsed;Focus();}
        RefreshFit();
    }
    Stack<string> HistoryStack(bool forward){
        var d=forward?board.Forward:board.Back;Stack<string> stack;
        if(!d.TryGetValue(tab.Id,out stack))d[tab.Id]=stack=new Stack<string>();return stack;
    }
    void History(bool forward){
        var stack=HistoryStack(forward);if(stack.Count==0)return;
        HistoryStack(!forward).Push(Folder);Navigate(stack.Pop(),false);
    }
    void Navigate(string dir,bool add=true){
        if(add){HistoryStack(false).Push(Folder);HistoryStack(true).Clear();}
        board.Folders[tab.Id]=dir;board.Queries[tab.Id]="";board.Offsets[tab.Id]=0;
        board.Render();app.Watch();
    }
    UIElement Nav(){
        var back=UI.Icon("\uE72B","后退",()=>History(false),dim,25);back.IsEnabled=HistoryStack(false).Count>0;
        var next=UI.Icon("\uE72A","前进",()=>History(true),dim,25);next.IsEnabled=HistoryStack(true).Count>0;
        var up=UI.Icon("\uE74A","上一级",delegate{var p=Directory.GetParent(Folder);if(p!=null)Navigate(p.FullName);},dim,25);
        var path=UI.Text(Folder,11,dim);path.ToolTip=Folder+"\n按住 Ctrl 拖入文件可复制到此处";path.TextTrimming=TextTrimming.CharacterEllipsis;
        return UI.Dock(UI.Row(back,next,up,UI.Icon("\uE80F","返回起始文件夹",()=>Navigate(tab.Folder),dim,25)),path.Margin(6),UI.Icon("\uE8B7","用资源管理器打开",()=>Win.Open(Folder),dim,27)).Margin(6,3,7,1);
    }
    bool rendered,reading;
    string renderedQuery,renderedError;
    static bool SameItems(List<Entry> before,List<Entry> after){
        if(before.Count!=after.Count)return false;
        for(int i=0;i<before.Count;i++){
            var a=before[i];var z=after[i];
            if(a.Path!=z.Path||a.Dir!=z.Dir||a.Modified!=z.Modified||a.Created!=z.Created||
                a.Bytes!=z.Bytes||a.Auto!=z.Auto||a.Title!=z.Title)return false;
        }
        return true;
    }
    void ApplyItems(List<Entry> next){
        // File watchers and the periodic safety scan can report identical lists.
        // Keep the current controls, selection, scroll offset and icon callbacks.
        if(rendered&&reading==app.ReadingInitial&&renderedError==error&&renderedQuery==Query.Trim()&&SameItems(items,next)){
            UpdateCount();return;
        }
        items=next;Filter();
    }
    void UpdateCount(){
        count.Text=shown.Count.ToString()+(app.S.DeepSearch&&Portal&&shown.Count>=1000?"+":"");
    }
    public void Refresh(){
        if(rendered)UpdateMaterial();
        if(board.Covered(b)||count==null)return;
        if(!Portal){
            List<Entry> data;ApplyItems(app.Bins.TryGetValue(tab.Id,out data)?data:new List<Entry>());
            return;
        }
        var dir=Folder;int token=++version;count.Text="…";
        string query=Query.Trim();bool deep=app.S.DeepSearch&&query!="";
        Task.Run(()=>deep?TreeSearch(dir,query,()=>token!=version):Entry.Read(dir).ToList()).ContinueWith(t=>{
            string msg=t.IsFaulted?t.Exception.GetBaseException().Message:"";
            UI.Later(delegate{
                if(token!=version||app.Closing)return;
                error=msg;ApplyItems(error==""?t.Result:new List<Entry>());
            });
        });
    }
    void Filter(){
        if(wrap==null)return;
        string q=Query.Trim();
        shown=State.Order(items.Where(e=>(string.IsNullOrWhiteSpace(tab.Filter)||Rule.MatchText(e.Name,tab.Filter))&&(q==""||Rule.MatchText(e.Name,q))),tab.Sort).ToList();
        rendered=true;renderedQuery=q;renderedError=error;reading=app.ReadingInitial;
        ClearSelection();UpdateCount();wrap.Children.Clear();tiles.Clear();drawn=0;
        if(shown.Count==0){
            string empty=!Portal&&app.ReadingInitial?"正在读取桌面…":error!=""?"无法读取目录  ·  "+error:q!=""||tab.Filter!=""?"没有匹配的项目":Portal?"此文件夹为空":"拖入文件或快捷方式";
            var t=UI.Text(empty,12,dim);t.Width=b.W-26;t.TextAlignment=TextAlignment.Center;t.ToolTip=empty;
            wrap.Children.Add(t.Margin(0,10,0,10));RefreshFit();return;
        }
        double offset=0;board.Offsets.TryGetValue(tab.Id,out offset);
        More();RefreshFit();if(offset>0)scroll.ScrollToVerticalOffset(offset);
    }
    void More(){
        int end=Math.Min(shown.Count,drawn+130);
        while(drawn<end){var e=shown[drawn++];var tile=Tile(e);tiles[e.Path]=tile;wrap.Children.Add(tile);}
        UpdateTiles();
    }
    void UpdateTiles(){
        if(wrap==null)return;
        double available=b.W-34;
        int columns=TileColumns;
        double w=Math.Floor(available/columns);
        foreach(var v in tiles.Values)v.Width=w;
        if(shown.Count==0&&wrap.Children.Count!=0)((FrameworkElement)wrap.Children[0]).Width=b.W-26;
    }
}
}
