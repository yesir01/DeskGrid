import AppKit

extension Host {
    func verifyMovedHover() {
        precondition(testing)
        let groups = Array(panes.dropFirst())
        let original = groups.map(\.anchor)
        var samples = 0, maxShift = 0.0, reversals = 0
        for bottom in [false,true] {
            for (i,p) in groups.enumerated() {
                p.anchor = CGPoint(x:area.maxX-474.34-Double(i)*51.22,
                    y:bottom ? area.minY+45.21+Double(i)*40 : area.maxY-85.21-Double(i)*40)
                p.refit()
                p.place()
            }
            for p in groups {
                let start = clockNow()
                update(p)
                let initial = p.panel.convertToScreen(p.bar.convert(p.bar.bounds,to:nil))
                var last = 40.0
                for j in 0...25 {
                    p.roll.tick(start+Double(j)/60)
                    p.place()
                    let header = p.panel.convertToScreen(p.bar.convert(p.bar.bounds,to:nil))
                    maxShift = max(maxShift,abs(header.minY-initial.minY))
                    if p.panel.frame.height < last { reversals += 1 }
                    last = p.panel.frame.height
                    samples += 1
                }
                update(nil)
                p.aim(40,instant:true)
            }
        }
        print("Moved headers:",samples,"max displacement",maxShift,"pt, reversals",reversals)
        precondition(maxShift == 0 && reversals == 0)
        // Exercise overlapping headers after dragging, including mid-flight turns.
        var checks = 0
        for bottom in [false,true] {
            for (i,p) in groups.enumerated() {
                p.move(to:CGPoint(x:area.maxX-480.34-Double(i)*51.22,
                    y:bottom ? area.minY+44.21+Double(i)*12 : area.maxY-12.21-Double(i)*12),enabled:false)
                p.refit()
                precondition(p.up == bottom)
            }
            for id in data.scenes[0].order {
                let p = groups[id]
                let fixed = p.panel.convertToScreen(p.bar.convert(p.bar.bounds,to:nil))
                for active in [true,false,true,false] {
                    update(active ? p : nil)
                    let start = clockNow()
                    for step in 1...5 {
                        p.roll.tick(start+Double(step)/60)
                        p.place()
                        let header = p.panel.convertToScreen(p.bar.convert(p.bar.bounds,to:nil))
                        precondition(header == fixed)
                        precondition(p.panel.frame.contains(CGPoint(x:fixed.midX,y:fixed.midY)))
                        checks += 1
                    }
                }
                p.aim(40,instant:true)
            }
        }
        print("OK overlapping drag and reversal checks:",checks)
        for (p,point) in zip(groups,original) { p.anchor = point; p.refit() }
    }
}

extension Host {
    func verifyResizing() {
        precondition(testing)
        for p in [panes[0],panes[1]] {
            let original = p.anchor
            for bottom in [false,true] {
                p.anchor = CGPoint(x:area.minX+80,y:bottom ? area.minY+84 : area.maxY-80)
                p.aim(40,instant:true)
                p.refit()
                p.aim(p.full,instant:true)
                p.panel.display()
                precondition(p.up == bottom && !p.grip.isHidden && p.upperGrip.isHidden != bottom)
                let corner = CGPoint(x:p.width-9,y:p.bounds.height-9)
                precondition(p.hitTest(p.convert(corner,to:p.superview)) === p.grip)
                let frame = p.panel.frame
                p.resize(from:frame,dx:-105,dy:15,upper:false)
                precondition(p.panel.frame.maxY == frame.maxY && p.panel.frame.minX == frame.minX)
                precondition(p.panel.frame.width == frame.width-105 && p.panel.frame.height == frame.height-15)
                precondition(p.grid.columns == Int((p.width-34)/77))
                if bottom {
                    let previous = p.panel.frame
                    p.resize(from:previous,dx:30,dy:55,upper:true)
                    precondition(p.panel.frame.minY == previous.minY && p.panel.frame.height == previous.height+55)
                }
                let resized = p.panel.frame
                p.aim(40,instant:true)
                precondition(p.grip.isHidden)
                p.populate()
                p.aim(p.full,instant:true)
                precondition(p.panel.frame == resized)
                let encoded = try! JSONEncoder().encode(p.options)
                let saved = try! JSONDecoder().decode(GroupOptions.self,from:encoded)
                precondition(saved.size == resized.size)
                p.options.locked = true
                p.place()
                p.resize(from:resized,dx:50,dy:0,upper:false)
                precondition(p.grip.isHidden && p.panel.frame == resized)
                p.options.locked = false
                p.resize(from:resized,dx:-2000,dy:2000,upper:false)
                precondition(p.width == 240 && p.full == 100 && p.grid.columns == 2)
                p.resize(from:p.panel.frame,dx:3000,dy:-3000,upper:false)
                precondition(p.panel.frame.maxX == area.maxX && p.panel.frame.minY == area.minY)
                p.resetSize()
                precondition(p.options.size == nil && p.width == p.defaultWidth)
            }
            p.anchor = original
            p.aim(40,instant:true)
            p.refit()
            if !p.options.hover { p.aim(p.full,instant:true) }
        }
        print("OK resize grips, bounds, grid, collapse, persistence codec, lock, reset")
    }
}
