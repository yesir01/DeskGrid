# 桌格 DeskGrid

适用于 Windows x64 的中文桌面整理工具。用分组和文件夹入口整理桌面，按住 Shift 右键可打开 Windows 原生菜单。

[下载安装包](https://github.com/yesir01/DeskGrid/releases/latest) · [使用说明](使用说明.txt) · [反馈问题](https://github.com/yesir01/DeskGrid/issues)

[![播放桌格 DeskGrid 桌面整理演示，1 分 20 秒](docs/poster.jpg)](https://yesir01.github.io/DeskGrid/)

▶ [在线观看中文演示](https://yesir01.github.io/DeskGrid/) · [下载 MP4](https://yesir01.github.io/DeskGrid/DeskGrid-2.1.0-zh-CN.mp4) · [中文字幕](docs/DeskGrid.zh-CN.srt)

视频使用模拟文件和路径，配有 AI 旁白。点击播放页上的章节可直接查看悬停展开、项目标签、自动归类和会议隐私模式。

## 安装与更新

**升级到 2.1.0.1**　此版本修复了分组拖动和悬停展开偶尔失效的问题，并减少重复刷新时的内存分配。2.0.0 和 2.1.0 的更新器只能识别三段版本号，请手动[下载安装包](https://github.com/yesir01/DeskGrid/releases/latest)并安装到原目录。升级后支持三段和四段版本号。

1. 在最新正式版的附件中下载 `DeskGrid-Setup-版本号-x64.exe`。需要 Windows x64 和 .NET Framework 4.8。本版未做 Authenticode 签名，请确认下载来源。
2. 双击安装程序，在当前账户下选择安装位置。已有 1.x 便携版时，先从托盘退出，再选择原目录。
3. 在开始菜单打开 **桌格 DeskGrid**，确认分组后点 **启用桌面分区**。可在「外观与操作」中管理登录自启。
4. 打开设置时，桌格会在后台检查 GitHub 正式版。仅发现新版时，左上角才会显示 **更新到…**。点击后选择 **下载并更新**，程序核对安装包大小和 SHA-256 后原位升级并重启。想立即检查，可以点击左下角的版本号。

自动检查成功后 6 小时内沿用结果，失败后 15 分钟内不自动重试。检查更新无需登录 GitHub，也不会上传桌面文件或布局。布局和快照留在本机的 `%LOCALAPPDATA%\DeskGrid` 目录。可通过 Windows「已安装的应用」卸载，保留个人布局和备份。

## 桌面操作

- **托盘** 双击打开设置。右键可快速查看、查找、显示或隐藏分组、切换隐私模式、暂停或退出。刷新请在桌面空白处右键，或按 F5。
- **分组** 支持自动分类、多页、文件夹入口、四向吸附、宽度对齐、毛玻璃和悬停展开。
- **新建** 右键空白处可创建文件夹、文本文件、Word 文档和 Excel 工作簿。
- **删除** 选中文件或文件夹后右键删除或按 Delete。确认完整路径后移入 Windows 回收站。支持多选，文件夹的内容会一起移走。删除快捷方式会保留目标。
- **取消固定** 仅移除外部项目的引用。布局快照不能恢复文件，需要恢复删除的项目时请到回收站还原。
- **恢复原桌面** 右键托盘选择暂停，或在程序目录运行 `.\DeskGrid.exe --pause`。

## 编译与测试

在 Windows x64 上使用 PowerShell 和 .NET Framework 4.8。生成安装包还需要 NSIS 3（已验证 3.13）。请在单独的源码目录构建，避免覆盖正在使用的程序。

```powershell
.\build-installer.ps1
.\build.ps1 -Verify
```

可传入 `-Compiler '完整的 makensis.exe 路径'`。只构建应用时运行 `.\build.ps1`。`-Verify` 单独编译测试版，正式安装包不含测试套件。测试需要交互式桌面，会在 `checks/verify/checks` 下创建独立布局、界面预览和测试结果，并将专用样本文件、文件夹与快捷方式移入系统回收站。

## 发布新版

维护者修改 `src/App.cs` 的 `AssemblyVersion`，使用递增的四段版本号。末段为 0 时，发布标签和安装包名称省略末段。构建、测试后推送对应提交。使用 GitHub CLI 发布该提交和对应安装包。

```powershell
$fileVersion = [version](Get-Item .\DeskGrid.exe).VersionInfo.FileVersion
$v = if ($fileVersion.Revision -gt 0) { $fileVersion.ToString(4) } else { $fileVersion.ToString(3) }
gh release create "v$v" ".\DeskGrid-Setup-$v-x64.exe" --repo yesir01/DeskGrid --target (git rev-parse HEAD) --title "桌格 DeskGrid $v" --notes-file .\checks\release-notes.md --latest
```

运行前请将新版说明保存到 `checks\release-notes.md`。应用只识别此仓库的最新正式版，标签示例为 `v2.1.0` 或 `v2.1.0.1`。请保留安装包的原始文件名。
