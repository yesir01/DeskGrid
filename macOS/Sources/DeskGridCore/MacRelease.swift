import Foundation

public struct MacRelease: Decodable {
    struct Asset: Decodable { let name: String, state: String }
    let tag_name: String, draft: Bool, prerelease: Bool, assets: [Asset]
    public static let base = "https://github.com/yesir01/DeskGrid/releases"
    public var version: String {
        if tag_name.hasPrefix("macos-v") { return String(tag_name.dropFirst(7)) }
        if tag_name.hasPrefix("v"), tag_name.hasSuffix("-macos") { return String(tag_name.dropFirst().dropLast(6)) }
        if tag_name.hasPrefix("v") { return String(tag_name.dropFirst()) }
        return ""
    }
    public var download: URL? {
        guard !draft, !prerelease, version.range(of:#"^[0-9]+\.[0-9]+\.[0-9]+$"#,options:.regularExpression) != nil else { return nil }
        let name = "DeskGrid-macOS-\(version)-arm64.dmg"
        guard assets.contains(where:{ $0.name == name && $0.state == "uploaded" }) else { return nil }
        return URL(string:"\(Self.base)/download/\(tag_name)/\(name)")
    }
    public func newer(than current: String) -> Bool {
        version.compare(current,options:.numeric) == .orderedDescending
    }
    public static func latest(_ releases: [Self]) -> Self? {
        releases.filter { $0.download != nil }.max { $1.newer(than:$0.version) }
    }
    public static func fetch() async throws -> Self {
        var page = 1, releases = [Self]()
        while true {
            let url = URL(string:"https://api.github.com/repos/yesir01/DeskGrid/releases?per_page=100&page=\(page)")!
            var request = URLRequest(url:url,cachePolicy:.reloadIgnoringLocalCacheData,timeoutInterval:15)
            request.setValue("DeskGrid-macOS",forHTTPHeaderField:"User-Agent")
            let (data,response) = try await URLSession.shared.data(for:request)
            guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw URLError(.badServerResponse) }
            let batch = try JSONDecoder().decode([Self].self,from:data)
            releases += batch
            if batch.count < 100 { break }
            page += 1
        }
        guard let best = latest(releases) else { throw URLError(.resourceUnavailable) }
        return best
    }
}
