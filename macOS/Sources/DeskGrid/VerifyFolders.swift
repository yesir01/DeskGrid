import AppKit
import DeskGridCore

extension Host {
    func verifyFolderTabs(_ p: Pane, root: URL, completion: @escaping () -> Void) {
        precondition(testing)
        precondition(status.menu?.items.filter { !$0.title.isEmpty }.map(\.title) == ["开机自启","检查更新…","退出桌格"])
        let ref = CGRect(x:0,y:0,width:1470,height:852)
        let frames = (0...4).map { DefaultLayout.frame(for:$0,in:ref) }
        precondition(frames[4] == CGRect(x:29,y:202,width:666,height:552))
        precondition(frames[0].minX == 1020 && frames[0].maxY == 738 && frames[3].minX == 865)
        for w in [560,800,1280,1470,1920] {
            let area = CGRect(x:15,y:55,width:w,height:720)
            let rects = (0...4).map { DefaultLayout.frame(for:$0,in:area) }
            for (i,r) in rects.enumerated() {
                precondition(area.contains(r) && !rects.prefix(i).contains { $0.intersects(r) })
            }
        }
        print("OK status menu, reference layout and five screen widths")
        let fm = FileManager.default
        let first = root.appendingPathComponent("资料",isDirectory:true)
        let child = first.appendingPathComponent("空目录",isDirectory:true)
        let second = root.appendingPathComponent("另一个目录",isDirectory:true)
        try! fm.createDirectory(at:child,withIntermediateDirectories:true)
        try! fm.createDirectory(at:second,withIntermediateDirectories:true)
        for i in 0..<40 { try! Data().write(to:first.appendingPathComponent("测试\(i).txt")) }
        let base = p.grid.entries[0]
        let image = NSImage(size:CGSize(width:32,height:32))
        p.grid.icons.setObject(CachedIcon(base,image),forKey:base.url as NSURL)
        for _ in 0..<20 {
            p.populate()
            precondition(p.grid.fileIcon(base) === image)
        }
        precondition(p.groupMenu().item(withTitle:"在 Finder 中打开来源文件夹") == nil)
        precondition(p.groupMenu().item(withTitle:"添加文件夹标签页…") != nil)
        p.aim(p.full,instant:true)
        p.addFolder(first)
        p.addFolder(second)
        p.addFolder(first)
        precondition(p.links.count == 2 && p.tabIndex == 1)
        for width: CGFloat in [240,340,450,520] {
            p.bar.frame.size.width = width
            let rects = p.bar.tabRects(p)
            precondition(rects.contains { $0.0 == p.tabIndex })
            precondition(rects.allSatisfy { $0.1.minX >= 26 && $0.1.maxX <= width-140 && $0.1.width > 0 })
        }
        p.place()
        let saved = try! JSONDecoder().decode(GroupOptions.self,from:JSONEncoder().encode(p.options))
        precondition(saved.selected == p.currentLink?.id && saved.folders?.count == 2)
        let restored = try! saved.folders![0].resolve()
        precondition(restored.lastPathComponent == first.lastPathComponent)
        waitUntil({ p.grid.count == 41 }) {
            let window = p.panel.windowNumber
            let direction = p.up
            let height = p.full
            p.aim(height,instant:true)
            precondition(p.scroll.frame.minY == (p.up ? 0 : 40) && p.scroll.frame.height == height-40)
            let directory = p.grid.entries.first { $0.kind == 0 }!
            p.grid.openFile(directory)
            self.waitUntil({ p.folder?.message == "" && p.grid.count == 0 }) {
                precondition(p.up == direction && p.full == height && p.panel.windowNumber == window)
                let item = child.appendingPathComponent("新增.txt")
                try! Data().write(to:item)
                p.refresh()
                self.waitUntil({ p.grid.entries.first?.url.lastPathComponent == "新增.txt" }) {
                    p.travel(.back)
                    self.waitUntil({ p.grid.count == 41 }) {
                        p.travel(.forward)
                        p.switchTab(2)
                        p.switchTab(0)
                        precondition(p.grid.entries == [base] && p.grid.fileIcon(base) === image)
                        p.switchTab(1)
                        self.waitUntil({ p.grid.count == 1 && p.folder?.current?.lastPathComponent == "空目录" }) {
                            p.travel(.home)
                            self.waitUntil({ p.grid.count == 41 }) {
                                p.resize(from:p.panel.frame,dx:0,dy:p.panel.frame.height-180,upper:false)
                                p.grid.scroll(CGPoint(x:0,y:78))
                                let offset = p.scroll.contentView.bounds.origin
                                precondition(offset.y > 0)
                                let entry = p.grid.entries[5]
                                p.grid.icons.setObject(CachedIcon(entry,image),forKey:entry.url as NSURL)
                                for _ in 0..<10 { p.refresh() }
                                let marker = first.appendingPathComponent("新增项目.txt")
                                try! Data().write(to:marker)
                                self.waitUntil({ p.grid.count == 42 }) {
                                    precondition(p.grid.fileIcon(entry) === image && p.scroll.contentView.bounds.origin == offset)
                                    self.verifyDrag(p,to:second) {
                                        p.removeFolder()
                                        p.switchTab(1)
                                        p.removeFolder()
                                        precondition(p.links.isEmpty && p.grid.entries == [base] && fm.fileExists(atPath:item.path))
                                        print("OK folder tabs, bookmark, rapid switching, navigation, watcher, icon and scroll retention, safe removal")
                                        completion()
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
