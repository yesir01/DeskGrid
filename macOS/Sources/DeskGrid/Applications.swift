import AppKit
import UniformTypeIdentifiers
import DeskGridCore

extension Pane {
    var canAddApps: Bool { kind == 4 && folder == nil && host.files.root != nil && !options.masked }

    func chooseApps() {
        guard canAddApps else { return }
        let picker = NSOpenPanel()
        picker.title = "添加应用"
        picker.prompt = "添加"
        picker.message = "可按住 ⌘ 多选。只添加快捷方式，应用保留在原位置。"
        picker.directoryURL = URL(fileURLWithPath:"/Applications",isDirectory:true)
        picker.allowedContentTypes = [.applicationBundle]
        picker.allowsMultipleSelection = true
        picker.canChooseDirectories = false
        picker.canChooseFiles = true
        picker.treatsFilePackagesAsDirectories = false
        let before = host.menuOpen
        host.menuOpen = true
        defer { host.menuOpen = before; host.check() }
        NSApp.activate(ignoringOtherApps:true)
        if picker.runModal() == .OK { _ = addApplications(picker.urls) }
    }
    @discardableResult func addApplications(_ urls: [URL]) -> Bool {
        guard canAddApps else { return false }
        guard host.files.addApps(urls) > 0 else {
            NSSound.beep()
            return false
        }
        if !options.hover && roll.target == 40 { aim(full) }
        return true
    }
    func apps(from sender: NSDraggingInfo) -> [URL] {
        guard canAddApps else { return [] }
        return sender.draggingPasteboard.readObjects(forClasses:[NSURL.self],options:[
            .urlReadingFileURLsOnly:true,
            .urlReadingContentsConformToTypes:[UTType.applicationBundle.identifier]
        ]) as? [URL] ?? []
    }
}
