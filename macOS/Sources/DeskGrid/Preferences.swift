import AppKit
import ServiceManagement
import DeskGridCore

extension Host {
    func syncPreferences(_ menu: NSMenu) {
        let login = menu.item(withTag:30)
        switch SMAppService.mainApp.status {
        case .enabled: login?.state = .on
        case .requiresApproval: login?.state = .mixed
        default: login?.state = .off
        }
        menu.item(withTag:31)?.title = checkingUpdate ? "正在检查更新…" : "检查更新…"
    }
    func toggleLogin() {
        let service = SMAppService.mainApp
        do {
            if service.status == .enabled { try service.unregister() }
            else if service.status != .requiresApproval { try service.register() }
            if service.status == .requiresApproval {
                if notice("开机自启需要批准","请在系统设置的「登录项」中允许桌格在登录时打开。","打开登录项") {
                    SMAppService.openSystemSettingsLoginItems()
                }
            }
        } catch {
            notice("无法更改开机自启","请将 DeskGrid.app 放入「应用程序」后重新打开。\n"+error.localizedDescription)
        }
        makeMenu()
    }
    @discardableResult
    func notice(_ title:String,_ detail:String,_ action:String? = nil) -> Bool {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = detail
        alert.addButton(withTitle:action ?? "好")
        if action != nil { alert.addButton(withTitle:"取消") }
        NSApp.activate(ignoringOtherApps:true)
        return alert.runModal() == .alertFirstButtonReturn
    }
    func checkUpdates() {
        guard !checkingUpdate else { return }
        checkingUpdate = true
        Task { @MainActor in
            defer { self.checkingUpdate = false; self.makeMenu() }
            let current = Bundle.main.object(forInfoDictionaryKey:"CFBundleShortVersionString") as? String ?? "1.8.0"
            do {
                let best = try await MacRelease.fetch()
                if best.newer(than:current), let url = best.download {
                    if self.notice("发现新版本 \(best.version)","当前版本为 \(current)。下载后请退出桌格，打开 DMG，将桌格拖入「应用程序」并替换旧版。","下载更新") {
                        NSWorkspace.shared.open(url)
                    }
                } else { self.notice("已是最新版本","桌格 macOS \(current)") }
            } catch {
                if self.notice("无法检查更新","请检查网络或稍后重试。也可以前往官网查看 Mac 版。","打开官网") {
                    NSWorkspace.shared.open(URL(string:"https://yesir01.github.io/DeskGrid/")!)
                }
            }
        }
    }
}
