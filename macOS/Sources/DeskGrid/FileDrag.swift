import AppKit
import DeskGridCore

extension NSPasteboard.PasteboardType {
    static let deskGridItem = NSPasteboard.PasteboardType("local.deskgrid.reference")
}

extension Host {
    func select(_ entry: Entry?, in grid: Grid) {
        for p in panes { p.grid.selectedID = p.grid === grid ? entry?.id : nil }
    }
}

extension Grid: NSDraggingSource {
    func dragPayload(at local: CGPoint) -> [NSDraggingItem] {
        let referencesOnly = dragItems.contains { !$0.movable }
        return dragItems.enumerated().map { i,file in
            let item: NSDraggingItem
            if referencesOnly {
                let reference = NSPasteboardItem()
                reference.setString(file.id,forType:.deskGridItem)
                item = NSDraggingItem(pasteboardWriter:reference)
            } else {
                item = NSDraggingItem(pasteboardWriter:file.url as NSURL)
            }
            let icon = icons.object(forKey:file.url as NSURL)?.image ?? NSImage(named:NSImage.multipleDocumentsName)
            let offset = CGFloat(min(3,i))*4
            item.setDraggingFrame(CGRect(x:local.x-18+offset,y:local.y-18+offset,width:36,height:36),contents:icon)
            return item
        }
    }
    override func mouseDragged(with event: NSEvent) {
        if box != nil {
            _ = autoscroll(with:event)
            extendBox(convert(event.locationInWindow,from:nil))
            return
        }
        guard let file = dragFile, let p = pane, !p.options.masked, entries.contains(file), !p.host.dragging else { return }
        let mouse = NSEvent.mouseLocation
        guard hypot(mouse.x-fileStart.x,mouse.y-fileStart.y) >= 4 else { return }
        dragItems = selected
        guard !dragItems.isEmpty else { return }
        collapseOnRelease = nil
        p.host.dragging = true
        for other in p.host.panes where other !== p && !other.options.hidden && !other.resident {
            other.panel.orderFrontRegardless()
        }
        let session = beginDraggingSession(with:dragPayload(at:convert(event.locationInWindow,from:nil)),event:event,source:self)
        session.draggingFormation = .pile
    }
    override func mouseUp(with event: NSEvent) {
        if box != nil { finishBox() }
        if let id = collapseOnRelease { selectedID = id; collapseOnRelease = nil }
        if pane?.host.dragging != true { dragFile = nil }
    }
    func draggingSession(_ session: NSDraggingSession, sourceOperationMaskFor context: NSDraggingContext) -> NSDragOperation {
        if context == .withinApplication { return [.move,.generic] }
        return dragItems.allSatisfy(\.movable) ? [.move,.copy] : []
    }
    func draggingSession(_ session: NSDraggingSession, endedAt point: NSPoint, operation: NSDragOperation) {
        dragFile = nil
        dragItems = []
        guard let p = pane else { return }
        p.host.panes.forEach { $0.clearDrop() }
        p.host.dragging = false
        if operation.contains(.move) { p.refresh() }
        p.host.check()
    }
}

enum DropAction {
    case classify
    case move(URL,Int?)
    case addApps
    var operation: NSDragOperation {
        switch self {
        case .classify: return .generic
        case .move: return .move
        case .addApps: return .copy
        }
    }
}

extension Pane {
    func clearDrop() {
        dropTab = nil
        grid.dropID = nil
        dropTarget = false
    }
    // A tab points at its own current subdirectory even when not selected.
    func dropAction(at point: CGPoint, source: Grid?, display: Bool) -> DropAction? {
        if display { clearDrop() }
        guard !options.hidden, !options.masked else { return nil }
        let items = source?.dragItems ?? []
        let onHeader = bar.frame.contains(point)
        var index = tabIndex
        var child: Entry?
        if onHeader {
            if showsTabs, let hit = bar.tabRects(self).first(where:{ $0.1.contains(bar.convert(point,from:self)) }) {
                index = hit.0
            } else if point.x >= width-140 { return nil }
        } else if scroll.frame.contains(point) {
            if let hit = grid.entry(at:grid.convert(point,from:self)), hit.kind == 0 {
                child = hit
            }
        } else { return nil }

        var target: URL?
        var pin: Int?
        if let child {
            target = child.url
        } else if index > 0 {
            let link = links[index-1]
            if browser.sessions[link.id] == nil { browser.sessions[link.id] = FolderSession(link) }
            guard let current = browser.sessions[link.id]?.current else { return nil }
            target = current
        } else if let source {
            guard onHeader else { return nil }
            if source.draggedFromFolder {
                target = host.files.root
                pin = kind
            } else {
                guard source !== grid else { return nil }
                if display { dropTarget = true }
                return .classify
            }
        } else if canAddApps {
            return .addApps
        }
        guard let target, items.allSatisfy({ $0.movable &&
            $0.url.standardizedFileURL.path != target.standardizedFileURL.path &&
            $0.url.deletingLastPathComponent().standardizedFileURL.path != target.standardizedFileURL.path
        }) else { return nil }
        if display {
            if let child { grid.dropID = child.id }
            else if showsTabs { dropTab = index }
            else { dropTarget = true }
        }
        return .move(target,pin)
    }
    private func action(_ sender: NSDraggingInfo) -> DropAction? {
        let source = sender.draggingSource as? Grid
        guard let action = dropAction(at:convert(sender.draggingLocation,from:nil),source:source,display:true),
              sender.draggingSourceOperationMask.contains(action.operation) else { clearDrop(); return nil }
        if case .addApps = action {
            guard !apps(from:sender).isEmpty else { return nil }
            dropTarget = true
        } else if source == nil && incoming(sender).isEmpty {
            clearDrop()
            return nil
        }
        return action
    }
    private func incoming(_ sender: NSDraggingInfo) -> [URL] {
        sender.draggingPasteboard.readObjects(forClasses:[NSURL.self],options:[.urlReadingFileURLsOnly:true]) as? [URL] ?? []
    }
    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation { action(sender)?.operation ?? [] }
    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation { action(sender)?.operation ?? [] }
    override func draggingExited(_ sender: NSDraggingInfo?) { clearDrop() }
    override func draggingEnded(_ sender: NSDraggingInfo) { clearDrop() }
    override func prepareForDragOperation(_ sender: NSDraggingInfo) -> Bool { action(sender) != nil }
    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        defer { clearDrop() }
        guard let action = action(sender) else { return false }
        let source = sender.draggingSource as? Grid
        switch action {
        case .addApps: return addApplications(apps(from:sender))
        case .classify:
            guard let source, !source.dragItems.isEmpty else { return false }
            host.files.assign(source.dragItems,to:kind)
        case .move(let target,let pin):
            do {
                let items = try source?.dragItems ?? incoming(sender).map(Entry.external)
                guard !items.isEmpty else { return false }
                host.transfer(items,to:target,pin:pin,moving:true)
            } catch { host.report(error); return false }
        }
        return true
    }
}
