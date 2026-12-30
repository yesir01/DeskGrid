using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskGrid {
partial class GroupView {
    internal const DragDropEffects OutgoingEffects=DragDropEffects.Copy|DragDropEffects.Move|DragDropEffects.Link;
    internal static DragDropEffects ReferenceEffect(DragDropEffects allowed){
        return (allowed&DragDropEffects.Link)!=0?DragDropEffects.Link:allowed&DragDropEffects.Copy;
    }
    Action refreshCover;
    void Cover(){
        Unloaded+=delegate{Retire();};
        var s=app.S;
        string label=s.RevealMode==0?"点击查看":s.RevealMode==1?"悬停查看":"私密分组";
        var title=UI.Text(s.HideTitle?label:tab.Name,13,dim,true);
        var head=UI.Dock(UI.Glyph("\uE72E",14,dim).Margin(12,0,9),title,UI.Icon("\uE713","隐私设置",()=>Editor.Privacy(app),dim)).Margin(0,0,6);head.Height=38;
        var masked=new WrapPanel{Margin=new Thickness(7,4,7,5),ClipToBounds=true};
        Child=UI.Column(head,masked);Cursor=Cursors.Hand;
        MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){if(!e.Handled){e.Handled=true;board.Reveal();}};
        MouseRightButtonUp+=delegate(object o,MouseButtonEventArgs e){
            e.Handled=true;if(NativeClick){board.NativeDesktop();return;}
            var m=UI.Menu();
            UI.Item(m,"此分组单独遮罩",delegate{b.Private=!b.Private;app.Changed();},b.Private);
            UI.Item(m,"全局隐私模式",app.Privacy,s.Private);UI.Item(m,"隐私设置",()=>Editor.Privacy(app));m.IsOpen=true;
        };
        if(s.RevealMode==1){
            var timer=UI.Timer(240,delegate{});
            timer.Tick+=delegate{timer.Stop();if(IsMouseOver&&IsLoaded){board.RevealOne=b.Id;board.Render();}};
            MouseEnter+=delegate{timer.Again();};MouseLeave+=delegate{timer.Stop();};Unloaded+=delegate{timer.Stop();};
        }
        if(Folded)return;
        Action<List<Entry>> populate=delegate(List<Entry> entries){
            iconVersion++;masked.Children.Clear();
            int columns=Math.Max(1,(int)Math.Floor((b.W-34)/Math.Max(74,b.Size+37)));
            foreach(var e in entries.Take(columns*Math.Max(1,(int)((b.H-30)/(b.Size+48))))){
                var slot=new Grid{Width=b.Size,Height=b.Size};
                if(s.HidePicture)slot.Children.Add(new Border{CornerRadius=new CornerRadius(9),Background=UI.Paint(dim,.25),Child=UI.Glyph("\uE72E",15,dim)});
                else{var im=new Image();slot.Children.Add(im);app.Icons.Get(e,src=>im.Source=src,b.Size,IconCancellation());}
                var line=new Border{Width=50,Height=7,CornerRadius=new CornerRadius(4),Background=UI.Paint(dim,.36)};
                var text=UI.Text(s.HideName?"":e.Title,12,color);text.TextAlignment=TextAlignment.Center;
                var p=UI.Stack(slot,s.HideName?(UIElement)line.Margin(0,9):text.Margin(0,6));p.Width=Math.Floor((b.W-34)/columns);p.Height=b.Size+48;
                masked.Children.Add(p);
            }
        };
        if(!Portal){
            refreshCover=delegate{
                List<Entry> inline;
                if(!app.Bins.TryGetValue(tab.Id,out inline))inline=new List<Entry>();
                if(!SameItems(items,inline)){items=inline;populate(items);}
            };
            refreshCover();
        }else{
            string dir=Folder;int token=version;
            Task.Run(delegate{try{return Entry.Read(dir).Take(100).ToList();}catch{return new List<Entry>();}})
                .ContinueWith(t=>UI.Later(delegate{if(token==version&&!app.Closing)populate(t.Result);}));
        }
    }
    static readonly Geometry folderOutline=Geometry.Parse("M1,4 L9,4 12,7 23,7 23,21 1,21 Z");
    static readonly Geometry fileOutline=Geometry.Parse("M4,1 L15,1 21,7 21,23 4,23 Z M15,1 L15,7 21,7");
    static readonly Brush captionShade=UI.Paint("#071124",.22);
    readonly List<Image> tileIcons=new List<Image>();
    BitmapScalingMode IconScaling{get{return board.SoftwareSurface?BitmapScalingMode.LowQuality:BitmapScalingMode.HighQuality;}}
    Border Tile(Entry entry){
        double size=b.List?Math.Min(b.Size,28):b.Size;
        var slot=new Grid{Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
        var placeholder=new System.Windows.Shapes.Path{Data=entry.Dir?folderOutline:fileOutline,Stretch=Stretch.Uniform,
            Width=size*.76,Height=size*.76,Stroke=UI.Paint(dim),StrokeThickness=1.4};
        slot.Children.Add(placeholder);
        var icon=new Image{Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(icon,IconScaling);
        tileIcons.Add(icon);slot.Children.Add(icon);
        bool loaded=false;var cancel=IconCancellation();
        Action load=delegate{
            if(loaded||cancel())return;loaded=true;
            app.Icons.Get(entry,delegate(BitmapSource source){
                surfaceVersion++;slot.Children.Remove(placeholder);
                if(b.Tint){
                    var mask=new ImageBrush(source){Stretch=Stretch.Uniform};
                    var layer=new Border{Background=UI.Paint(tab.Color==""?dim:tab.Color),OpacityMask=mask};slot.Children.Add(layer);
                }else icon.Source=source;
            },size,cancel);
        };
        string label=!app.S.ShowExt&&!entry.Dir&&entry.Title==entry.Name&&!entry.Name.StartsWith(".")?Path.GetFileNameWithoutExtension(entry.Name):entry.Title;
        var text=UI.Text(label,12,color);
        var tile=new Border{CornerRadius=new CornerRadius(6),Background=Brushes.Transparent,Tag=entry,Cursor=Cursors.Hand,
            Padding=new Thickness(3,5,3,3),Height=b.List?size+12:size+48,ToolTip=entry.Name};
        tile.ToolTipOpening+=delegate{
            if(tile.ToolTip is string)tile.ToolTip=UI.Stack(UI.Text(entry.Name,13,UI.Ink,true),UI.Para(entry.Path),UI.Text(entry.Modified.ToString("yyyy-MM-dd   HH:mm"),11,UI.Muted));
        };
        tile.Focusable=true;KeyboardNavigation.SetIsTabStop(tile,false);
        if(b.List){tile.Child=UI.Dock(slot.Margin(5,0,10),text);}
        else{
            text.TextAlignment=TextAlignment.Center;text.TextWrapping=TextWrapping.Wrap;text.LineHeight=16;text.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            text.MaxHeight=32;text.VerticalAlignment=VerticalAlignment.Top;
            FrameworkElement caption=text;
            if(!b.Light)caption=new Border{Child=text,Background=captionShade,CornerRadius=new CornerRadius(6),
                Padding=new Thickness(3,0,3,0),HorizontalAlignment=HorizontalAlignment.Center};
            tile.Child=UI.Stack(slot,caption.Margin(0,4));
        }
        // Begin the visible rows on the existing shell worker while WPF is
        // still measuring the board. Give them priority over rolled-up groups.
        if(!Folded&&drawn<=48)load();
        else tile.Loaded+=delegate{load();};
        tile.MouseEnter+=delegate{if(!selected.Contains(entry.Path))tile.Background=UI.Paint(UI.White,.13);};
        tile.MouseLeave+=delegate{if(!selected.Contains(entry.Path))tile.Background=Brushes.Transparent;};
        Point start=new Point();bool pressed=false;
        tile.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
            e.Handled=true;Focus();start=e.GetPosition(this);pressed=true;
            bool ctrl=(Keyboard.Modifiers&ModifierKeys.Control)!=0,shift=(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
            int at=shown.IndexOf(entry);
            if(shift&&last>=0){
                if(!ctrl)selected.Clear();SelectRange(at);
            }else if(ctrl){if(!selected.Add(entry.Path))selected.Remove(entry.Path);}
            else if(!selected.Contains(entry.Path)){selected.Clear();selected.Add(entry.Path);}
            if(!shift||last<0)last=at;
            cursorIndex=at;Highlight();
            if(!app.S.Single&&e.ClickCount==2){pressed=false;Launch(entry);}
            else tile.CaptureMouse();
        };
        tile.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
            e.Handled=true;if(!pressed)return;pressed=false;tile.ReleaseMouseCapture();
            if(Keyboard.Modifiers==ModifierKeys.None){
                selected.Clear();selected.Add(entry.Path);Highlight();
                if(app.S.Single&&tile.IsMouseOver)Launch(entry);
            }
        };
        tile.MouseMove+=delegate(object sender,MouseEventArgs e){
            if(!pressed||e.LeftButton!=MouseButtonState.Pressed||selected.Count==0||(e.GetPosition(this)-start).Length<6)return;
            pressed=false;tile.ReleaseMouseCapture();
            string[] paths=shown.Where(a=>selected.Contains(a.Path)).Select(a=>a.Path).ToArray();
            var data=new DataObject(DataFormats.FileDrop,paths);data.SetData("DeskGrid.Source",tab.Id);
            board.Moving=true;
            DragDropEffects result;
            try{
                var effects=paths.All(p=>Recycle.CanMoveSource(p,app.Roots))?OutgoingEffects:OutgoingEffects&~DragDropEffects.Move;
                result=DragDrop.DoDragDrop(tile,data,effects);
            }
            finally{board.Moving=false;}
            FinishFileDrag(result,paths);
        };
        tile.MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){
            e.Handled=true;
            if(!selected.Contains(entry.Path)){selected.Clear();selected.Add(entry.Path);last=cursorIndex=shown.IndexOf(entry);Highlight();}
            if(NativeClick)NativeMenu(selected.ToArray(),entry.Path);else ItemMenu(entry);
        };
        return tile;
    }
    internal void FinishFileDrag(DragDropEffects result,string[] paths=null){
        if((result&DragDropEffects.Move)==0)return;
        if(paths!=null&&Recycle.ForgetPins(app.S,paths.Where(Recycle.Missing).ToArray()))app.Save();
        app.Scan();
    }
    static readonly Brush selectionBrush=UI.Paint("#93B9FF",.44);
    void Highlight(){
        surfaceVersion++;
        foreach(var pair in tiles)pair.Value.Background=selected.Contains(pair.Key)?selectionBrush:Brushes.Transparent;
        UpdateHeader();
    }
    public void ClearSelection(){selected.Clear();last=cursorIndex=-1;Highlight();}
    void CopyFiles(bool move=false){
        UI.Try(()=>Recycle.PutFiles(selected.ToArray(),move,app.Roots));
    }
    void Paste(){UI.Try(()=>Recycle.Paste(board,tab,Portal?Folder:null));}
    void Launch(Entry entry){
        if(Portal&&entry.Dir){Navigate(entry.Path);return;}
        if(board.IsPeek)board.Peek(false);Win.Open(entry.Path);
    }
    void Over(object sender,DragEventArgs e){
        e.Handled=true;e.Effects=DragDropEffects.None;
        if(!Recycle.CanDrop(e.Data))return;
        try{
            if(Portal&&e.Data.GetDataPresent(DataFormats.FileDrop)){
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                e.Effects=Recycle.DropEffect(Folder,paths,e.KeyStates,e.AllowedEffects);
                return;
            }
            if(Folded)Expand(true);
            string origin=e.Data.GetDataPresent("DeskGrid.Source",false)?e.Data.GetData("DeskGrid.Source",false) as string:null;
            bool reference=!Portal&&((origin!=null&&app.S.Manual.Any(t=>t.Id==origin))||(Keyboard.Modifiers&ModifierKeys.Alt)!=0);
            e.Effects=reference?ReferenceEffect(e.AllowedEffects):e.AllowedEffects&DragDropEffects.Copy;
            Point pt=e.GetPosition(scroll);
            if(pt.Y>scroll.ActualHeight-22)scroll.LineDown();else if(pt.Y<16)scroll.LineUp();
        }catch(Exception ex){Journal.RateWarn("drop.over",5000,"Drop",ex.Message);}
    }
    void Dropped(object sender,DragEventArgs e){
        e.Handled=true;e.Effects=DragDropEffects.None;
        try{Receive(e);}
        catch(Exception ex){
            e.Effects=DragDropEffects.None;Journal.Error("Drop",ex);
#if VERIFY
            throw;
#else
            UI.Error("拖入未完成，未要求来源删除原件。\n"+ex.Message+"\n如果来源是压缩包，请确认能正常解压后再试。");
#endif
        }
    }
    void Receive(DragEventArgs e){
        string[] paths=null;
        if(e.Data.GetDataPresent(DataFormats.FileDrop))paths=e.Data.GetData(DataFormats.FileDrop) as string[];
        if(paths==null||paths.Length==0){
            if(!Recycle.VirtualDrop(e.Data)||(e.AllowedEffects&DragDropEffects.Copy)==0)return;
            Recycle.ImportVirtual(board,tab,Portal?Folder:null,e.Data as System.Runtime.InteropServices.ComTypes.IDataObject);
            e.Effects=DragDropEffects.Copy;return;
        }
        if(Portal){
            string folder=Folder;
            var effect=Recycle.DropEffect(folder,paths,e.KeyStates,e.AllowedEffects);
            if(effect==DragDropEffects.None)return;
            bool move=effect==DragDropEffects.Move;
            string origin=e.Data.GetData("DeskGrid.Source",false) as string;
            if(move&&app.S.Manual.Any(t=>t.Id==origin&&t.Pins.Intersect(paths,StringComparer.OrdinalIgnoreCase).Any())&&
                !UI.Confirm("将移动固定项目的原文件，并取消原有固定。\n目标文件夹为 "+folder+"\n按住 Ctrl 拖动可保留原件。"))return;
            try{
                if(Recycle.RunTransfer(board,paths,folder,move,null))e.Effects=effect;
            }catch(Exception ex){UI.Error(ex.Message);}
            return;
        }
        string source=e.Data.GetDataPresent("DeskGrid.Source",false)?e.Data.GetData("DeskGrid.Source",false) as string:null;
        if((source==null||!app.S.Manual.Any(t=>t.Id==source))&&(Keyboard.Modifiers&ModifierKeys.Alt)==0){
            if((e.AllowedEffects&DragDropEffects.Copy)!=0&&Recycle.ImportFiles(board,tab,paths))e.Effects=DragDropEffects.Copy;
            return;
        }
        e.Effects=ReferenceEffect(e.AllowedEffects);
        if(e.Effects==DragDropEffects.None)return;
        if(paths.Length==1&&(Keyboard.Modifiers&ModifierKeys.Alt)!=0&&Directory.Exists(paths[0])){app.Create(true,b,null,paths[0]);return;}
        string before=null;
        foreach(var pair in tiles){
            var p=e.GetPosition(pair.Value);
            if(p.X>=0&&p.Y>=0&&p.X<=pair.Value.ActualWidth&&p.Y<=pair.Value.ActualHeight){
                before=pair.Key;
                break;
            }
        }

        if(source==tab.Id&&(before==null||tab.Sort!="默认"))return;
        app.S.DropItems(tab,source,paths,items,before);app.Changed();
        board.Banner(source==tab.Id?"已调整项目顺序":"已固定 "+paths.Length+" 个项目  ·  原文件位置不变");
    }
    ContextMenu activeMenu;
    void MenuClosed(ContextMenu m){
        if(activeMenu!=m)return;
        activeMenu=null;
        if(!nativeMenuOpen)HoverMenu(false);
    }
    void OpenMenu(ContextMenu m){
        var old=activeMenu;
        activeMenu=m;HoverMenu(true);
        m.Closed+=delegate{MenuClosed(m);};
        m.Unloaded+=delegate{if(!m.IsOpen)MenuClosed(m);};
        try{
            if(old!=null&&old.IsOpen)old.IsOpen=false;
            m.IsOpen=true;
            if(m.IsOpen)return;
        }catch(Exception ex){Journal.Error("Hover.Menu",ex);}
        MenuClosed(m);
    }
    void ItemMenu(Entry entry){OpenMenu(BuildItemMenu(entry));}
    internal ContextMenu BuildItemMenu(Entry entry){
        var m=UI.Menu();var paths=selected.ToArray();
        UI.Item(m,paths.Length>1?"打开此项目":"打开",()=>Launch(entry),null,"\uE8E5");
        if(entry.Dir){
            UI.Item(m,"添加为文件夹入口",()=>app.Create(true,null,null,entry.Path));
            if(Portal)UI.Item(m,"在资源管理器中打开",()=>Win.Open(entry.Path));
        }
        if(paths.Length<=1&&!entry.Dir&&Archives.Supported(entry.Ext)){
            string current=Portal?Folder:null;
            UI.Item(m,Portal?"解压到当前文件夹":"解压到当前分组",()=>Archives.Start(board,tab,current,entry.Path));
        }
        NewItems.Add(m,board,tab,Portal?Folder:null);
        UI.Item(m,"打开所在位置",()=>Win.Locate(entry.Path));
        UI.Item(m,"剪切文件",()=>CopyFiles(true)).InputGestureText="Ctrl+X";
        UI.Item(m,"复制文件",()=>CopyFiles()).InputGestureText="Ctrl+C";
        if(Win.IsRecycle(entry))UI.Item(m,"清空回收站…",()=>UI.Later(()=>UI.Try(()=>Win.EmptyRecycle(board.Handle))));
        UI.Item(m,"复制路径",()=>UI.Clip(string.Join(Environment.NewLine,paths)));
        if(paths.Length>0&&paths.All(IsExternalPin)){
            var dest=tab;
            UI.Item(m,"复制到桌面并替换引用",()=>UI.Try(()=>Recycle.ImportFiles(board,dest,paths,true)));
        }
        if(paths.Length==1)UI.Item(m,"重命名…",()=>RenameItem(entry)).InputGestureText="F2";
        UI.Sep(m);
        var move=UI.Item(m,"固定到分组"+(paths.Length>1?"  ("+paths.Length+")":""));
        foreach(var t in app.S.Manual)UI.Item(move,app.S.Label(t),delegate{app.S.Pin(t,paths);app.Changed();});
        if(!Portal&&!paths.Any(IsExternalPin)&&paths.Any(p=>tab.Pins.Contains(p,StringComparer.OrdinalIgnoreCase)))
            UI.Item(m,"取消固定并按规则归类",delegate{tab.Unpin(paths);app.Changed();});
        if(paths.Length<=1&&!entry.Dir&&entry.Ext!=""&&!Portal)UI.Item(m,"将 "+entry.Ext+" 自动归入此标签",delegate{
            app.S.Rules.Insert(0,new Rule{Value=entry.Ext,To=tab.Id});app.Changed();
        });
        UI.Sep(m);
        string del=paths.Length>1?"删除选中的 "+paths.Length+" 个项目…":entry.Dir?"删除文件夹…":"删除文件…";
        if(paths.Any(IsExternalPin))del=paths.All(IsExternalPin)?"从分组移除（保留原文件）…":"删除或移除所选项目…";
        UI.Item(m,del,()=>DeleteSelected(paths),null,"\uE74D").InputGestureText="Del";
        UI.Item(m,"属性",()=>Win.Properties(entry.Path));return m;
    }
    void RenameItem(Entry entry){
        UI.Later(()=>UI.Try(()=>NewItems.AskRename(app,entry)));
    }
    void Rename(){
        string name=UI.Ask("重命名标签",tab.Name,app.Settings);
        if(name!=null){tab.Name=name;app.Changed();}
    }
    void Transfer(Box target){
        b.Tabs.Remove(tab);b.Selected=0;if(b.Tabs.Count==0)app.S.Groups.Remove(b);
        target.Tabs.Add(tab);target.Selected=target.Tabs.Count-1;app.Changed();
    }
    public void Menu(){OpenMenu(BuildGroupMenu());}
    internal ContextMenu BuildGroupMenu(){
        var m=UI.Menu();
        NewItems.Add(m,board,tab,Portal?Folder:null);
        if(!Portal)Win.SystemMenu(m,board,tab);
        Recycle.AddPaste(m,board,tab,Portal?Folder:null);
        UI.Sep(m);
        UI.Item(m,"重命名",Rename,null,"\uE8AC");
        if(Portal){
            var folder=UI.Item(m,"文件夹选项");
            folder.ToolTip="同盘移动，跨盘复制。按住 Ctrl 复制，Shift 移动。";
            UI.Item(folder,"离开桌面后返回起始文件夹",delegate{b.ResetFolder=!b.ResetFolder;app.Changed();},b.ResetFolder);
            UI.Item(folder,"搜索子文件夹",delegate{app.S.DeepSearch=!app.S.DeepSearch;app.Changed();},app.S.DeepSearch);
            UI.Item(folder,"更换起始文件夹…",delegate{
                var dir=Win.PickFolder();if(dir==null)return;tab.Folder=dir;board.Folders.Remove(tab.Id);HistoryStack(false).Clear();HistoryStack(true).Clear();app.Changed(true);
            });
        }
        var tabs=UI.Item(m,"标签");
        UI.Item(tabs,"新建普通标签",()=>app.Create(false,b));
        UI.Item(tabs,"添加文件夹入口",()=>app.Create(true,b));
        if(b.Tabs.Count>1){
            UI.Item(tabs,"拆分为独立分组",delegate{var target=app.NewBox(tab.Name,"",null);target.Tabs.Clear();Transfer(target);});
            if(b.Tabs[0]!=tab)UI.Item(tabs,"将此标签移到最前",delegate{b.Tabs.Remove(tab);b.Tabs.Insert(0,tab);b.Selected=0;app.Changed();});
            UI.Sep(tabs);
            foreach(var other in b.Tabs)UI.Item(tabs,other.Name,()=>Select(other),other==tab);
        }
        if(app.S.Groups.Count>1){
            var dest=UI.Item(tabs,"合并到其他分组");
            foreach(Box other in app.S.Groups.Where(q=>q!=b))UI.Item(dest,app.S.Label(other.Tab),()=>Transfer(other));
        }
        var sort=UI.Item(m,"排序与筛选");
        foreach(string order in new[]{"默认","名称","类型","最近修改","最近创建","大小"})
            UI.Item(sort,order,delegate{tab.Sort=order;app.Changed();},order==tab.Sort);
        if(tab.Order.Count>0)UI.Item(sort,"恢复默认自动排序",delegate{tab.Order.Clear();tab.Sort="默认";app.Changed();});
        UI.Sep(sort);
        UI.Item(sort,"仅显示匹配的项目…",delegate{
            var tb=new TextBox{Text=tab.Filter};
            if(UI.Dialog("筛选条件",UI.Stack(tb,UI.Para("输入关键词或通配符，如 *.pdf,*.docx。留空显示全部。")),()=>true)){
                tab.Filter=tb.Text.Trim();app.Changed();
            }
        });
        UI.Item(m,"分组外观与图标",()=>Editor.Appearance(app,b),null,"\uE790");
        UI.Item(m,"悬停展开，移开收起",delegate{b.Hover=!b.Hover;b.Fold=false;app.Changed();},b.Hover);
        if(Hover)HoverSettings.AddMenu(m,app,b);
        UI.Item(m,"锁定位置与大小",delegate{b.Locked=!b.Locked;app.Changed();},b.Locked);
        var view=UI.Item(m,"显示选项");
        UI.Item(view,"全局隐私模式",app.Privacy,app.S.Private);
        UI.Item(view,"隐私设置",()=>Editor.Privacy(app));
        UI.Item(view,"平时隐藏标题栏（移入显示）",delegate{b.AutoHeader=!b.AutoHeader;app.Changed();},b.AutoHeader);
        UI.Item(view,"列表视图",delegate{b.List=!b.List;app.Changed();},b.List);
        UI.Item(view,"此分组单独遮罩",delegate{b.Private=!b.Private;board.Revealed=false;board.RevealOne=null;app.Changed();},b.Private);
        UI.Item(view,"快速隐藏时保留",delegate{b.Keep=!b.Keep;app.Changed();},b.Keep);
        if(app.S.Pages.Count>1||b.Sticky){
            var pages=UI.Item(m,"移至桌面页");
            UI.Item(pages,"所有页面显示",delegate{b.Sticky=!b.Sticky;app.Changed();},b.Sticky);
            foreach(Page page in app.S.Pages)UI.Item(pages,page.Name,delegate{
                if(!b.Sticky&&b.Page==page.Id)return;
                b.Page=page.Id;b.Sticky=false;app.Changed();
            },!b.Sticky&&b.Page==page.Id);
        }
        UI.Sep(m);
        UI.Item(m,Portal?"刷新文件夹":"刷新分组",RefreshGroup,null,"\uE72C");
        UI.Item(m,b.Tabs.Count>1?"移除此标签…":"移除此分组…",()=>app.Delete(b,tab));return m;
    }
}
}
