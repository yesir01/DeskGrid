import AppKit
import DeskGridCore

final class Library {
    weak var host: Host?
    private(set) var root: URL?
    private var entries = [Entry]()
    var shortcutDefaults: UserDefaults = .standard
    private var shortcuts = [Entry]()
    private var shortcutKey: String { "apps."+pinKey }
    private var pins = [String:Int]()
    private var undoStack = [[String:Int]]()
    private var observer: DispatchSourceFileSystemObject?
    private var pending: DispatchWorkItem?
    private var generation = 0
    private var scoped = false
    private let queue = DispatchQueue(label:"DeskGrid.scan",qos:.userInitiated)
    private var pinKey = ""
    var groups = Array(repeating:[Entry](),count:5)
    var message = ""
    var canUndo: Bool { !undoStack.isEmpty }
    var remember: Bool { host?.testing == false }
    func choose() {
        let panel = NSOpenPanel()
        panel.canChooseFiles = false
        panel.canChooseDirectories = true
        panel.prompt = "整理此文件夹"
        panel.message = "自动归类只显示这一层的非隐藏项目。手动使用“移动到”或拖入文件夹会移动原件。"
        panel.directoryURL = FileManager.default.urls(for:.desktopDirectory,in:.userDomainMask).first
        NSApp.activate(ignoringOtherApps:true)
        if panel.runModal() == .OK, let url = panel.url { connect(url) }
    }
    let desktop = FileManager.default.urls(for:.desktopDirectory,in:.userDomainMask)[0]
    var isDesktop: Bool { root?.standardizedFileURL.path == desktop.standardizedFileURL.path }
    func restore() {
        for event in [NSWorkspace.didMountNotification,NSWorkspace.didUnmountNotification,NSWorkspace.didRenameVolumeNotification] {
            NSWorkspace.shared.notificationCenter.addObserver(forName:event,object:nil,queue:.main) { [weak self] _ in
                if self?.isDesktop == true { self?.refresh() }
            }
        }
        guard remember, let data = UserDefaults.standard.data(forKey:"sourceBookmark") else { connect(desktop); return }
        var stale = false
        do {
            let url = try URL(resolvingBookmarkData:data,options:[.withoutUI,.withoutMounting],
                              relativeTo:nil,bookmarkDataIsStale:&stale)
            connect(url)
        } catch {
            connect(desktop)
        }
    }
    func disconnect() {
        generation += 1
        pending?.cancel()
        observer?.cancel()
        observer = nil
        if scoped { root?.stopAccessingSecurityScopedResource() }
        scoped = false
        root = nil
        entries = []
        shortcuts = []
        pins = [:]
        undoStack.removeAll()
        groups = Entry.grouped([],pins:[:])
        message = ""
    }
    func connect(_ url: URL) {
        disconnect()
        scoped = url.startAccessingSecurityScopedResource()
        root = url
        pinKey = "pins."+url.standardizedFileURL.path
        if remember { pins = UserDefaults.standard.dictionary(forKey:pinKey) as? [String:Int] ?? [:] }
        reloadApps()
        message = "正在读取…"
        host?.paused = false
        host?.rebuild()
        refresh()
    }
    private func watch(_ url: URL) {
        guard observer == nil else { return }
        let fd = open(url.path,O_EVTONLY)
        guard fd >= 0 else { message = "自动刷新不可用，请手动刷新"; return }
        let source = DispatchSource.makeFileSystemObjectSource(fileDescriptor:fd,eventMask:[.write,.rename,.delete,.revoke,.attrib],queue:.main)
        source.setCancelHandler { close(fd) }
        source.setEventHandler { [weak self,weak sourceObject = source as AnyObject] in
            guard let self, let current = self.observer, current as AnyObject === sourceObject else { return }
            if !current.data.intersection([.rename,.delete,.revoke]).isEmpty {
                self.observer?.cancel()
                self.observer = nil
            }
            self.pending?.cancel()
            let task = DispatchWorkItem { [weak self] in self?.refresh() }
            self.pending = task
            DispatchQueue.main.asyncAfter(deadline:.now()+0.35,execute:task)
        }
        observer = source
        source.resume()
    }
    func refresh() {
        guard let root else { return }
        generation += 1
        let token = generation
        let includeDisks = isDesktop
        queue.async {
            let result = Result { try Entry.scan(root) + (includeDisks ? Entry.mountedDisks() : []) }
            DispatchQueue.main.async { [weak self] in
                guard let self, self.generation == token else { return }
                switch result {
                case .success(let list):
                    self.entries = list
                    self.message = ""
                    self.watch(root)
                    if self.remember {
                        if let data = try? root.bookmarkData(options:.minimalBookmark,includingResourceValuesForKeys:nil,relativeTo:nil) {
                            UserDefaults.standard.set(data,forKey:"sourceBookmark")
                        } else {
                            UserDefaults.standard.removeObject(forKey:"sourceBookmark")
                            self.message = "无法记住目录，下次请重新选择"
                        }
                    }
                case .failure:
                    self.message = "无法读取，请检查权限或重新选择"
                    self.entries = []
                }
                self.publish()
            }
        }
    }
    private var combined: [Entry] {
        let present = Set(entries.map { $0.url.standardizedFileURL.path })
        return (entries + shortcuts.filter { !present.contains($0.url.path) }).sorted {
            $0.url.lastPathComponent.localizedStandardCompare($1.url.lastPathComponent) == .orderedAscending
        }
    }
    @discardableResult func addApps(_ urls: [URL]) -> Int {
        var paths = Set(combined.map { $0.url.standardizedFileURL.path })
        let added = urls.compactMap(Entry.shortcut).filter { paths.insert($0.url.path).inserted }
        guard !added.isEmpty else { return 0 }
        shortcuts += added
        saveApps()
        return added.count
    }
    func removeApp(_ entry: Entry) { removeApps([entry]) }
    func removeApps(_ items: [Entry]) {
        let ids = Set(items.filter(\.isShortcut).map(\.id))
        guard !ids.isEmpty else { return }
        shortcuts.removeAll { ids.contains($0.id) }
        for id in ids {
            pins.removeValue(forKey:id)
            for i in undoStack.indices { undoStack[i].removeValue(forKey:id) }
        }
        saveApps()
    }
    func reloadApps() {
        let paths = shortcutDefaults.stringArray(forKey:shortcutKey) ?? []
        shortcuts = paths.compactMap { Entry.shortcut(URL(fileURLWithPath:$0)) }
    }
    private func saveApps() {
        shortcutDefaults.set(shortcuts.map { $0.url.path },forKey:shortcutKey)
        save()
    }
    func pinMovedItems(_ urls: [URL],to kind: Int) {
        for url in urls {
            guard let id = Entry.identity(at:url) else { continue }
            pins[id] = kind
            for i in undoStack.indices { undoStack[i][id] = kind }
        }
        if remember { UserDefaults.standard.set(pins,forKey:pinKey) }
    }
    func assign(_ entry: Entry,to kind: Int?) { assign([entry],to:kind) }
    func assign(_ items: [Entry],to kind: Int?) {
        let available = Set(combined.map(\.id))
        let changed = items.filter { available.contains($0.id) && pins[$0.id] != kind }
        guard !changed.isEmpty else { return }
        undoStack.append(pins)
        if undoStack.count > 30 { undoStack.removeFirst() }
        for item in changed { pins[item.id] = kind }
        save()
    }
    func undo() {
        if let previous = undoStack.popLast() { pins = previous; save() }
    }
    func pinned(_ entry: Entry) -> Int? { pins[entry.id] }
    private func save() {
        if remember { UserDefaults.standard.set(pins,forKey:pinKey) }
        publish()
    }
    private func publish() {
        groups = Entry.grouped(combined,pins:pins)
        host?.panes.filter { $0.folder == nil }.forEach { $0.populate(ifChanged:true) }
        host?.makeMenu()
        if CommandLine.arguments.contains("--report-counts") {
            let counts = groups.map { String($0.count) }.joined(separator:",")
            fputs("DeskGrid desktop=\(isDesktop) counts=\(counts) status=\(message)\n",stderr)
        }
    }
}
