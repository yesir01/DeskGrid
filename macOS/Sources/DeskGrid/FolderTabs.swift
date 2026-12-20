import AppKit
import DeskGridCore

struct FolderLink: Codable {
    let id: UUID
    var name: String
    var bookmark: Data

    init(_ url: URL) throws {
        id = UUID()
        name = url.lastPathComponent
        bookmark = try url.bookmarkData(options:.minimalBookmark,includingResourceValuesForKeys:nil,relativeTo:nil)
    }
    func resolve() throws -> URL {
        var stale = false
        return try URL(resolvingBookmarkData:bookmark,options:[.withoutUI,.withoutMounting],relativeTo:nil,bookmarkDataIsStale:&stale)
    }
}

final class FolderSession {
    let root: URL?
    var current: URL?
    var back = [URL](), forward = [URL]()
    var entries = [Entry]()
    var message = "正在读取…"
    var offset = CGPoint.zero
    private let scoped: Bool
    init(_ link: FolderLink) {
        root = try? link.resolve()
        current = root
        scoped = root?.startAccessingSecurityScopedResource() == true
        if root == nil { message = "文件夹不可用，请右键重新选择" }
    }
    deinit { if scoped { root?.stopAccessingSecurityScopedResource() } }
}

final class FolderBrowser {
    var sessions = [UUID:FolderSession]()
    var baseOffset = CGPoint.zero
    var generation = 0
    var watcher: DispatchSourceFileSystemObject?
    var pending: DispatchWorkItem?
    let queue = DispatchQueue(label:"DeskGrid.folder",qos:.userInitiated)
    func stop() {
        generation += 1
        watcher?.cancel()
        watcher = nil
        pending?.cancel()
        pending = nil
    }
    deinit { stop() }
}

extension Pane {
    var links: [FolderLink] { options.folders ?? [] }
    var currentLink: FolderLink? { links.first { $0.id == options.selected } }
    var folder: FolderSession? { options.selected.flatMap { browser.sessions[$0] } }
    var tabTitles: [String] { [displayTitle] + links.map(\.name) }
    var tabIndex: Int { links.firstIndex { $0.id == options.selected }.map { $0+1 } ?? 0 }
    var showsTabs: Bool { !links.isEmpty && !options.masked }

    func chooseFolder(replacing: Bool = false) {
        let picker = NSOpenPanel()
        picker.canChooseFiles = false
        picker.canChooseDirectories = true
        picker.allowsMultipleSelection = !replacing
        picker.prompt = replacing ? "更换文件夹" : "添加为标签页"
        picker.message = "在当前分组中浏览文件夹。移除标签页不会删除文件。"
        let old = host.menuOpen
        host.menuOpen = true
        defer { host.menuOpen = old; host.check() }
        NSApp.activate(ignoringOtherApps:true)
        guard picker.runModal() == .OK else { return }
        for url in picker.urls { addFolder(url,replacing:replacing) }
    }
    func addFolder(_ url: URL, replacing: Bool = false) {
        do {
            if let index = links.firstIndex(where:{ (try? $0.resolve().standardizedFileURL.path) == url.standardizedFileURL.path }) {
                switchTab(index+1)
                return
            }
            let link = try FolderLink(url)
            var items = links
            if replacing, let old = currentLink {
                items[tabIndex-1] = link
                browser.sessions[old.id] = nil
            } else { items.append(link) }
            options.folders = items
            switchTab(items.firstIndex { $0.id == link.id }!+1)
        } catch { NSAlert(error:error).runModal() }
    }
    func removeFolder() {
        guard let link = currentLink else { return }
        let next = tabIndex-1
        options.folders = links.filter { $0.id != link.id }
        switchTab(next)
        browser.sessions[link.id] = nil
    }
    func switchTab(_ index: Int, restoring: Bool = false) {
        guard (0...links.count).contains(index) else { return }
        if searching { endSearch() }
        if !restoring {
            if let folder { folder.offset = scroll.contentView.bounds.origin }
            else { browser.baseOffset = scroll.contentView.bounds.origin }
        }
        grid.selectedID = nil
        browser.stop()
        options.selected = index == 0 ? nil : links[index-1].id
        portal = index != 0
        if let link = currentLink, browser.sessions[link.id] == nil {
            browser.sessions[link.id] = FolderSession(link)
        }
        if !restoring { saveOptions() }
        populate()
        grid.scroll(folder?.offset ?? browser.baseOffset)
        if folder != nil { refreshFolder() }
    }
    enum Travel { case back, forward, home, enter(URL) }
    func travel(_ direction: Travel) {
        guard let folder, let here = folder.current else { return }
        endSearch()
        let next: URL
        switch direction {
        case .back:
            guard let url = folder.back.popLast() else { return }
            folder.forward.append(here)
            next = url
        case .forward:
            guard let url = folder.forward.popLast() else { return }
            folder.back.append(here)
            next = url
        case .home, .enter:
            if case .enter(let url) = direction { next = url }
            else if let root = folder.root { next = root } else { return }
            guard next != here else { return }
            folder.back.append(here)
            folder.forward.removeAll()
        }
        browser.stop()
        folder.current = next
        folder.entries = []
        folder.message = "正在读取…"
        folder.offset = .zero
        populate()
        grid.scroll(.zero)
        refreshFolder()
    }
    func refreshFolder() {
        guard let folder, let url = folder.current, let id = options.selected else { return }
        browser.generation += 1
        let token = browser.generation
        browser.queue.async { [weak self] in
            let result = Result { try Entry.scan(url) }
            DispatchQueue.main.async { [weak self] in
                guard let self, self.browser.generation == token, self.options.selected == id,
                      self.folder === folder, folder.current == url else { return }
                switch result {
                case .success(let items):
                    folder.entries = items
                    folder.message = ""
                    self.watchFolder(url)
                case .failure:
                    folder.entries = []
                    folder.message = "无法读取此文件夹，请检查权限或重新选择"
                }
                self.populate(ifChanged:true)
            }
        }
    }
    private func watchFolder(_ url: URL) {
        guard browser.watcher == nil else { return }
        let fd = open(url.path,O_EVTONLY)
        guard fd >= 0 else { return }
        let watcher = DispatchSource.makeFileSystemObjectSource(fileDescriptor:fd,eventMask:[.write,.delete,.rename,.revoke],queue:.main)
        watcher.setCancelHandler { close(fd) }
        watcher.setEventHandler { [weak self] in
            guard let self, self.folder?.current == url else { return }
            self.browser.pending?.cancel()
            let job = DispatchWorkItem { [weak self] in
                guard let self, self.folder?.current == url else { return }
                self.browser.watcher?.cancel()
                self.browser.watcher = nil
                self.refreshFolder()
            }
            self.browser.pending = job
            DispatchQueue.main.asyncAfter(deadline:.now()+0.25,execute:job)
        }
        browser.watcher = watcher
        watcher.resume()
    }
    func tabMenu() -> NSMenu {
        let menu = NSMenu()
        for (i,name) in tabTitles.enumerated() {
            let item = menu.addItem(withTitle:name,action:#selector(selectTab(_:)),keyEquivalent:"")
            item.tag = i
            item.target = self
            item.state = i == tabIndex ? .on : .off
        }
        return menu
    }
    @objc func selectTab(_ item: NSMenuItem) { switchTab(item.tag) }
}

extension Bar {
    var tabAccessoryWidth: CGFloat {
        guard let p = pane, p.canAddApps, p.showsTabs, bounds.width >= 340 else { return 0 }
        return bounds.width >= 460 ? 86 : 32
    }
    func tabRects(_ p: Pane) -> [(Int,CGRect)] {
        let space = bounds.width-170-tabAccessoryWidth
        let overflow = CGFloat(p.tabTitles.count)*76 > space
        let usable = space-(overflow ? 24 : 0)
        let n = max(1,min(p.tabTitles.count,Int(usable/76)))
        let first = max(0,p.tabIndex-n+1)
        let w = min(128,usable/CGFloat(n))
        return (0..<n).map { ($0+first,CGRect(x:26+CGFloat($0)*w,y:6,width:w-3,height:28)) }
    }
    func drawTabs(_ p: Pane) {
        let names = p.tabTitles
        let rects = tabRects(p)
        for (i,r) in rects {
            if i == p.tabIndex || i == p.dropTab {
                (i == p.dropTab ? NSColor.systemTeal : NSColor.white.withAlphaComponent(0.2)).setFill()
                NSBezierPath(roundedRect:r,xRadius:7,yRadius:7).fill()
            }
            label(names[i],r.insetBy(dx:5,dy:4),size:13,bold:i == p.tabIndex,center:true)
        }
        if tabAccessoryWidth > 0 {
            label(tabAccessoryWidth > 32 ? "＋ 添加应用" : "＋",CGRect(x:bounds.width-140-tabAccessoryWidth,y:10,width:tabAccessoryWidth,height:22),size:13,center:true)
        }
        if rects.count < names.count {
            label("⌄",CGRect(x:bounds.width-168-tabAccessoryWidth,y:7,width:24,height:24),size:16,center:true)
        }
    }
    func clickTab(_ p: Pane, x: CGFloat) -> Bool {
        let rects = tabRects(p)
        let edge = bounds.width-140-tabAccessoryWidth
        if tabAccessoryWidth > 0 && x >= edge && x < bounds.width-140 {
            p.chooseApps()
            return true
        }
        if rects.count < p.tabTitles.count && x >= edge-28 && x < edge {
            p.host.menuOpen = true
            p.tabMenu().popUp(positioning:nil,at:CGPoint(x:x,y:35),in:self)
            p.host.menuOpen = false
            p.host.check()
            return true
        }
        if let (i,_) = rects.first(where:{ x >= $0.1.minX && x < $0.1.maxX }), i != p.tabIndex {
            p.switchTab(i)
            return true
        }
        return false
    }

}

extension Pane {
    func rebaseFolders(from old: URL,to new: URL) {
        func rebased(_ url: URL) -> URL {
            let path = url.standardizedFileURL.pathComponents
            let prefix = old.standardizedFileURL.pathComponents
            guard path.starts(with:prefix) else { return url }
            return path.dropFirst(prefix.count).reduce(new) { $0.appendingPathComponent($1,isDirectory:true) }
        }
        var changed = false
        var updated = links
        for i in updated.indices {
            let session = browser.sessions[updated[i].id]
            if let root = session?.root ?? (try? updated[i].resolve()) {
                let replacement = rebased(root)
                if replacement.path != root.path || replacement.path == new.path,
                   let fresh = try? FolderLink(replacement) {
                    updated[i].bookmark = fresh.bookmark
                    updated[i].name = fresh.name
                    changed = true
                    if session != nil { browser.sessions[updated[i].id] = FolderSession(updated[i]) }
                }
            }
            if let session = browser.sessions[updated[i].id] {
                session.current = session.current.map(rebased)
                session.back = session.back.map(rebased)
                session.forward = session.forward.map(rebased)
            }
        }
        if changed { options.folders = updated; saveOptions(); bar.needsDisplay = true }
        if folder != nil { browser.stop() }
    }
}
