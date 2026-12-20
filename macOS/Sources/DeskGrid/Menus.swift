import AppKit
import DeskGridCore

struct GroupOptions: Codable {
    var folders: [FolderLink]?
    var selected: UUID?
    var size: CGSize?
    var hover: Bool
    var locked = false
    var masked = false
    var sorting = 0
    var name = ""
    var hidden = false

    static func load(_ key: String, defaultHover: Bool, testing: Bool) -> Self {
        if !testing, let data = UserDefaults.standard.data(forKey:key),
           let saved = try? JSONDecoder().decode(Self.self,from:data) { return saved }
        return Self(hover:defaultHover)
    }
}

extension Pane {
    var displayTitle: String {
        options.masked ? "私密分组" : (options.name.isEmpty ? title : options.name)
    }
    func saveOptions() {
        if !host.testing, let data = try? JSONEncoder().encode(options) {
            UserDefaults.standard.set(data,forKey:positionKey+".options")
        }
    }
    func applyOptions() {
        saveOptions()
        populate()
        if options.hidden { panel.orderOut(nil) }
        else if !panel.isVisible { panel.orderFrontRegardless() }
        host.makeMenu()
    }
    func sortedEntries(_ selected: [Entry]) -> [Entry] {
        if options.sorting == 1 { return selected.reversed() }
        if options.sorting == 2 {
            return selected.sorted { $0.url.pathExtension.localizedStandardCompare($1.url.pathExtension) == .orderedAscending }
        }
        return selected
    }
    func contextMenu(at point: CGPoint) -> NSMenu {
        if !options.masked, !scroll.isHidden, scroll.frame.contains(point),
           let file = grid.entry(at:grid.convert(point,from:self)) {
            if !grid.selection.contains(file.id) { host.select(file,in:grid) }
            return grid.fileMenu(file)
        }
        return groupMenu()
    }
    func presentMenu(_ event: NSEvent, groupOnly: Bool = false) {
        let point = convert(event.locationInWindow,from:nil)
        let menu = groupOnly ? groupMenu() : contextMenu(at:point)
        let old = host.menuOpen
        if options.hover && !hover.inside { hover.enter() }
        host.menuOpen = true
        defer { host.menuOpen = old; host.check() }
        panel.orderFrontRegardless()
        menu.popUp(positioning:nil,at:point,in:self)
    }
    func groupMenu() -> NSMenu {
        let menu = NSMenu()
        func add(_ name: String,_ tag: Int,_ checked: Bool = false, in parent: NSMenu? = nil) {
            let item = (parent ?? menu).addItem(withTitle:name,action:#selector(groupAction(_:)),keyEquivalent:"")
            item.target = self
            item.tag = tag
            item.state = checked ? .on : .off
        }
        func sub(_ name: String) -> NSMenu {
            let child = NSMenu(title:name)
            menu.addItem(withTitle:name,action:nil,keyEquivalent:"").submenu = child
            return child
        }
        menu.addItem(withTitle:displayTitle,action:nil,keyEquivalent:"")
        if canAddApps { add("添加应用…",13) }
        add("刷新",1)
        if host.files.root != nil && !options.masked { add("粘贴",17) }
        add("悬停自动展开",3,options.hover)
        add("锁定位置",4,options.locked)
        if options.size != nil && !options.locked { add("恢复默认大小",14) }
        menu.addItem(.separator())
        if !options.masked {
            add("重命名分组…",5)
            let sort = sub("排序")
            for (i,title) in ["名称升序","名称降序","文件类型"].enumerated() {
                add(title,20+i,options.sorting == i,in:sort)
            }
        }
        add("隐私遮罩",9,options.masked)
        if host.files.root != nil && !options.masked {
            menu.addItem(.separator())
            add("添加文件夹标签页…",11)
            if showsTabs {
                menu.addItem(withTitle:"切换标签页",action:nil,keyEquivalent:"").submenu = tabMenu()
            }
            if folder != nil {
                add("更换起始文件夹…",15)
                add("移除当前文件夹标签页",16)
            }
        }
        menu.addItem(.separator())
        add("从桌面移除分组…",12)
        return menu
    }
    func prompt(_ title: String, initial: String, file: Bool = false) -> String? {
        let alert = NSAlert()
        alert.messageText = title
        let field = NSTextField(string:initial)
        field.frame.size = CGSize(width:290,height:26)
        alert.accessoryView = field
        alert.window.initialFirstResponder = field
        alert.addButton(withTitle:"确定")
        alert.addButton(withTitle:"取消")
        NSApp.activate(ignoringOtherApps:true)
        guard alert.runModal() == .alertFirstButtonReturn else { return nil }
        if file { return field.stringValue }
        return String(field.stringValue.trimmingCharacters(in:.whitespacesAndNewlines).prefix(80))
    }
    @objc func groupAction(_ item: NSMenuItem) {
        switch item.tag {
        case 1: refresh(); return
        case 17: pasteFiles(); return
        case 14: resetSize(); return
        case 13: chooseApps(); return
        case 3:
            options.hover.toggle()
            hover = Hover()
            if !options.hover { aim(full) }
            else { hover.enter() }
        case 4: options.locked.toggle()
        case 5:
            guard let value = prompt("分组名称（留空恢复默认）",initial:displayTitle) else { return }
            options.name = value
        case 9: endSearch(); options.masked.toggle()
        case 11: chooseFolder(); return
        case 15: chooseFolder(replacing:true); return
        case 16: removeFolder(); return
        case 12:
            let alert = NSAlert()
            alert.messageText = "从桌面移除「"+displayTitle+"」？"
            alert.informativeText = "保留原文件和归类。可以从菜单栏的「恢复分组」重新显示。"
            alert.addButton(withTitle:"移除分组")
            alert.addButton(withTitle:"取消")
            NSApp.activate(ignoringOtherApps:true)
            guard alert.runModal() == .alertFirstButtonReturn else { return }
            options.hidden = true
        case 20...22: options.sorting = item.tag-20
        default: return
        }
        applyOptions()
    }
}
