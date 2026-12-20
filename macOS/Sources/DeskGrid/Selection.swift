import AppKit
import DeskGridCore

struct SelectionBox {
    let start: CGPoint
    let original: Set<String>
    let adding: Bool
    var rect = CGRect.zero
}

extension Grid {
    var selected: [Entry] { entries.filter { selection.contains($0.id) } }
    var selectedID: String? {
        get { selection.count == 1 ? selection.first : nil }
        set {
            selection = newValue.map { [$0] } ?? []
            anchorID = newValue
        }
    }
    func selectAllItems() {
        guard let p = pane, !p.options.masked else { return }
        p.host.select(nil,in:self)
        selection = Set(entries.map(\.id))
        anchorID = entries.first?.id
    }
    func tile(_ index: Int) -> CGRect {
        let w = (bounds.width-24)/CGFloat(columns)
        return CGRect(x:14+CGFloat(index%columns)*w,y:4+CGFloat(index/columns)*78,width:w-4,height:74)
    }
    func beginSelection(_ point: CGPoint, flags: NSEvent.ModifierFlags, clicks: Int) {
        guard let p = pane, !p.options.masked else { return }
        for other in p.host.panes where other !== p { other.grid.selectedID = nil }
        dragFile = nil
        collapseOnRelease = nil
        let cmd = flags.contains(.command), shift = flags.contains(.shift)
        guard let hit = entry(at:point) else {
            box = SelectionBox(start:point,original:selection,adding:cmd || shift)
            if !cmd && !shift { selectedID = nil }
            p.host.dragging = true
            return
        }
        if shift, let anchorID, let a = entries.firstIndex(where:{ $0.id == anchorID }),
           let b = entries.firstIndex(of:hit) {
            let range = Set(entries[min(a,b)...max(a,b)].map(\.id))
            selection = cmd ? selection.union(range) : range
        } else if cmd {
            selection.formSymmetricDifference([hit.id])
            anchorID = hit.id
        } else if selection.contains(hit.id) && selection.count > 1 && clicks == 1 {
            collapseOnRelease = hit.id
        } else {
            selectedID = hit.id
        }
        if clicks == 2 && !cmd && !shift { openFile(hit); return }
        guard selection.contains(hit.id) else { return }
        draggedFromFolder = p.folder != nil
        fileStart = NSEvent.mouseLocation
        dragFile = hit
    }
    func extendBox(_ point: CGPoint) {
        guard var box else { return }
        let rect = CGRect(x:min(point.x,box.start.x),y:min(point.y,box.start.y),
                          width:abs(point.x-box.start.x),height:abs(point.y-box.start.y))
        box.rect = rect
        self.box = box
        let first = max(0,Int(rect.minY/78)-1)*columns
        let end = min(entries.count,(max(0,Int(rect.maxY/78))+1)*columns)
        var hits = Set<String>()
        if first < end {
            for i in first..<end where rect.intersects(tile(i)) { hits.insert(entries[i].id) }
        }
        selection = box.adding ? box.original.union(hits) : hits
        needsDisplay = true
    }
    func finishBox(cancel: Bool = false) {
        guard let box else { return }
        if cancel { selection = box.original.intersection(entries.map(\.id)) }
        anchorID = selected.first?.id
        self.box = nil
        needsDisplay = true
        pane?.host.dragging = false
        pane?.host.check()
    }
    func drawBox() {
        guard let rect = box?.rect, !rect.isEmpty else { return }
        NSColor.systemBlue.withAlphaComponent(0.23).setFill()
        rect.fill()
        NSColor.systemCyan.setStroke()
        let outline = NSBezierPath(rect:rect)
        outline.lineWidth = 1
        outline.stroke()
    }
}
