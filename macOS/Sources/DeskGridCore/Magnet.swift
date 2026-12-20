import CoreGraphics
import Foundation

public struct Magnet {
    public init() {}
    private var heldX: CGFloat?, heldY: CGFloat?
    public private(set) var vertical: CGFloat?, horizontal: CGFloat?

    public mutating func resolve(_ raw: CGRect, neighbors: [CGRect], area: CGRect,
                                 reach: CGFloat, enabled: Bool) -> CGRect {
        var result = raw
        func axis(_ x: Bool, _ held: CGFloat?) -> (CGFloat, CGFloat?) {
            let low = x ? area.minX : area.minY, high = x ? area.maxX : area.maxY
            let length = x ? raw.width : raw.height
            let start = max(low,min(high-length,x ? raw.minX : raw.minY))
            guard enabled else { return (start,nil) }
            var best = CGFloat.infinity, target = start, guide: CGFloat?
            func offer(_ position: CGFloat,_ line: CGFloat) {
                let latched = held == position
                let distance = abs(position-start)
                let score = distance - (latched ? reach*0.3 : 0)
                guard position >= low, position+length <= high,
                      distance <= reach+(latched ? 4 : 0), score < best else { return }
                best = score
                target = position
                guide = line
            }
            offer(low,low)
            offer(high-length,high)
            for n in neighbors {
                let gap = x ? max(raw.minY-n.maxY,n.minY-raw.maxY) : max(raw.minX-n.maxX,n.minX-raw.maxX)
                guard gap <= reach+4 else { continue }
                let a = x ? n.minX : n.minY, b = x ? n.maxX : n.maxY
                offer(a-length,a)
                offer(b,b)
                if abs(gap) <= reach+4 {
                    offer(a,a)
                    offer(b-length,b)
                }
            }
            return (target,guide)
        }
        (result.origin.x,vertical) = axis(true,heldX)
        (result.origin.y,horizontal) = axis(false,heldY)
        heldX = vertical == nil ? nil : result.minX
        heldY = horizontal == nil ? nil : result.minY
        return result
    }
}
