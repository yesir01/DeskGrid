import AppKit

enum DefaultLayout {
    // Reference image in points, relative to the usable desktop.
    static func frame(for kind: Int, in area: CGRect) -> CGRect {
        let w = area.width, h = area.height
        let left = (w * 29/1470).rounded()
        let appWidth = min(w, max(240, (w * 666/1470).rounded()))
        let gap = min(24, w * 0.02)
        let rightWidth = min(w, max(240, min(450, (w * 450/1470).rounded())))
        let remaining = w - left - appWidth - gap - rightWidth
        let stacked = remaining < 0
        let offset = min(max(0,h-160), (h * 98/852).rounded())
        let top = area.maxY - offset
        if kind == 4 {
            let room = top - area.minY - (stacked ? 176 : 0)
            let height = min(max(40,room), max(100,(h * 552/852).rounded()))
            return CGRect(x:area.minX+min(left,w-appWidth),y:top-height,width:appWidth,height:height)
        }
        let step = min(52, max(0,stacked ? (w-rightWidth)/3 : remaining/3),w*51.5/1470)
        let firstTop = stacked ? area.minY+160 : min(area.maxY,max(area.minY+160,top-16))
        return CGRect(x:area.maxX-rightWidth-(step*CGFloat(kind)).rounded(),
                      y:firstTop-40*CGFloat(kind+1),width:rightWidth,height:40)
    }
}
