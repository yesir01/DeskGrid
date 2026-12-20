import AppKit
import DeskGridCore

final class CachedIcon {
    let entry: Entry
    let image: NSImage
    init(_ entry: Entry,_ image: NSImage) { self.entry = entry; self.image = image }
}

extension Grid {
    func entry(at point: CGPoint) -> Entry? {
        guard point.x >= 12, point.x < bounds.width-12, point.y >= 4 else { return nil }
        let index = Int((point.y-4)/78)*columns+Int((point.x-12)/((bounds.width-24)/CGFloat(columns)))
        return entries.indices.contains(index) && tile(index).contains(point) ? entries[index] : nil
    }
    @objc func view(_ view: NSView,stringForToolTip tag: NSView.ToolTipTag,point: NSPoint,userData data: UnsafeMutableRawPointer?) -> String {
        entry(at:point)?.url.lastPathComponent ?? ""
    }
    func fileIcon(_ file: Entry) -> NSImage? {
        let url = file.url
        let cached = icons.object(forKey:url as NSURL)
        if cached?.entry == file { return cached?.image }
        guard loading.insert(url).inserted else { return cached?.image }
        iconQueue.async { [weak self] in
            let image = NSWorkspace.shared.icon(forFile:url.path)
            DispatchQueue.main.async {
                guard let self else { return }
                self.loading.remove(url)
                guard let index = self.entries.firstIndex(where:{ $0.url == url }) else { return }
                if self.entries[index] == file {
                    self.icons.setObject(CachedIcon(file,image),forKey:url as NSURL)
                }
                let w = (self.bounds.width-24)/CGFloat(self.columns)
                self.setNeedsDisplay(CGRect(x:12+CGFloat(index%self.columns)*w,y:8+CGFloat(index/self.columns)*78,width:w,height:44))
            }
        }
        return cached?.image
    }
    func fileMenu(_ file: Entry) -> NSMenu {
        guard pane != nil else { return NSMenu() }
        let menu = NSMenu()
        let items = selection.contains(file.id) ? selected : [file]
        let multiple = items.count > 1
        let plan = DeletionPlan(items)
        func add(_ title: String,_ tag: Int) {
            let item = menu.addItem(withTitle:title,action:#selector(fileCommand(_:)),keyEquivalent:"")
            item.representedObject = items
            item.target = self
            item.tag = tag
            if let key = [-5:"c",-9:"x",-10:"v"][tag] { item.keyEquivalent = key }
        }
        menu.addItem(withTitle:multiple ? "已选中 \(items.count) 项" : file.url.lastPathComponent,action:nil,keyEquivalent:"")
        if !multiple { add("打开",-2) }
        add("在 Finder 中显示",-3)
        if !multiple && file.movable { add("重命名…",-11) }
        menu.addItem(.separator())
        add("复制路径",-4)
        add("剪切",-9)
        add("复制文件",-5)
        add("粘贴",-10)
        if !multiple && file.kind == 0 { add("添加为文件夹标签页",-7) }
        if !plan.files.isEmpty || !plan.shortcuts.isEmpty {
            menu.addItem(.separator())
            add(plan.action,-6)
        }
        return menu
    }
    @objc func fileCommand(_ item: NSMenuItem) {
        guard let items = item.representedObject as? [Entry], let file = items.first, Set(items.map(\.id)).isSubset(of:Set(entries.map(\.id))) else { return }
        switch item.tag {
        case -2: openFile(file)
        case -7: pane?.addFolder(file.url)
        case -6: pane?.confirmDelete(items)
        case -4:
            NSPasteboard.general.clearContents()
            NSPasteboard.general.setString(items.map { $0.url.path }.joined(separator:"\n"),forType:.string)
        case -5,-9:
            pane?.host.clipboard.write(items,cutting:item.tag == -9)
            pane?.host.redrawCut()
        case -10: pane?.pasteFiles()
        case -11: pane?.renameItem(file)
        case -3: NSWorkspace.shared.activateFileViewerSelecting(items.map(\.url))
        default: break
        }
    }
    func openFile(_ entry: Entry) {
        if pane?.folder != nil && entry.kind == 0 { pane?.travel(.enter(entry.url)); return }
        if !NSWorkspace.shared.open(entry.url) { NSSound.beep(); pane?.refresh() }
    }
}
