# 桌格 DeskGrid

适用于 Windows x64 的中文桌面整理工具。用分组和文件夹入口整理桌面，按住 Shift 右键可打开 Windows 原生菜单。

[下载安装包](https://github.com/yesir01/DeskGrid/releases/latest) · [使用说明](使用说明.txt) · [反馈问题](https://github.com/yesir01/DeskGrid/issues)

## 安装与更新

1. 在最新正式版的附件中下载 `DeskGrid-Setup-版本号-x64.exe`。需要 Windows x64 和 .NET Framework 4.8。本版未做 Authenticode 签名，请确认下载来源。
2. 双击安装程序，在当前账户下选择安装位置。已有 1.x 便携版时，先从托盘退出，再选择原目录。
3. 在开始菜单打开 **桌格 DeskGrid**，确认分组后点 **启用桌面分区**。可在「外观与操作」中管理登录自启。
4. 日后点击设置左上角的 **检查更新**。出现新版本时，点击 **下载并更新**。程序通过 HTTPS 下载正式版 x64 安装包，核对 GitHub 提供的文件大小和 SHA-256，随后原位更新并重启。

检查更新无需登录 GitHub，也不会上传桌面文件或布局。布局和快照留在本机的 `%LOCALAPPDATA%\DeskGrid` 目录。可通过 Windows「已安装的应用」卸载，保留个人布局和备份。

## 桌面操作

- **分组** 支持自动分类、多页、文件夹入口、四向吸附、宽度对齐、毛玻璃和悬停展开。
- **新建** 右键空白处可创建文件夹、文本文件、Word 文档和 Excel 工作簿。
- **删除** 选中文件或文件夹后右键删除或按 Delete。确认完整路径后移入 Windows 回收站。支持多选，文件夹的内容会一起移走。删除快捷方式会保留目标。
- **取消固定** 仅移除外部项目的引用。布局快照不能恢复文件，需要恢复删除的项目时请到回收站还原。
- **恢复原桌面** 右键托盘选择暂停，或在程序目录运行 `.\DeskGrid.exe --pause`。

## 编译与测试

在 Windows x64 上使用 PowerShell 和 .NET Framework 4.8。生成安装包还需要 NSIS 3（已验证 3.13）。请在单独的源码目录构建，避免覆盖正在使用的程序。

```powershell
.\build-installer.ps1
$p = Start-Process .\DeskGrid.exe -ArgumentList '--verify' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw '验证失败，请检查 checks 目录' }
```

可传入 `-Compiler '完整的 makensis.exe 路径'`。只构建应用时运行 `.\build.ps1`。测试在交互式桌面上运行，会在 `checks` 下创建独立布局、界面预览和测试结果，并将专用样本文件、文件夹与快捷方式移入系统回收站。

## 发布新版

维护者修改 `src/App.cs` 的 `AssemblyVersion`，使用递增的四段版本号，最后一段为 0。构建、测试后推送对应提交。使用 GitHub CLI 发布该提交和对应安装包。

```powershell
$v = ([version](Get-Item .\DeskGrid.exe).VersionInfo.FileVersion).ToString(3)
gh release create "v$v" ".\DeskGrid-Setup-$v-x64.exe" --repo yesir01/DeskGrid --target (git rev-parse HEAD) --title "桌格 DeskGrid $v" --notes-file .\checks\release-notes.md --latest
```

运行前请将新版说明保存到 `checks\release-notes.md`。应用只识别此仓库的最新正式版，标签格式为 `v主版本.次版本.补丁号`。请保留安装包的原始文件名。
