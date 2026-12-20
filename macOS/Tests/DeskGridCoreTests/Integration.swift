import Foundation
import CoreGraphics
import DeskGridCore

func checkMagnet() {
    var m = Magnet()
    let area = CGRect(x:0,y:0,width:1000,height:800)
    let other = CGRect(x:200,y:200,width:200,height:40)
    func snap(_ x: CGFloat,_ y: CGFloat,_ enabled: Bool = true) -> CGRect {
        m.resolve(CGRect(x:x,y:y,width:200,height:40),neighbors:[other],area:area,reach:6,enabled:enabled)
    }
    precondition(snap(404,203).minX == 400 && m.horizontal == 200)
    precondition(snap(409,200).minX == 400)
    precondition(snap(411,200).minX == 411)
    precondition(snap(404,200,false).minX == 404 && m.vertical == nil)
    precondition(snap(196,245).minY == 240)
    precondition(snap(205,156).maxY == 200)
    precondition(snap(404,500).minX == 404)
    precondition(snap(795,759).maxX == 1000 && m.horizontal == 800)
    print("OK snap, latch, release, bypass, walls")
}

func checkFiles() throws {
    let fm = FileManager.default
    let root = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
    try fm.createDirectory(at:root,withIntermediateDirectories:false)
    defer { try? fm.removeItem(at:root) }
    let data = Data("DeskGrid check".utf8)
    for (n,ext) in [(33,".app"),(7,""),(11,".txt"),(3,".jpg"),(6,".zip")] {
        for i in 1...n {
            let url = root.appendingPathComponent("项目\(i)"+ext)
            if ext == ".app" || ext.isEmpty { try fm.createDirectory(at:url,withIntermediateDirectories:false) }
            else { try data.write(to:url) }
        }
    }
    try data.write(to:root.appendingPathComponent(".隐藏.txt"))
    let list = try Entry.scan(root)
    let groups = Entry.grouped(list,pins:[:])
    print(groups.map(\.count))
    precondition(groups.map(\.count) == [7,11,3,6,33])
    let file = groups[1][0]
    let moved = Entry.grouped(list,pins:[file.id:4])
    precondition(moved[1].count == 10 && moved[4].contains(file))
    let original = try Data(contentsOf:file.url)
    precondition(original == data && groups[1].contains(file))
    let renamed = root.appendingPathComponent("改名.txt")
    try fm.moveItem(at:file.url,to:renamed)
    let after = try Entry.scan(root)
    precondition(after.first { $0.url.lastPathComponent == renamed.lastPathComponent }?.id == file.id)
    try fm.createSymbolicLink(at:root.appendingPathComponent("链接"),withDestinationURL:root)
    let linked = try Entry.scan(root)
    precondition(linked.count == 61 && linked.filter { $0.kind == 3 }.count == 7)
    print("OK 60 files, grouping, reference, rename, hidden items, symbolic link")
}

func checkMoves() throws {
    let fm = FileManager.default
    let root = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
    let a = root.appendingPathComponent("来源")
    let b = root.appendingPathComponent("目标")
    try fm.createDirectory(at:a,withIntermediateDirectories:true)
    defer { try? fm.removeItem(at:root) }
    try fm.createDirectory(at:b,withIntermediateDirectories:true)
    let name = "照片 1.png"
    let original = a.appendingPathComponent(name)
    let target = b.appendingPathComponent(name)
    let image = Data([137,80,78,71,13,10,26,10])
    try image.write(to:original)
    let item = try Entry.scan(a).first!
    func rejects(_ operation: () throws -> Void) {
        do { try operation(); preconditionFailure("unexpected move") } catch {}
    }
    rejects { try item.move(into:a) }
    rejects { try item.move(into:root.appendingPathComponent("失效")) }
    let conflict = Data("existing".utf8)
    try conflict.write(to:target)
    rejects { try item.move(into:b) }
    rejects { _ = try item.copy(into:b) }
    rejects { _ = try item.renamed(to:"../invalid") }
    rejects { _ = try item.renamed(to:"") }
    let taken = a.appendingPathComponent("existing.png")
    try conflict.write(to:taken)
    rejects { _ = try item.renamed(to:"existing.png") }
    let untouched = try Data(contentsOf:taken)
    precondition(untouched == conflict)
    let preserved = try Data(contentsOf:target)
    let retained = try Data(contentsOf:original)
    precondition(preserved == conflict && retained == image)
    try fm.removeItem(at:target)
    try fm.createSymbolicLink(at:target,withDestinationURL:root.appendingPathComponent("missing"))
    rejects { try item.move(into:b) }
    try fm.removeItem(at:target)
    try item.move(into:b)
    let moved = try Data(contentsOf:target)
    precondition(!fm.fileExists(atPath:original.path) && moved == image)
    try conflict.write(to:original)
    rejects { try item.move(into:root) }
    let directory = try Entry.external(a)
    let inner = a.appendingPathComponent("子目录")
    try fm.createDirectory(at:inner,withIntermediateDirectories:false)
    rejects { try directory.move(into:inner) }
    rejects { _ = try directory.copy(into:inner) }
    let renamed = try Entry.external(inner).renamed(to:"新目录")
    precondition(fm.fileExists(atPath:renamed.path))
    _ = try Entry.external(renamed).renamed(to:"子目录")
    try directory.move(into:b)
    precondition(fm.fileExists(atPath:b.appendingPathComponent("来源/子目录").path))
    print("OK physical moves: file, directory, conflict, symlink, stale source, missing destination, recursion")
}
