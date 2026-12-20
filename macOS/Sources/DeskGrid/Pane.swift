import AppKit
import DeskGridCore

let desktopLevel = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopIconWindow)) + 1)
let clockNow = { CACurrentMediaTime() }

final class Panel: NSPanel {
    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        if let p = contentView as? Pane, p.keyCommand(event) { return true }
        return super.performKeyEquivalent(with:event)
    }
    override func sendEvent(_ event: NSEvent) {
        if event.type == .keyDown, let p = contentView as? Pane, p.keyCommand(event) { return }
        if let pane = contentView as? Pane,
           event.type == .rightMouseDown || (event.type == .leftMouseDown && event.modifierFlags.contains(.control)) {
            pane.presentMenu(event)
            return
        }
        if event.type == .leftMouseDown, let p = contentView as? Pane {
            makeKey()
            let point = p.convert(event.locationInWindow,from:nil)
            if !p.searching || !p.search.frame.contains(p.bar.convert(point,from:p)) { makeFirstResponder(p) }

        }
        super.sendEvent(event)
    }
    override var canBecomeKey: Bool { contentView is Pane }
    override var canBecomeMain: Bool { false }
    init() {
        super.init(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel],
                   backing: .buffered, defer: false)
        becomesKeyOnlyIfNeeded = true
        level = desktopLevel
        collectionBehavior = [.canJoinAllSpaces, .transient, .ignoresCycle, .fullScreenNone]
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        hidesOnDeactivate = false
        animationBehavior = .none
        isReleasedWhenClosed = false
        acceptsMouseMovedEvents = true
    }
}

class TopView: NSView {
    override var isFlipped: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
}

let accents: [NSColor] = [.systemTeal,.systemBlue,.systemPink,.systemOrange,.systemPurple]
func label(_ value: String, _ rect: CGRect, size: CGFloat = 13, bold: Bool = false,
           color: NSColor = .white, center: Bool = false) {
    let style = NSMutableParagraphStyle()
    style.alignment = center ? .center : .left
    style.lineBreakMode = .byTruncatingTail
    (value as NSString).draw(in: rect, withAttributes: [
        .font: NSFont.systemFont(ofSize: size, weight: bold ? .semibold : .regular),
        .foregroundColor: color, .paragraphStyle: style])
}

final class Grid: TopView {
    weak var pane: Pane?
    var entries = [Entry]()
    var dragFile: Entry?
    var fileStart = CGPoint.zero
    var selection = Set<String>() { didSet { if selection != oldValue { needsDisplay = true; pane?.bar.needsDisplay = true } } }
    var anchorID: String?, collapseOnRelease: String?
    var box: SelectionBox?
    var dragItems = [Entry]()
    var contentHeight: CGFloat { CGFloat(max(1,(count+columns-1)/columns))*78+12 }
    var draggedFromFolder = false
    var dropID: String? { didSet { if dropID != oldValue { needsDisplay = true } } }
    let icons = NSCache<NSURL,CachedIcon>()
    let iconQueue = DispatchQueue(label:"DeskGrid.icons",qos:.utility)
    var loading = Set<URL>()
    var lastEmptyText = ""
    var count = 0, kind = 0, columns = 5
    override func draw(_ dirtyRect: NSRect) {
        if pane?.options.masked == true {
            label("内容已隐藏",CGRect(x:0,y:35,width:bounds.width,height:24),center:true)
            return
        }
        defer { drawBox() }
        if count == 0 {
            label(pane?.emptyText ?? "此文件夹为空", CGRect(x: 0,y: 35,width: bounds.width,height: 24),
                  color: .white.withAlphaComponent(0.75), center: true)
            return
        }
        let w = (bounds.width-24)/CGFloat(columns)
        let first = max(0,Int(dirtyRect.minY/78)-1)*columns
        let end = min(count,(Int(dirtyRect.maxY/78)+1)*columns)
        guard first < end else { return }
        let cutIDs = pane?.host.clipboard.cutIDs ?? []
        for i in first..<end {
            let x = 12+CGFloat(i%columns)*w, y = 8+CGFloat(i/columns)*78
            guard dirtyRect.intersects(CGRect(x:x,y:y,width:w,height:76)) else { continue }
            let file = entries.indices.contains(i) ? entries[i] : nil
            if let file, selection.contains(file.id) || dropID == file.id {
                let target = dropID == file.id
                let tile = NSBezierPath(roundedRect:CGRect(x:x+2,y:y-4,width:w-4,height:74),xRadius:8,yRadius:8)
                (target ? NSColor.systemTeal : NSColor.systemBlue).withAlphaComponent(target ? 0.64 : 0.46).setFill()
                tile.fill()
                (target ? NSColor.cyan : NSColor.white.withAlphaComponent(0.8)).setStroke()
                tile.lineWidth = 1.2
                tile.stroke()
            }
            if let file, cutIDs.contains(file.id) {
                label("剪切",CGRect(x:x,y:y,width:w,height:20),size:12,bold:true,color:.systemYellow,center:true)
            }
            let folder = file == nil && pane?.portal == true && i == 0
            let k = file?.kind ?? (folder ? 0 : kind)
            let symbol = ["folder.fill","doc.text.fill","photo.fill","shippingbox.fill","square.grid.2x2.fill"][k]
            let icon = file.flatMap { fileIcon($0) } ?? NSImage(systemSymbolName: symbol, accessibilityDescription: nil)?
                .withSymbolConfiguration(.init(paletteColors: [accents[k]]))
            if let icon {
                let scale = 36/max(icon.size.width,icon.size.height)
                let size = CGSize(width:icon.size.width*scale,height:icon.size.height*scale)
                icon.draw(in: CGRect(x:x+(w-size.width)/2,y:y+(40-size.height)/2,width:size.width,height:size.height),
                          from:.zero,operation:.sourceOver,fraction:file.map { cutIDs.contains($0.id) } == true ? 0.36 : 1,respectFlipped:true,hints:nil)
            }
            let name = file.map { ["app","webloc","inetloc"].contains($0.url.pathExtension.lowercased()) ? $0.url.deletingPathExtension().lastPathComponent : $0.url.lastPathComponent } ?? (folder ? "空目录" : ["项目","周报","照片","归档","应用"][k]+String(format:" %02d",i+1))
            label(name, CGRect(x:x,y:y+44,width:w,height:20),size:12,center:true)
        }
    }
    override func mouseDown(with event: NSEvent) {
        guard pane?.options.masked != true else { return }
        let p = convert(event.locationInWindow,from:nil)
        if pane?.host.files.root != nil {
            beginSelection(p,flags:event.modifierFlags,clicks:event.clickCount)
            return
        }
        if event.clickCount == 2, pane?.folder == nil, pane?.portal == true, count > 0,
           p.x >= 12, p.x < 12+(bounds.width-24)/CGFloat(columns), p.y < 78 {
            pane?.navigate(true)
        }
    }
}

final class Bar: TopView {
    weak var pane: Pane?
    var lastTabScroll = 0.0
    var addWidth: CGFloat { bounds.width >= 370 ? 86 : 32 }
    var dragStart: CGPoint?, origin = CGPoint.zero
    override func draw(_ dirtyRect: NSRect) {
        guard let p = pane else { return }
        if p.dropTarget {
            NSColor.systemTeal.withAlphaComponent(0.7).setFill()
            bounds.fill()
        }
        accents[p.kind].setFill()
        NSBezierPath(roundedRect:CGRect(x:14,y:13,width:5,height:14),xRadius:2,yRadius:2).fill()
        if !p.searching {
            if p.hasPortal {
                NSColor.white.withAlphaComponent(0.16).setFill()
                NSBezierPath(roundedRect:CGRect(x:p.portal ? 119 : 26,y:6,width:p.portal ? 54 : 86,height:28),
                             xRadius:7,yRadius:7).fill()
                label("入口",CGRect(x:119,y:10,width:54,height:22),bold:p.portal,center:true)
            }
            if p.showsTabs { drawTabs(p) }
            else { label(p.displayTitle,CGRect(x:34,y:10,width:p.hasPortal ? 85 : bounds.width-178-(p.canAddApps ? addWidth : 0),height:22),size:14,bold:!p.portal) }
            if p.canAddApps && !p.showsTabs {
                label(addWidth > 32 ? "＋ 添加应用" : "＋",CGRect(x:bounds.width-140-addWidth,y:10,width:addWidth,height:22),size:13,center:true)
            }
        }
        label("•••",CGRect(x:bounds.width-38,y:10,width:34,height:22),size:13,center:true)
        label(p.options.masked ? "" : (p.grid.selection.count > 1 ? "✓\(p.grid.selection.count)" : String(p.grid.count)),CGRect(x:bounds.width-140,y:11,width:32,height:20),
              size:12,color:.white.withAlphaComponent(0.75),center:true)
        let symbol = NSImage(systemSymbolName:p.searching ? "xmark" : "magnifyingglass",accessibilityDescription:"搜索")?
            .withSymbolConfiguration(.init(paletteColors:[.white]))
        symbol?.draw(in:CGRect(x:bounds.width-97,y:12,width:16,height:16),from:.zero,
                     operation:.sourceOver,fraction:p.options.masked ? 0.4 : 1,respectFlipped:true,hints:nil)
        label(p.roll.target > 40 ? "−" : "+",CGRect(x:bounds.width-72,y:6,width:32,height:27),size:19,center:true)
    }
    override func mouseDown(with event: NSEvent) {
        guard let p = pane else { return }
        let x = convert(event.locationInWindow,from:nil).x
        if x > bounds.width-38 { p.presentMenu(event,groupOnly:true) }
        else if x > bounds.width-72 { p.toggle() }
        else if x > bounds.width-106 { if p.searching { p.endSearch() } else { p.beginSearch() } }
        else if !p.searching && p.showsTabs && clickTab(p,x:x) { return }
        else if event.clickCount == 2 { p.toggle() }
        else if p.canAddApps && !p.showsTabs && x >= bounds.width-140-addWidth && x < bounds.width-140 { p.chooseApps() }
        else if p.hasPortal && (26...173).contains(x) { p.select(x >= 116) }
        else {
            guard !p.options.locked else { return }
            dragStart = NSEvent.mouseLocation
            origin = p.anchor
            p.magnet = Magnet()
            p.panel.orderFrontRegardless()
            p.host.dragging = true
        }
    }
    override func mouseDragged(with event: NSEvent) {
        guard let start = dragStart, let p = pane else { return }
        let m = NSEvent.mouseLocation
        p.move(to:CGPoint(x:origin.x+m.x-start.x,y:origin.y+m.y-start.y),
               enabled:!event.modifierFlags.contains(.option))
    }
    override func mouseUp(with event: NSEvent) {
        guard dragStart != nil, let p = pane else { return }
        dragStart = nil
        p.host.guides.hide()
        p.refit()
        p.saveLocation()
        p.host.dragging = false
        p.host.check()
    }
    override func scrollWheel(with event: NSEvent) {
        if let p = pane, !p.searching, p.showsTabs, event.scrollingDeltaY != 0 {
            guard clockNow()-lastTabScroll > 0.22, event.momentumPhase.isEmpty else { return }
            lastTabScroll = clockNow()
            let n = p.tabTitles.count
            p.switchTab((p.tabIndex+n+(event.scrollingDeltaY < 0 ? 1 : -1)) % n)
            return
        }
        if pane?.hasPortal == true && abs(event.scrollingDeltaY) > 0 { pane?.select(event.scrollingDeltaY < 0) }
    }
}

final class Pane: TopView {
    unowned let host: Host
    let panel = Panel(), bar = Bar(), grid = Grid(), scroll = NSScrollView()
    override var acceptsFirstResponder: Bool { true }
    let search = NSSearchField()
    let browser = FolderBrowser()
    let grip = ResizeGrip(), upperGrip = ResizeGrip(upper:true)
    var width: CGFloat
    let title: String, kind: Int, hasPortal: Bool, defaultWidth: CGFloat, number: Int, resident: Bool
    let index: Int
    var options = GroupOptions(hover:true)
    var dropTab: Int? { didSet { if oldValue != dropTab { bar.needsDisplay = true } } }
    var dropTarget = false { didSet { bar.needsDisplay = true } }
    var magnet = Magnet()
    var emptyText: String {
        if !query.isEmpty { return "没有匹配的项目" }
        if let folder { return folder.message.isEmpty ? "此文件夹为空" : folder.message }
        if host.files.root == nil { return "此文件夹为空" }
        return host.files.message.isEmpty ? "此分组暂无项目" : host.files.message
    }
    // NSWindow rounds frame edges to whole points independently. Keep the
    // stationary edge integral too, including when restoring older layouts.
    var anchor: CGPoint {
        didSet { anchor = CGPoint(x:anchor.x.rounded(),y:anchor.y.rounded()) }
    }
    var roll = Roll(), hover = Hover()
    var portal = false, empty = false, forward = false, up = false
    var full = 40.0
    init(_ host: Host, group: Fixtures.Group?) {
        self.host = host
        let r = host.data.resident
        index = group?.id ?? -1
        resident = group == nil
        title = host.files.root == nil ? (group?.title ?? "应用程序") : Entry.titles[group?.id ?? 4]
        kind = group.map { $0.id % 4 } ?? 4
        hasPortal = host.files.root == nil && (group?.portalTab ?? false)
        let layout = DefaultLayout.frame(for:kind,in:host.area)
        defaultWidth = host.files.root == nil ? (group?.width ?? r.width) : layout.width
        width = defaultWidth
        number = resident ? r.items : host.count
        let y = group?.y ?? r.y
        anchor = CGPoint(x:host.area.minX+(group?.x ?? r.x),
                         y:host.mirror && host.files.root == nil ? host.area.minY+y+40 : host.area.maxY-y)
        if host.files.root != nil { anchor = CGPoint(x:layout.minX,y:layout.maxY) }
        super.init(frame:CGRect(x:0,y:0,width:width,height:40))
        options = .load(positionKey+".options",defaultHover:!resident,testing:host.testing)
        width = min(host.area.width,max(240,options.size?.width ?? defaultWidth))
        restoreLocation()
        panel.contentView = self
        if host.files.root != nil { registerForDraggedTypes([.fileURL,.deskGridItem]) }
        wantsLayer = true
        layer?.masksToBounds = true
        layer?.cornerRadius = 12
        layer?.borderWidth = 1/host.scale
        layer?.borderColor = NSColor.white.withAlphaComponent(0.36).cgColor
        layer?.backgroundColor = NSColor(srgbRed:0.09,green:0.15,blue:0.255,alpha:0.84).cgColor
        bar.pane = self
        search.isHidden = true
        search.delegate = self
        search.sendsSearchStringImmediately = true
        search.placeholderString = "搜索当前标签"
        search.focusRingType = .none
        search.frame = CGRect(x:25,y:8,width:width-168,height:24)
        search.autoresizingMask = [.width]
        bar.frame.size = CGSize(width:width,height:40)
        bar.addSubview(search)
        grid.pane = self
        grid.kind = kind
        grid.icons.countLimit = 128
        scroll.drawsBackground = false
        scroll.hasVerticalScroller = true
        scroll.scrollerStyle = .overlay
        scroll.autohidesScrollers = true
        scroll.documentView = grid
        addSubview(scroll)
        addSubview(bar)
        for handle in [grip,upperGrip] { handle.pane = self; addSubview(handle) }
        if tabIndex > 0 { switchTab(tabIndex,restoring:true) } else { populate() }
        if !options.hover { aim(full, instant:true) }
        place()
        addTrackingArea(NSTrackingArea(rect:.zero,options:[.inVisibleRect,.activeAlways,.mouseEnteredAndExited,.mouseMoved],owner:self))
    }
    required init?(coder: NSCoder) { fatalError() }
    override func mouseEntered(with event: NSEvent) { host.check() }
    override func mouseExited(with event: NSEvent) { host.check() }
    override func mouseMoved(with event: NSEvent) { host.check() }
    @objc func refresh() {
        if folder != nil { refreshFolder() }
        else if host.files.root != nil { host.files.refresh() } else { populate() }
    }
    func select(_ value: Bool) { portal = value; populate() }
    func navigate(_ value: Bool) { empty = value; forward = !value; populate() }
    func populate(ifChanged: Bool = false) {
        let real = host.files.root != nil
        let all = real ? (folder?.entries ?? host.files.groups[kind]) : []
        let term = query
        let next = sortedEntries(term.isEmpty ? all : all.filter { $0.url.lastPathComponent.localizedCaseInsensitiveContains(term) })
        if ifChanged && next == grid.entries && (!next.isEmpty || grid.lastEmptyText == emptyText) { return }
        let offset = scroll.contentView.bounds.origin
        grid.lastEmptyText = emptyText
        grid.entries = next
        let available = Set(next.map(\.id))
        grid.selection.formIntersection(available)
        if let id = grid.anchorID, !available.contains(id) { grid.anchorID = nil }
        grid.count = real ? grid.entries.count : (portal ? (empty ? 0 : 40) : number)
        layoutGrid()
        grid.scroll(offset)
        grid.needsDisplay = true
        bar.needsDisplay = true
        refit()
    }
    func refit() {
        let natural: CGFloat = resident ? (host.files.root == nil ? host.data.resident.height : DefaultLayout.frame(for:kind,in:host.area).height) : 40+grid.contentHeight
        let wanted = options.size?.height ?? natural
        let below = anchor.y-host.area.minY, above = host.area.maxY-anchor.y+40
        if roll.height == 40 || (resident && !portal && !options.hover) || host.dragging {
            if (!resident && options.size == nil) || (up ? above : below) < wanted { up = wanted > below && above > below }
            full = 40
        }
        full = min(up ? above : below,options.size == nil ? max(full,wanted) : wanted)
        scroll.frame.size = CGSize(width:width,height:max(0,full-40))
        fitGridToViewport()
        if roll.target > 40 { aim(full) }
        place()
    }
    func aim(_ value: Double, instant: Bool = false) {
        roll.aim(value,range:full-40,now:clockNow(),instant:instant || NSWorkspace.shared.accessibilityDisplayShouldReduceMotion)
        bar.needsDisplay = true
        if roll.moving { host.link?.isPaused = false } else { place() }
    }
    func toggle() {
        if options.hover { hover.toggle() }
        aim(roll.target > 40 ? 40 : full)
    }
    func place() {
        let h = roll.height.rounded()
        let frame = CGRect(x:anchor.x,y:anchor.y-(up ? 40 : h),width:width,height:h)
        if panel.frame != frame { panel.setFrame(frame,display:false) }
        let visible = bounds.height
        let header = CGRect(x:0,y:up ? visible-40 : 0,width:width,height:40)
        if bar.frame != header { bar.frame = header }
        let origin = CGPoint(x:0,y:up ? visible-full : 40)
        if scroll.frame.origin != origin { scroll.frame.origin = origin }
        placeGrips()
    }
}
