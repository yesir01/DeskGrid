import AppKit
import DeskGridCore

final class Host: NSObject, NSApplicationDelegate, NSMenuDelegate {
    let data = try! Fixtures.load()
    var area = CGRect.zero, scale = 2.0
    var scene = 0, count = 5
    var mirror = false, paused = false, dragging = false, menuOpen = false
    var panes = [Pane]()
    var link: CADisplayLink?
    var checkingUpdate = false
    var status: NSStatusItem!
    let guides = Guides()
    let files = Library()
    lazy var clipboard = FileClipboard(testing:testing)
    let testing = CommandLine.arguments.contains("--verify")
    func applicationDidFinishLaunching(_ notification: Notification) {
        status = NSStatusBar.system.statusItem(withLength:NSStatusItem.variableLength)
        status.button?.image = NSImage(systemSymbolName:"square.grid.2x2", accessibilityDescription:"桌格")
        status.button?.toolTip = "桌格"
        files.host = self
        if testing { rebuild() } else { files.restore() }
        Timer.scheduledTimer(withTimeInterval:0.18,repeats:true) { [weak self] _ in self?.check() }
        if testing { DispatchQueue.main.async { self.verifyClock() } }
    }
    func applicationDidChangeScreenParameters(_ notification: Notification) { if status != nil { rebuild() } }
    func menuWillOpen(_ menu: NSMenu) { menuOpen = true; syncPreferences(menu) }
    func menuDidClose(_ menu: NSMenu) { menuOpen = false; check() }
    func rebuild() {
        link?.invalidate()
        panes.forEach {
            $0.browser.stop()
            $0.panel.orderOut(nil)
            $0.panel.contentView = nil
        }
        panes.removeAll()
        dragging = false
        menuOpen = false
        guides.hide()
        makeMenu()
        showPanels()
    }
    func makeMenu() {
        let menu = NSMenu()
        menu.delegate = self
        func item(_ title: String,_ tag: Int, _ checked: Bool = false) {
            let entry = menu.addItem(withTitle:title,action:#selector(command(_:)),keyEquivalent:"")
            entry.tag = tag
            entry.target = self
            entry.state = checked ? .on : .off
        }
        status.button?.toolTip = "桌格"
        for p in panes where p.options.hidden {
            item("恢复分组 · "+p.displayTitle,100+p.kind)
        }
        if menu.items.count > 0 { menu.addItem(.separator()) }
        item("开机自启",30)
        item("检查更新…",31)
        menu.addItem(.separator())
        item("退出桌格",16)
        syncPreferences(menu)
        status.menu = menu
    }
    func showPanels() {
        guard testing || files.root != nil, !paused, let screen = NSScreen.screens.first else { return }
        area = screen.visibleFrame
        scale = screen.backingScaleFactor
        link = screen.displayLink(target:self,selector:#selector(frame))
        link?.isPaused = true
        link?.add(to:.main,forMode:.common)
        panes = [Pane(self,group:nil)] + data.scenes[files.root == nil ? scene : 0].groups.map { Pane(self,group:$0) }
        for p in panes where !p.options.hidden { p.panel.orderFrontRegardless() }
        makeMenu()
    }
    @objc func command(_ item: NSMenuItem) {
        switch item.tag {
        case 100...104:
            if let p = panes.first(where:{ $0.kind == item.tag-100 }) {
                p.options.hidden = false
                p.applyOptions()
            }
            return
        case 30: toggleLogin()
        case 31: checkUpdates()
        case 16: NSApp.terminate(nil); return
        default: return
        }
    }
    func check() {
        guard !testing, !dragging, !menuOpen, !paused, !panes.isEmpty else { return }
        let point = NSEvent.mouseLocation
        let top = NSWindow.windowNumber(at:point,belowWindowWithWindowNumber:0)
        update(panes.first { $0.panel.windowNumber == top })
    }
    func update(_ active: Pane?) {
        let now = clockNow()
        for p in panes where p.options.hover && !p.options.hidden {
            if p === active {
                if !p.hover.inside {
                    p.hover.enter()
                    p.panel.orderFrontRegardless()
                    if p.roll.height == 40 { p.refit() }
                    if !p.hover.suppressed { p.aim(p.full) }
                }
            } else if p.hover.inside && !(p.searching && p.panel.isKeyWindow) {
                p.hover.leave(now:now,delay:0)
            }
            if p.hover.due(now) { p.aim(40) }
        }
    }
    @objc func frame() {
        let now = clockNow()
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        for p in panes where p.roll.moving {
            p.roll.tick(now)
            p.place()
        }
        CATransaction.commit()
        link?.isPaused = !panes.contains { $0.roll.moving }
    }
    func verifyClock() {
        let p = panes[1]
        update(p)
        DispatchQueue.main.asyncAfter(deadline:.now()+0.55) {
            precondition(p.panel.frame.height == p.full)
            self.update(nil)
            DispatchQueue.main.asyncAfter(deadline:.now()+0.55) {
                precondition(p.panel.frame.height == 40 && self.link?.isPaused == true)
                print("OK display link")
                self.verify()
            }
        }
    }
    func verify() {
        verifyMovedHover()
        verifyResizing()
        for i in data.scenes.indices {
            scene = i
            for bottom in [false,true] {
                mirror = bottom
                count = 35
                rebuild()
                let groups = Array(panes.dropFirst())
                for id in data.scenes[i].order {
                    let p = groups[id]
                    update(p)
                    p.roll.tick(clockNow()+1)
                    p.place()
                    precondition(p.panel.isVisible && !p.panel.isKeyWindow && p.up == bottom)
                    precondition(abs(p.panel.frame.height-p.full) < 1)
                    if p.hasPortal {
                        p.select(true)
                        let h = p.full
                        if i == 0 && !bottom && CommandLine.arguments.contains("--preview") {
                            p.roll.tick(clockNow()+1)
                            p.place()
                            p.panel.display()
                            let bitmap = p.bitmapImageRepForCachingDisplay(in:p.bounds)!
                            p.cacheDisplay(in:p.bounds,to:bitmap)
                            try! bitmap.representation(using:.png,properties:[:])!.write(to:URL(fileURLWithPath:"preview.png"))
                        }
                        p.navigate(true)
                        precondition(p.grid.count == 0 && p.full == h)
                        p.navigate(false)
                        precondition(p.grid.count == 40)
                        p.select(false)
                    }
                    update(nil)
                    p.roll.tick(clockNow()+1)
                    p.place()
                    precondition(p.panel.frame.height == 40)
                }
                print("OK",groups.count,bottom ? "up" : "down")
            }
        }
        let previous = panes
        paused = true
        rebuild()
        precondition(previous.allSatisfy { !$0.panel.isVisible })
        print("OK pause")
        verifyFiles()
    }
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let host = Host()
app.delegate = host
app.run()
