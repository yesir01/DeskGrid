import AppKit
import DeskGridCore

final class FileClipboard {
    let board: NSPasteboard
    private var cutItems = [Entry]()
    private var stamp = -1
    var busy = false
    init(testing: Bool) { board = testing ? NSPasteboard.withUniqueName() : .general }
    var cuts: [Entry] { !cutItems.isEmpty && board.changeCount == stamp ? cutItems : [] }
    var cutIDs: Set<String> { Set(cuts.map(\.id)) }
    func write(_ entries: [Entry], cutting: Bool) {
        guard !entries.isEmpty else { return }
        board.clearContents()
        guard board.writeObjects(entries.map { $0.url as NSURL }) else { return }
        cutItems = cutting ? entries : []
        stamp = board.changeCount
    }
    func cancelCut() {
        if !cuts.isEmpty { board.clearContents() }
        cutItems = []
    }
    func subtract(_ completed: [Entry]) {
        let ids = Set(completed.map(\.id))
        guard !ids.isDisjoint(with:cutIDs) else { return }
        let remaining = cuts.filter { !ids.contains($0.id) }
        if remaining.isEmpty { cancelCut() } else { write(remaining,cutting:true) }
    }
    var urls: [URL] {
        board.readObjects(forClasses:[NSURL.self],options:[.urlReadingFileURLsOnly:true]) as? [URL] ?? []
    }
}

extension Host {
    func redrawCut() {
        for p in panes { p.grid.needsDisplay = true }
    }
    func report(_ error: Error) {
        guard !testing else { return }
        NSApp.activate(ignoringOtherApps:true)
        NSAlert(error:error).runModal()
    }
    func refreshAfterEdit() {
        files.refresh()
        for p in panes where p.folder != nil { p.refreshFolder() }
    }
}

extension Pane: NSSearchFieldDelegate {
    var searching: Bool { !search.isHidden }
    var query: String { searching ? search.stringValue.trimmingCharacters(in:.whitespacesAndNewlines) : "" }
    func beginSearch() {
        guard !options.masked else { return }
        if roll.target == 40 { aim(full) }
        search.isHidden = false
        bar.needsDisplay = true
        panel.makeKey()
        panel.makeFirstResponder(search)
        search.selectText(nil)
    }
    func endSearch() {
        guard searching else { return }
        panel.makeFirstResponder(self)
        search.stringValue = ""
        search.isHidden = true
        populate()
    }
    func controlTextDidChange(_ obj: Notification) {
        populate()
        grid.scroll(.zero)
    }
    func control(_ control: NSControl, textView: NSTextView, doCommandBy selector: Selector) -> Bool {
        if selector == #selector(NSResponder.cancelOperation(_:)) { endSearch(); return true }
        if selector == #selector(NSResponder.insertNewline(_:)) {
            panel.makeFirstResponder(self)
            if let first = grid.entries.first { host.select(first,in:grid) }
            return true
        }
        return false
    }
    func keyCommand(_ event: NSEvent) -> Bool {
        let flags = event.modifierFlags.intersection([.command,.control,.option,.shift])
        let key = event.charactersIgnoringModifiers?.lowercased() ?? ""
        if flags == .command && key == "f" { beginSearch(); return true }
        if let editor = panel.firstResponder as? NSTextView {
            guard flags == .command else { return false }
            switch key {
            case "x": editor.cut(nil)
            case "c": editor.copy(nil)
            case "v": editor.paste(nil)
            case "a": editor.selectAll(nil)
            default: return false
            }
            return true
        }
        if flags.isEmpty && event.keyCode == 53 {
            if grid.box != nil { grid.finishBox(cancel:true) }
            else if searching { endSearch() }
            else { host.clipboard.cancelCut(); host.redrawCut(); host.select(nil,in:grid) }
            return true
        }
        guard !options.masked else { return false }
        let selected = grid.selected
        if (flags == .command || flags.isEmpty) && [51,117].contains(event.keyCode) {
            if !event.isARepeat { confirmDelete(selected) }
            return true
        }
        if flags.isEmpty && [36,76].contains(event.keyCode), selected.count == 1, let file = selected.first {
            if !event.isARepeat { renameItem(file) }
            return true
        }
        guard flags == .command else { return false }
        switch key {
        case "[" where folder != nil: travel(.back)
        case "]" where folder != nil: travel(.forward)
        case "a": grid.selectAllItems()
        case "r": refresh()
        case "v": if !event.isARepeat { pasteFiles() }
        case "x","c":
            guard !selected.isEmpty else { NSSound.beep(); return true }
            host.clipboard.write(selected,cutting:key == "x")
            host.redrawCut()
        default: return false
        }
        return true
    }
    func pasteFiles() {
        let clipboard = host.clipboard
        guard !options.masked, !clipboard.busy,
              let directory = folder == nil ? host.files.root : folder?.current else { NSSound.beep(); return }
        let pin = folder == nil ? kind : nil
        let cuts = clipboard.cuts
        if !cuts.isEmpty {
            let local = cuts.filter {
                $0.url.deletingLastPathComponent().standardizedFileURL.path == directory.standardizedFileURL.path ||
                (pin != nil && !$0.movable)
            }
            if let pin { host.files.assign(local,to:pin) }
            clipboard.subtract(local)
            let pending = clipboard.cuts
            host.redrawCut()
            guard !pending.isEmpty else { return }
            clipboard.busy = true
            host.transfer(pending,to:directory,pin:pin,moving:true) { [weak self] moved in
                clipboard.busy = false
                if clipboard.cuts == pending { clipboard.subtract(moved) }
                self?.host.redrawCut()
            }
            return
        }
        let urls = clipboard.urls
        guard !urls.isEmpty else { NSSound.beep(); return }
        do {
            let entries = try urls.map(Entry.external)
            clipboard.busy = true
            host.transfer(entries,to:directory,pin:pin,moving:false) { _ in clipboard.busy = false }
        } catch { host.report(error) }
    }
    func renameItem(_ entry: Entry) {
        guard entry.movable else { NSSound.beep(); return }
        let before = host.menuOpen
        host.menuOpen = true
        defer { host.menuOpen = before; host.check() }
        guard let name = prompt("重命名文件或文件夹",initial:entry.url.lastPathComponent,file:true),
              name != entry.url.lastPathComponent else { return }
        performRename(entry,to:name)
    }
    func performRename(_ entry: Entry,to name: String) {
        let owner = host
        DispatchQueue.global(qos:.userInitiated).async {
            let result = Result { try entry.renamed(to:name) }
            DispatchQueue.main.async {
                switch result {
                case .success(let url):
                    owner.clipboard.subtract([entry])
                    if entry.kind == 0 {
                        for p in owner.panes { p.rebaseFolders(from:entry.url,to:url) }
                    }
                    owner.refreshAfterEdit()
                case .failure(let error): owner.report(error)
                }
            }
        }
    }
}
