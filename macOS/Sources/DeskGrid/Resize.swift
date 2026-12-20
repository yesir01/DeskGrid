import AppKit

final class ResizeGrip: TopView {
    weak var pane: Pane?
    let upper: Bool
    private var start: (mouse: CGPoint, frame: CGRect)?
    init(upper: Bool = false) {
        self.upper = upper
        super.init(frame:CGRect(x:0,y:0,width:20,height:20))
        toolTip = "拖动调整分组大小"
        isHidden = true
        addTrackingArea(NSTrackingArea(rect:.zero,options:[.activeAlways,.cursorUpdate,.inVisibleRect],owner:self))
    }
    required init?(coder: NSCoder) { fatalError() }
    private var cursor: NSCursor {
        if #available(macOS 15, *) {
            return .frameResize(position:upper ? .topRight : .bottomRight,directions:.all)
        }
        return .crosshair
    }
    override func cursorUpdate(with event: NSEvent) { cursor.set() }
    override func resetCursorRects() { addCursorRect(bounds,cursor:cursor) }
    override func draw(_ dirtyRect: NSRect) {
        NSColor.white.withAlphaComponent(0.72).setStroke()
        let path = NSBezierPath()
        path.lineWidth = 1.5
        path.lineCapStyle = .round
        for offset: CGFloat in [5,10] {
            path.move(to:CGPoint(x:offset,y:upper ? 5 : 15))
            path.line(to:CGPoint(x:15,y:upper ? 20-offset : offset))
        }
        path.stroke()
    }
    override func mouseDown(with event: NSEvent) {
        guard let p = pane, !p.options.locked, !p.roll.moving, p.roll.height > 40 else { return }
        start = (NSEvent.mouseLocation,p.panel.frame)
        p.host.dragging = true
        p.panel.orderFrontRegardless()
    }
    override func mouseDragged(with event: NSEvent) {
        guard let p = pane, let start else { return }
        let mouse = NSEvent.mouseLocation
        p.resize(from:start.frame,dx:mouse.x-start.mouse.x,dy:mouse.y-start.mouse.y,upper:upper)
    }
    override func mouseUp(with event: NSEvent) {
        guard let p = pane, let start else { return }
        self.start = nil
        if p.panel.frame != start.frame {
            p.saveLocation()
            p.saveOptions()
        }
        p.host.dragging = false
        p.host.check()
    }
}

extension Pane {
    func resize(from frame: CGRect, dx: CGFloat, dy: CGFloat, upper: Bool) {
        guard !options.locked else { return }
        let maxHeight = upper ? host.area.maxY-frame.minY : frame.maxY-host.area.minY
        let w = min(host.area.maxX-frame.minX,max(240,(frame.width+dx).rounded()))
        let h = min(maxHeight,max(100,(frame.height+(upper ? dy : -dy)).rounded()))
        let top = upper ? frame.minY+h : frame.maxY
        anchor = CGPoint(x:frame.minX,y:up ? top-h+40 : top)
        options.size = CGSize(width:w,height:h)
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        if width != w {
            width = w
            layoutGrid()
        }
        full = h
        scroll.frame.size = CGSize(width:w,height:h-40)
        fitGridToViewport()
        aim(h,instant:true)
        CATransaction.commit()
    }
    func layoutGrid() {
        grid.columns = max(1,Int((width-34)/77))
        fitGridToViewport()
    }
    func fitGridToViewport() {
        grid.frame = CGRect(x:0,y:0,width:width,height:max(grid.contentHeight,scroll.contentView.bounds.height))
        grid.removeAllToolTips()
        if host.files.root != nil && !options.masked { grid.addToolTip(grid.bounds,owner:grid,userData:nil) }
        grid.needsDisplay = true
    }
    func resetSize() {
        options.size = nil
        width = min(defaultWidth,host.area.width)
        anchor.x = min(anchor.x,host.area.maxX-width)
        full = 40
        layoutGrid()
        refit()
        saveLocation()
        saveOptions()
    }
    func placeGrips() {
        let hide = options.locked || roll.moving || roll.height <= 40
        for handle in [grip,upperGrip] {
            handle.isHidden = hide || (handle.upper && !up)
            if !handle.isHidden {
                handle.frame.origin = CGPoint(x:width-20,y:handle.upper ? 0 : bounds.height-20)
            }
        }
    }
}
