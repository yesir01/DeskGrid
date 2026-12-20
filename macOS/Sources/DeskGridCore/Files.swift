import Foundation
import Darwin
import UniformTypeIdentifiers

public struct Entry: Equatable {
    public let url: URL, id: String, kind: Int
    public private(set) var modified: Date? = nil
    public var isShortcut: Bool { id.hasPrefix("shortcut:") }
    public static func shortcut(_ url: URL) -> Entry? {
        let target = url.standardizedFileURL.resolvingSymlinksInPath()
        guard url.isFileURL, target.pathExtension.lowercased() == "app",
              (try? target.resourceValues(forKeys:[.isApplicationKey]).isApplication) == true else { return nil }
        return Entry(url:target,id:"shortcut:"+target.path,kind:4)
    }
    public static let titles = ["文件夹","文档","图片与影音","其他与磁盘","应用与快捷方式"]
    public static func scan(_ root: URL) throws -> [Entry] {
        let keys: Set<URLResourceKey> = [.contentModificationDateKey,.isDirectoryKey,.isSymbolicLinkKey,.isAliasFileKey,.contentTypeKey,.isPackageKey]
        let urls = try FileManager.default.contentsOfDirectory(at:root,includingPropertiesForKeys:Array(keys),options:.skipsHiddenFiles)
        return try urls.map { url in
            let v = try url.resourceValues(forKeys:keys)
            let type = v.contentType ?? .data
            let ext = url.pathExtension.lowercased()
            let kind: Int
            if ["webloc","inetloc","url"].contains(ext) { kind = 4 }
            else if v.isSymbolicLink == true || v.isAliasFile == true { kind = 3 }
            else if v.isDirectory == true && (ext == "app" || type.conforms(to:.applicationBundle)) { kind = 4 }
            else if v.isDirectory == true && v.isPackage != true { kind = 0 }
            else if [.image,.audio,.movie].contains(where: { type.conforms(to:$0) }) { kind = 2 }
            else if type.conforms(to:.text) || type.conforms(to:.pdf) ||
                    ["doc","docx","ppt","pptx","xls","xlsx","pages","numbers","key","md","csv","rtf","odt","epub"].contains(ext) { kind = 1 }
            else { kind = 3 }
            let id = identity(at:url) ?? "name:"+url.lastPathComponent
            return Entry(url:url,id:id,kind:kind,modified:v.contentModificationDate)
        }.sorted { $0.url.lastPathComponent.localizedStandardCompare($1.url.lastPathComponent) == .orderedAscending }
    }
    public static func mountedDisks() -> [Entry] {
        let keys: Set<URLResourceKey> = [.volumeIsLocalKey,.volumeIsInternalKey,.volumeIsRemovableKey,.volumeUUIDStringKey]
        let volumes = FileManager.default.mountedVolumeURLs(includingResourceValuesForKeys:Array(keys),options:.skipHiddenVolumes) ?? []
        return volumes.compactMap { url in
            guard url.deletingLastPathComponent().path == "/Volumes",
                  let v = try? url.resourceValues(forKeys:keys), v.volumeIsLocal == true,
                  v.volumeIsInternal == false || v.volumeIsRemovable == true else { return nil }
            return Entry(url:url,id:"volume:"+(v.volumeUUIDString ?? url.path),kind:3)
        }
    }
    public static func grouped(_ entries: [Entry], pins: [String:Int]) -> [[Entry]] {
        var groups = Array(repeating:[Entry](),count:titles.count)
        for item in entries {
            let k = pins[item.id] ?? item.kind
            groups[groups.indices.contains(k) ? k : item.kind].append(item)
        }
        return groups
    }
}
