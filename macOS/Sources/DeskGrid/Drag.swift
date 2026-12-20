import AppKit
import DeskGridCore

final class Guides {
    let x = Panel(), y = Panel()
    init() {
        for line in [x,y] {
            line.ignoresMouseEvents = true
            line.backgroundColor = .cyan
            line.level = NSWindow.Level(rawValue:desktopLevel.rawValue+1)
        }
    }
    func hide() { x.orderOut(nil); y.orderOut(nil) }
    func show(_ magnet: Magnet, in area: CGRect) {
        if let v = magnet.vertical {
            x.setFrame(CGRect(x:min(v,area.maxX-1),y:area.minY,width:1,height:area.height),display:true)
            if !x.isVisible { x.orderFrontRegardless() }
        } else { x.orderOut(nil) }
        if let h = magnet.horizontal {
            y.setFrame(CGRect(x:area.minX,y:min(h,area.maxY-1),width:area.width,height:1),display:true)
            if !y.isVisible { y.orderFrontRegardless() }
        } else { y.orderOut(nil) }
    }
}

extension Pane {
    var footprint: CGRect {
        let h = !options.hover && roll.target > 40 ? full : 40
        return CGRect(x:anchor.x,y:anchor.y-(up ? 40 : h),width:width,height:h)
    }
    func move(to point: CGPoint, enabled: Bool) {
        let screen = NSScreen.screens.first
        let mm = CGDisplayScreenSize(CGMainDisplayID()).width
        let distance = mm > 100 && mm < 2000 ? 2*(screen?.frame.width ?? host.area.width)/mm : 6
        let raw = footprint.offsetBy(dx:point.x-anchor.x,dy:point.y-anchor.y)
        let rect = magnet.resolve(raw,neighbors:host.panes.filter { $0 !== self && !$0.options.hidden }.map(\.footprint),
                                  area:host.area,reach:distance,enabled:enabled)
        anchor = CGPoint(x:rect.minX,y:up ? rect.minY+40 : rect.maxY)
        host.guides.show(magnet,in:host.area)
        place()
    }
    var positionKey: String {
        let layout = host.files.root != nil ? "files" : "demo.\(host.scene).\(host.mirror)"
        return "position.\(layout).\(resident ? -1 : index)"
    }
    func saveLocation() {
        guard !host.testing else { return }
        UserDefaults.standard.set([anchor.x-host.area.minX,host.area.maxY-anchor.y,up ? 1.0 : 0.0] as [Double],forKey:positionKey)
    }
    func restoreLocation() {
        guard !host.testing, let values = UserDefaults.standard.array(forKey:positionKey) as? [Double], values.count == 3 else { return }
        anchor.x = min(host.area.maxX-width,max(host.area.minX,host.area.minX+CGFloat(values[0])))
        anchor.y = min(host.area.maxY,max(host.area.minY+40,host.area.maxY-CGFloat(values[1])))
        if resident || options.size != nil { up = values[2] == 1 }
    }
}
