import AppKit
import DeskGridCore

extension Host {
    func verifyFiles() {
        precondition(testing)
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString,isDirectory:true)
        try! fm.createDirectory(at:root,withIntermediateDirectories:false)
        let original = root.appendingPathComponent("周报.txt")
        let data = Data("DeskGrid".utf8)
        try! data.write(to:original)
        let suite = "DeskGrid.test."+UUID().uuidString
        files.shortcutDefaults = UserDefaults(suiteName:suite)!
        files.connect(root)
        waitUntil({ self.files.groups[1].count == 1 }) {
            let entry = self.files.groups[1][0]
            let docs = self.panes.first { $0.kind == 1 }!
            let folders = self.panes.first { $0.kind == 0 }!
            docs.move(to:CGPoint(x:folders.anchor.x+3,y:folders.anchor.y-43),enabled:true)
            precondition(docs.footprint.maxY == folders.footprint.minY && docs.anchor.x == folders.anchor.x)
            self.guides.hide()
            self.verifyMenus(docs)
            let apps = self.panes.first { $0.kind == 4 }!
            let calc = URL(fileURLWithPath:"/System/Applications/Calculator.app")
            let text = URL(fileURLWithPath:"/System/Applications/TextEdit.app")
            precondition(apps.groupMenu().item(withTitle:"添加应用…") != nil)
            precondition(apps.addApplications([calc,text,calc,original]))
            precondition(apps.grid.count == 2 && self.files.addApps([calc]) == 0)
            self.files.reloadApps()
            self.files.removeApp(entry)
            precondition(apps.grid.count == 2)
            for app in apps.grid.entries {
                let menu = apps.grid.fileMenu(app)
                let index = menu.indexOfItem(withTitle:"移除快捷方式")
                precondition(index >= 0)
                self.executeDeletion(DeletionPlan([app]))
                precondition(fm.fileExists(atPath:app.url.path))
            }
            precondition(apps.grid.count == 0 && docs.grid.count == 1)
            self.files.shortcutDefaults.removePersistentDomain(forName:suite)
            print("OK shortcuts, reload, deduplication, removal, original apps")
            self.files.assign(entry,to:3)
            precondition(docs.grid.count == 0 && self.files.groups[3].count == 1)
            self.files.undo()
            precondition(docs.grid.count == 1 && self.files.groups[3].isEmpty)
            self.files.assign(entry,to:2)
            let renamed = root.appendingPathComponent("新周报.txt")
            try! fm.moveItem(at:original,to:renamed)
            self.waitUntil({ self.files.groups[2].first?.url.lastPathComponent == "新周报.txt" }) {
                self.files.assign(self.files.groups[2][0],to:nil)
                precondition(docs.grid.count == 1)
                self.verifyFolderTabs(docs,root:root) {
                    self.verifyCommands(docs, root:root) {
                        self.files.disconnect()
                        let contents = try! Data(contentsOf:renamed)
                        precondition(contents == data)
                        try! fm.removeItem(at:root)
                        print("OK live folder, snap, pin, undo, watcher, rename, disconnect, contents")
                        NSApp.terminate(nil)
                    }
                }
            }
        }
    }
    func waitUntil(_ condition: @escaping () -> Bool, remaining: Int = 80, then: @escaping () -> Void) {
        if condition() { then(); return }
        precondition(remaining > 0,"File integration timed out")
        DispatchQueue.main.asyncAfter(deadline:.now()+0.1) {
            self.waitUntil(condition,remaining:remaining-1,then:then)
        }
    }
}
