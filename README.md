# 桌格 DeskGrid

适用于 Windows x64 的中文桌面整理工具。用分组和文件夹入口整理桌面，按住 Shift 右键可打开 Windows 原生菜单。

[下载安装包](https://github.com/yesir01/DeskGrid/releases/latest) · [使用说明](使用说明.txt) · [反馈问题](https://github.com/yesir01/DeskGrid/issues)

[![播放桌格 DeskGrid 桌面整理演示，1 分 20 秒](docs/poster.jpg)](https://yesir01.github.io/DeskGrid/)

▶ [在线观看中文演示](https://yesir01.github.io/DeskGrid/) · [下载 MP4](https://yesir01.github.io/DeskGrid/DeskGrid-2.1.0-zh-CN.mp4) · [中文字幕](docs/DeskGrid.zh-CN.srt)

视频使用模拟文件和路径，配有 AI 旁白。点击播放页上的章节可直接查看悬停展开、项目标签、自动归类和会议隐私模式。

## 安装与更新

**2.3.4**　展开和收起按绘制帧推进，遇到卡顿时限制单帧跳动。动画结束后释放临时缓存并停止绘制回调。启用分区时先确认 Windows 桌面图标已隐藏，再显示分组。布局快照改为仅手动保存，升级会清理旧版自动生成的「自动」「排列前」「恢复前」快照。

1. 在最新正式版的附件中下载 `DeskGrid-Setup-版本号-x64.exe`。需要 Windows x64 和 .NET Framework 4.8。本版未做 Authenticode 签名，请确认下载来源。
2. 双击安装程序，在当前账户下选择安装位置。已有 1.x 便携版时，先从托盘退出，再选择原目录。
3. 在开始菜单打开 **桌格 DeskGrid**，确认分组后点 **启用桌面分区**。可在「外观与操作」中管理登录自启。
4. 打开设置时，桌格会在后台检查 GitHub 正式版。仅发现新版时，左上角才会显示 **更新到…**。点击后选择 **下载并更新**，程序核对安装包大小和 SHA-256 后原位升级并重启。想立即检查，可以点击左下角的版本号。

自动检查成功后 6 小时内沿用结果，失败后 15 分钟内不自动重试。检查更新无需登录 GitHub，也不会上传桌面文件或布局。布局和快照留在本机的 `%LOCALAPPDATA%\DeskGrid` 目录。可通过 Windows「已安装的应用」卸载，保留个人布局和备份。

## 桌面操作

- **托盘** 双击打开设置。右键可快速查看、查找、显示或隐藏分组、切换隐私模式、暂停或退出。刷新请在桌面空白处右键，或按 F5。
- **分组** 支持自动分类、多页、四向吸附、宽度对齐和悬停展开。在「显示选项」中可勾选「平时隐藏标题栏（移入显示）」。
- **选择与排序** 在组内空白处按住左键拖动框选。用方向键切换选中项，按住 Shift 可连续多选。默认排序下可拖动图标调整顺序。
- **文件操作** 选中一项按 F2 重命名。用 Ctrl+X 剪切、Ctrl+C 复制、Ctrl+V 粘贴。粘贴到普通分组会将文件放到桌面并固定到当前标签。在普通分组之间拖放只更改引用。
- **文件夹入口** 粘贴或拖入的文件会放到当前浏览的目录。拖放默认同盘移动、跨盘复制，按住 Ctrl 复制，按住 Shift 移动。
- **系统入口** 右键桌面或普通分组空白处，选择「添加系统入口」。可添加此电脑、回收站、控制面板和个人文件夹。右键回收站入口可清空回收站。
- **新建** 右键空白处可创建文件夹、文本文件、Word 文档和 Excel 工作簿。
- **删除** 选中文件或文件夹后右键删除或按 Delete。确认完整路径后移入 Windows 回收站。支持多选，文件夹的内容会一起移走。删除快捷方式会保留目标。
- **取消固定** 选择「取消固定并按规则归类」可移除固定引用，保留原文件。布局快照不能恢复文件，需要恢复删除的项目时请到回收站还原。
- **恢复原桌面** 右键托盘选择暂停，或在程序目录运行 `.\DeskGrid.exe --pause`。

## 诊断日志

右键托盘中的桌格图标，选择「打开日志文件夹」，即可查看 `%LOCALAPPDATA%\DeskGrid\Logs` 下的日志。后台每 5 秒检查界面响应和私有内存，通常每分钟记录一次摘要。日志仅保存在本机，单卷约 4 MB，每天最多 6 卷，保留约 7 天。异常信息可能包含路径，分享前请检查。内存告警时会尝试读取显存数据，在 Logs 目录创建 gpu.txt 可在常规摘要中也记录显存。

默认允许 WPF 使用硬件加速以减少展开和收起时的卡顿，显卡驱动可能占用更多共享内存。若出现显卡兼容性问题，或希望降低内存占用，请在 %LOCALAPPDATA%\DeskGrid 下新建空文件 software.txt 并重启桌格。删除该文件后重启即可恢复默认模式。旧版的 hardware.txt 无需保留。

在该文件夹中新建空文件 `quiet.txt` 并重启桌格，可关闭详细调试日志。删除该文件并重启即可恢复。

## 编译与测试

在 Windows x64 上使用 PowerShell 和 .NET Framework 4.8。生成安装包还需要 NSIS 3（已验证 3.13）。请在单独的源码目录构建，避免覆盖正在使用的程序。

```powershell
.\build-installer.ps1
.\build.ps1 -Verify
```

可传入 `-Compiler '完整的 makensis.exe 路径'`。只构建应用时运行 `.\build.ps1`。`-Verify` 单独编译测试版，正式安装包不含测试套件。测试需要交互式桌面，会在 `checks/verify/checks` 下创建独立布局、界面预览和测试结果，并将专用样本文件、文件夹与快捷方式移入系统回收站。

## 发布新版

维护者修改 `src/App.cs` 中的 `Program.ReleaseVersion`。发布版本统一使用三段数字，依次为主版本号、次版本号和补丁号，例如 `2.3.4`。构建、测试后推送对应提交。使用 GitHub CLI 发布该提交和对应安装包。

```powershell
$v = (Get-Item .\DeskGrid.exe).VersionInfo.FileVersion
if ($v -notmatch '\A(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}\z') { throw '请使用三段版本号' }
gh release create "v$v" ".\DeskGrid-Setup-$v-x64.exe" --repo yesir01/DeskGrid --target (git rev-parse HEAD) --title "桌格 DeskGrid $v" --notes-file .\checks\release-notes.md --latest
```

运行前请将新版说明保存到 `checks\release-notes.md`。应用只识别此仓库的最新正式版，标签示例为 `v2.3.4`。请保留安装包的原始文件名。
