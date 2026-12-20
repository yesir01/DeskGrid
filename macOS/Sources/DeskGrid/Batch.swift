import AppKit
import DeskGridCore

struct DeletionPlan {
    let files: [Entry]
    let shortcuts: [Entry]
    let skipped: Int
    init(_ items: [Entry]) {
        files = items.filter(\.movable)
        shortcuts = items.filter(\.isShortcut)
        skipped = items.count-files.count-shortcuts.count
    }
    var action: String {
        if files.isEmpty { return "移除快捷方式" }
        return shortcuts.isEmpty ? "移到废纸篓" : "删除所选项目"
    }
    var details: String {
        var lines = [String]()
        if !files.isEmpty {
            lines.append("将 \(files.count) 个原件移到废纸篓：")
            lines += files.prefix(5).map { $0.url.path }
            if files.count > 5 { lines.append("另有 \(files.count-5) 项") }
        }
        if !shortcuts.isEmpty { lines.append("仅移除 \(shortcuts.count) 个应用快捷方式，保留应用原件。") }
        if skipped > 0 { lines.append("跳过 \(skipped) 个挂载磁盘。") }
        return lines.joined(separator:"\n")
    }
}

extension Pane {
    func confirmDelete(_ items: [Entry]) {
        guard !options.masked, !items.isEmpty else { return }
        let plan = DeletionPlan(items)
        guard !plan.files.isEmpty || !plan.shortcuts.isEmpty else { NSSound.beep(); return }
        let alert = NSAlert()
        alert.messageText = plan.action+"？"
        alert.informativeText = plan.details
        alert.addButton(withTitle:"取消")
        alert.addButton(withTitle:plan.action)
        alert.alertStyle = .warning
        let prior = host.menuOpen
        host.menuOpen = true
        defer { host.menuOpen = prior; host.check() }
        NSApp.activate(ignoringOtherApps:true)
        guard alert.runModal() == .alertSecondButtonReturn else { return }
        host.executeDeletion(plan)
    }
}

extension Host {
    func executeDeletion(_ plan: DeletionPlan) {
        files.removeApps(plan.shortcuts)
        clipboard.subtract(plan.shortcuts)
        guard !plan.files.isEmpty else { redrawCut(); return }
        DispatchQueue.global(qos:.userInitiated).async {
            var done = [Entry]()
            var failures = [String]()
            for file in plan.files {
                do {
                    guard file.movable, Entry.identity(at:file.url) == file.id else { throw FileMoveError.unavailable }
                    try FileManager.default.trashItem(at:file.url,resultingItemURL:nil)
                    done.append(file)
                } catch { failures.append(file.url.lastPathComponent+" — "+error.localizedDescription) }
            }
            let removed = done, errors = failures
            DispatchQueue.main.async {
                self.clipboard.subtract(removed)
                self.refreshAfterEdit()
                self.reportBatch(errors)
            }
        }
    }
    func reportBatch(_ messages: [String]) {
        guard !messages.isEmpty, !testing else { return }
        let alert = NSAlert()
        alert.messageText = "有 \(messages.count) 项未完成"
        alert.informativeText = messages.prefix(6).joined(separator:"\n")
        NSApp.activate(ignoringOtherApps:true)
        alert.runModal()
    }
    func transfer(_ items: [Entry], to folder: URL, pin: Int?, moving: Bool,
                  completion: (([Entry]) -> Void)? = nil) {
        guard !items.isEmpty else { return }
        let root = files.root
        let scoped = folder.startAccessingSecurityScopedResource()
        DispatchQueue.global(qos:.userInitiated).async {
            var done = [(Entry,URL)]()
            var errors = [String]()
            for file in items {
                let sourceScope = file.url.startAccessingSecurityScopedResource()
                defer { if sourceScope { file.url.stopAccessingSecurityScopedResource() } }
                do {
                    let result = try moving ? file.move(into:folder) : file.copy(into:folder)
                    done.append((file,result))
                } catch { errors.append(file.url.lastPathComponent+" — "+error.localizedDescription) }
            }
            if scoped { folder.stopAccessingSecurityScopedResource() }
            let completed = done, failures = errors
            DispatchQueue.main.async {
                if let pin, self.files.root == root { self.files.pinMovedItems(completed.map { $0.1 },to:pin) }
                let successful = completed.map { $0.0 }
                if moving {
                    let ids = Set(successful.map(\.id))
                    for p in self.panes {
                        p.grid.selection.subtract(ids)
                        for session in p.browser.sessions.values { session.entries.removeAll { ids.contains($0.id) } }
                        for (entry,url) in completed where entry.kind == 0 { p.rebaseFolders(from:entry.url,to:url) }
                    }
                }
                self.refreshAfterEdit()
                completion?(successful)
                self.reportBatch(failures)
            }
        }
    }
}
