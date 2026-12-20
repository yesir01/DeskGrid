import AppKit
import DeskGridCore

extension Host {
    func verifyDrag(_ p: Pane,to directory: URL,completion: @escaping () -> Void) {
        precondition(testing)
        p.grid.scroll(.zero)
        let grid = p.grid
        func click(_ point: CGPoint) {
            let event = NSEvent.mouseEvent(with:.leftMouseDown,location:grid.convert(point,to:nil),
                modifierFlags:[],timestamp:clockNow(),windowNumber:p.panel.windowNumber,
                context:nil,eventNumber:1,clickCount:1,pressure:1)!
            grid.mouseDown(with:event)
            if grid.box != nil { grid.finishBox() }
        }
        let fileIndex = grid.entries.firstIndex { $0.kind == 1 }!
        let w = (grid.bounds.width-24)/CGFloat(grid.columns)
        let point = CGPoint(x:12+(CGFloat(fileIndex%grid.columns)+0.5)*w,y:CGFloat(fileIndex/grid.columns)*78+30)
        let file = grid.entries[fileIndex]
        click(point)
        precondition(grid.selectedID == file.id && grid.dragFile == file && grid.draggedFromFolder)
        p.populate()
        precondition(grid.selectedID == file.id)
        click(CGPoint(x:4,y:15))
        precondition(grid.selectedID == nil && grid.dragFile == nil)
        click(point)
        func pointAt(_ i: Int) -> CGPoint {
            let tile = grid.tile(i)
            return CGPoint(x:tile.midX,y:tile.midY)
        }
        grid.beginSelection(pointAt(2),flags:.command,clicks:1)
        grid.beginSelection(pointAt(2),flags:.command,clicks:1)
        precondition(grid.selected == [file])
        grid.beginSelection(pointAt(1),flags:[],clicks:1)
        grid.beginSelection(pointAt(4),flags:.shift,clicks:1)
        precondition(grid.selected == Array(grid.entries[1...4]))
        grid.beginSelection(CGPoint(x:1,y:1),flags:[],clicks:1)
        grid.extendBox(pointAt(2))
        precondition(grid.selected == Array(grid.entries.prefix(3)))
        grid.finishBox(cancel:true)
        precondition(grid.selection.count == 4)
        grid.beginSelection(CGPoint(x:1,y:1),flags:[],clicks:1)
        grid.extendBox(pointAt(1))
        grid.finishBox()
        precondition(grid.selection.count == 2)
        click(point)
        grid.selectedID = file.id
        let another = grid.entries.first { $0.kind == 1 && $0.id != file.id }!
        grid.beginSelection(pointAt(grid.entries.firstIndex(of:another)!),flags:.command,clicks:1)
        grid.beginSelection(point,flags:[],clicks:1)
        grid.dragItems = grid.selected
        precondition(grid.dragPayload(at:point).count == 2)
        let menu = grid.fileMenu(file)
        precondition(menu.item(withTitle:"移动到…") == nil && menu.item(withTitle:"移到废纸篓") != nil)
        precondition(menu.item(withTitle:"重命名…") == nil)
        precondition(p.panel.collectionBehavior.contains(.transient))
        let destination = p.bar.tabRects(p).first { $0.0 == 2 }!.1
        let hit = p.bar.convert(CGPoint(x:destination.midX,y:destination.midY),to:p)
        guard case .move(let target,nil) = p.dropAction(at:hit,source:grid,display:true) else { preconditionFailure("wrong drop action") }
        precondition(p.dropTab == 2 && target.lastPathComponent == directory.lastPathComponent)
        p.clearDrop()
        let before = FileManager.default.fileExists(atPath:file.url.path)
        precondition(before && p.dropTab == nil)
        let original = try! Data(contentsOf:file.url)
        transfer(grid.dragItems,to:target,pin:nil,moving:true) { result in
            precondition(result == [file,another])
            grid.dragItems = []
            let output = target.appendingPathComponent(file.url.lastPathComponent)
            let bytes = try! Data(contentsOf:output)
            precondition(!FileManager.default.fileExists(atPath:file.url.path) && bytes == original)
            self.waitUntil({ p.grid.count == 40 && p.grid.selection.isEmpty }) {
                p.switchTab(2)
                self.waitUntil({ p.grid.entries.contains { $0.url.lastPathComponent == file.url.lastPathComponent } }) {
                    p.switchTab(1)
                    print("OK command, shift, marquee, cancellation, two-item physical tab drop, source and destination updates")
                    completion()
                }
            }
        }
    }
}
