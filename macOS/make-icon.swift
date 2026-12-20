import AppKit

// Preserve the original Windows PNG frames at small sizes. Draw the same
// three rounded panels at native Retina resolution for the larger sizes.
let dest = URL(fileURLWithPath:CommandLine.arguments[1],isDirectory:true)
let ico = try Data(contentsOf:URL(fileURLWithPath:CommandLine.arguments[2]))
func read(_ offset:Int,_ length:Int) -> Int {
    (0..<length).reduce(0) { $0 | (Int(ico[offset+$1]) << ($1*8)) }
}
var frames = [Int:Data]()
for index in 0..<read(4,2) {
    let i = 6+16*index
    let start = read(i+12,4), size = read(i+8,4)
    frames[read(i,1)] = ico.subdata(in:start..<(start+size))
}
func render(_ pixels:Int) -> Data {
    if let frame = frames[pixels] { return frame }
    let bitmap = NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:pixels,pixelsHigh:pixels,
        bitsPerSample:8,samplesPerPixel:4,hasAlpha:true,isPlanar:false,colorSpaceName:.deviceRGB,
        bytesPerRow:0,bitsPerPixel:0)!
    NSGraphicsContext.saveGraphicsState()
    let context = NSGraphicsContext(bitmapImageRep:bitmap)!
    NSGraphicsContext.current = context
    let scale = CGFloat(pixels)/64
    context.cgContext.clear(CGRect(x:0,y:0,width:pixels,height:pixels))
    context.cgContext.scaleBy(x:scale,y:scale)
    func panel(_ x:CGFloat,_ y:CGFloat,_ w:CGFloat,_ h:CGFloat,_ radius:CGFloat,_ rgb:Int) {
        NSColor(deviceRed:CGFloat(rgb>>16)/255,green:CGFloat((rgb>>8)&255)/255,
                blue:CGFloat(rgb&255)/255,alpha:1).setFill()
        NSBezierPath(roundedRect:CGRect(x:x,y:64-y-h,width:w,height:h),xRadius:radius,yRadius:radius).fill()
    }
    panel(1,1,63,63,15,0x4d51da)
    panel(12.5,13.5,16,38,4.5,0xffffff)
    panel(33.5,13.5,19,15,4,0xabf6e3)
    panel(33.5,33.5,19,18,4,0xd3d9ff)
    NSGraphicsContext.restoreGraphicsState()
    return bitmap.representation(using:.png,properties:[:])!
}
for size in [16,32,128,256,512] {
    for factor in [1,2] {
        let name = "icon_\(size)x\(size)" + (factor == 2 ? "@2x" : "") + ".png"
        try render(size*factor).write(to:dest.appendingPathComponent(name))
    }
}
