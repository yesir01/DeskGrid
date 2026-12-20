import AppKit

extension Host {
    func verifyMenus(_ p: Pane) {
        precondition(testing)
        p.aim(p.full,instant:true)
        p.panel.display()
        let title = CGPoint(x:50,y:20), blank = CGPoint(x:310,y:70), file = CGPoint(x:50,y:70)
        let menu = p.contextMenu(at:title)
        precondition(menu.item(withTitle:"锁定位置") != nil)
        precondition(p.contextMenu(at:blank).item(withTitle:"悬停自动展开") != nil)
        precondition(p.contextMenu(at:file).item(withTitle:"复制路径") != nil)
        for title in ["收起分组","展开分组","移开后收起延迟","筛选文件名…","外观","添加应用…"] {
            precondition(menu.item(withTitle:title) == nil)
        }
        func invoke(_ title: String) {
            let menu = p.groupMenu()
            let index = menu.indexOfItem(withTitle:title)
            precondition(index >= 0)
            menu.performActionForItem(at:index)
        }
        invoke("锁定位置")
        precondition(p.options.locked)
        invoke("锁定位置")
        invoke("隐私遮罩")
        precondition(p.options.masked && p.contextMenu(at:file).item(withTitle:"打开") == nil)
        invoke("隐私遮罩")
        precondition(!p.options.masked)
        if CommandLine.arguments.contains("--verify-popup") {
            for (point,control,expected) in [(title,false,"刷新"),(blank,false,"锁定位置"),(blank,true,"锁定位置"),(file,false,"复制路径"),(CGPoint(x:p.width-19,y:20),false,"排序")] {
                let more = point.x > p.width-38
                let event = NSEvent.mouseEvent(with:control || more ? .leftMouseDown : .rightMouseDown,
                    location:p.convert(point,to:nil),modifierFlags:control ? .control : [],
                    timestamp:clockNow(),windowNumber:p.panel.windowNumber,context:nil,
                    eventNumber:1,clickCount:1,pressure:1)!
                let probe = MenuProbe(expected)
                let token = NotificationCenter.default.addObserver(forName:NSMenu.didBeginTrackingNotification,object:nil,queue:nil) { note in
                    probe.track(note)
                }
                if more { p.bar.mouseDown(with:event) } else { p.panel.sendEvent(event) }
                NotificationCenter.default.removeObserver(token)
                precondition(probe.matched && !self.menuOpen)
            }
            print("OK NSMenu tracking: right click, blank, control click, file, more")
        }
        p.aim(40,instant:true)
        print("OK menu targeting, lock, mask, simplified menu")
    }
}

private final class MenuProbe {
    let expected: String
    var matched = false
    init(_ expected: String) { self.expected = expected }
    func track(_ note: Notification) {
        guard let menu = note.object as? NSMenu else { return }
        matched = menu.item(withTitle:expected) != nil
        let timer = Timer(timeInterval:0.12,repeats:false) { _ in menu.cancelTracking() }
        RunLoop.main.add(timer,forMode:.eventTracking)
        RunLoop.main.add(timer,forMode:.common)
    }
}
