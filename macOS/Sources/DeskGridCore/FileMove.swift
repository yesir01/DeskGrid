import Foundation
import Darwin

public enum FileMoveError: LocalizedError {
    case unavailable, conflict, recursive, unchanged, unsupported
    public var errorDescription: String? {
        switch self {
        case .unavailable: return "文件或目标文件夹已变化，请刷新后重试。"
        case .conflict: return "目标中已有同名项目。未覆盖文件，请先改名或选择其他位置。"
        case .recursive: return "不能将文件夹移入自身或其子目录。"
        case .unchanged: return "项目已在这个文件夹中。"
        case .unsupported: return "无法移动磁盘或外部应用快捷方式。"
        }
    }
}

public extension Entry {
    var movable: Bool { !isShortcut && !id.hasPrefix("volume:") }
    static func identity(at url: URL) -> String? {
        var info = stat()
        guard lstat(url.path,&info) == 0 else { return nil }
        var key = "file:\(info.st_dev):\(info.st_ino):\(info.st_birthtimespec.tv_sec):\(info.st_birthtimespec.tv_nsec)"
        if info.st_nlink > 1 && (info.st_mode & S_IFMT) != S_IFDIR { key += ":"+url.lastPathComponent }
        return key
    }
    static func external(_ url: URL) throws -> Entry {
        guard url.isFileURL, let id = identity(at:url),
              try url.resourceValues(forKeys:[.isVolumeKey]).isVolume != true else { throw FileMoveError.unsupported }
        return Entry(url:url,id:id,kind:3)
    }
    @discardableResult func move(into directory: URL) throws -> URL {
        guard movable, directory.isFileURL else { throw FileMoveError.unsupported }
        let fm = FileManager.default
        let dest = directory.resolvingSymlinksInPath().standardizedFileURL
        let parent = url.deletingLastPathComponent().resolvingSymlinksInPath().standardizedFileURL
        guard Self.identity(at:url) == id,
              (try dest.resourceValues(forKeys:[.isDirectoryKey])).isDirectory == true else { throw FileMoveError.unavailable }
        guard parent.path != dest.path else { throw FileMoveError.unchanged }
        let source = parent.appendingPathComponent(url.lastPathComponent)
        guard !dest.pathComponents.starts(with:source.pathComponents) else { throw FileMoveError.recursive }
        let target = dest.appendingPathComponent(url.lastPathComponent)
        guard Self.identity(at:target) == nil else { throw FileMoveError.conflict }
        // Atomic same-volume rename, including the no-replace check. Never copy
        // then manually unlink the original when a transfer fails.
        if renamex_np(url.path,target.path,UInt32(RENAME_EXCL)) != 0 {
            let code = errno
            if code == EEXIST { throw FileMoveError.conflict }
            guard code == EXDEV || code == ENOTSUP else {
                throw NSError(domain:NSPOSIXErrorDomain,code:Int(code))
            }
            try fm.moveItem(at:url,to:target)
        }
        return target
    }
}

public extension Entry {
    func renamed(to name: String) throws -> URL {
        guard movable, Self.identity(at:url) == id else { throw FileMoveError.unavailable }
        guard !name.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty,
              name != ".", name != "..", !name.contains("/"), !name.contains(":"),
              !name.contains("\0") else { throw CocoaError(.fileWriteInvalidFileName) }
        if name == url.lastPathComponent { return url }
        let target = url.deletingLastPathComponent().appendingPathComponent(name)
        guard renamex_np(url.path,target.path,UInt32(RENAME_EXCL)) == 0 else {
            let code = errno
            if code == EEXIST { throw FileMoveError.conflict }
            throw NSError(domain:NSPOSIXErrorDomain,code:Int(code))
        }
        return target
    }

    func copy(into directory: URL) throws -> URL {
        guard movable, Self.identity(at:url) == id, directory.isFileURL else { throw FileMoveError.unavailable }
        let dest = directory.resolvingSymlinksInPath().standardizedFileURL
        let parent = url.deletingLastPathComponent().resolvingSymlinksInPath().standardizedFileURL
        let source = parent.appendingPathComponent(url.lastPathComponent)
        guard !dest.pathComponents.starts(with:source.pathComponents) else { throw FileMoveError.recursive }
        var target = dest.appendingPathComponent(url.lastPathComponent)
        if parent.path == dest.path {
            var n = 1
            repeat {
                let suffix = n == 1 ? " 副本" : " 副本 \(n)"
                let ext = url.pathExtension
                let name = url.deletingPathExtension().lastPathComponent + suffix + (ext.isEmpty ? "" : "."+ext)
                target = dest.appendingPathComponent(name)
                n += 1
            } while Self.identity(at:target) != nil
        }
        guard Self.identity(at:target) == nil else { throw FileMoveError.conflict }
        try FileManager.default.copyItem(at:url,to:target)
        return target
    }
}
