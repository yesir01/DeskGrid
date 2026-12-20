import AppKit
import DeskGridCore

extension Host {
    func verifyCommands(_ p: Pane,root: URL,completion: @escaping () -> Void) {
        precondition(testing)
        let fm = FileManager.default
        let original = p.grid.entries.first!
        let menu = p.grid.fileMenu(original)
        precondition(menu.item(withTitle:"重命名…") != nil)
        precondition(!menu.items.contains { $0.title.contains("固定到") || $0.title == "恢复自动归类" || $0.title == "分组设置" })
        func key(_ letter: String) {
            let event = NSEvent.keyEvent(with:.keyDown,location:.zero,modifierFlags:.command,timestamp:clockNow(),
                windowNumber:p.panel.windowNumber,context:nil,characters:letter,charactersIgnoringModifiers:letter,
                isARepeat:false,keyCode:0)!
            p.panel.sendEvent(event)
        }
        p.aim(p.full,instant:true)
        key("f")
        precondition(p.searching && p.panel.isKeyWindow && p.panel.firstResponder is NSTextView)
        p.search.stringValue = "不存在"
        p.controlTextDidChange(Notification(name:NSControl.textDidChangeNotification))
        precondition(p.grid.entries.isEmpty)
        p.search.stringValue = "周报"
        p.controlTextDidChange(Notification(name:NSControl.textDidChangeNotification))
        precondition(p.grid.entries == [original])
        p.endSearch()
        self.select(original,in:p.grid)
        key("c")
        precondition(clipboard.urls.count == 1 && clipboard.cuts.isEmpty)
        key("v")
        waitUntil({ !self.clipboard.busy && p.grid.count == 2 }) {
            key("a")
            precondition(p.grid.selection.count == 2)
            key("c")
            precondition(self.clipboard.urls.count == 2)
            let duplicate = p.grid.entries.first { $0.id != original.id }!
            p.performRename(duplicate,to:"已改名.txt")
            self.waitUntil({ p.grid.entries.contains { $0.url.lastPathComponent == "已改名.txt" } }) {
                let item = p.grid.entries.first { $0.url.lastPathComponent == "已改名.txt" }!
                key("a")
                key("x")
                precondition(self.clipboard.cuts.count == 2 && fm.fileExists(atPath:item.url.path))
                let dir = root.appendingPathComponent("粘贴目标",isDirectory:true)
                try! fm.createDirectory(at:dir,withIntermediateDirectories:true)
                let protected = dir.appendingPathComponent(original.url.lastPathComponent)
                try! Data("conflict".utf8).write(to:protected)
                p.addFolder(dir)
                key("v")
                self.waitUntil({ !self.clipboard.busy && p.grid.count == 2 && p.folder != nil }) {
                    let moved = p.grid.entries.first { $0.url.lastPathComponent == item.url.lastPathComponent }!
                    let bytes = try! Data(contentsOf:moved.url)
                    let source = try! Data(contentsOf:original.url)
                    precondition(bytes == source && !fm.fileExists(atPath:item.url.path) && self.clipboard.cuts == [original])
                    key("a")
                    key("c")
                    precondition(self.clipboard.cuts.isEmpty && self.clipboard.urls.count == 2)
                    key("v")
                    self.waitUntil({ !self.clipboard.busy && p.grid.count == 4 }) {
                        let copies = p.grid.entries.map { try! Data(contentsOf:$0.url) }
                        precondition(copies.filter { $0 == bytes }.count == 2)
                        precondition(copies.filter { $0 == Data("conflict".utf8) }.count == 2)
                        p.removeFolder()
                        self.clipboard.board.releaseGlobally()
                        print("OK search, rename, batch copy/paste, partial cut, protected duplicate and retry selection")
                        completion()
                    }
                }
            }
        }
    }
}
