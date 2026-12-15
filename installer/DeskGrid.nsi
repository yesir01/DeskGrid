Unicode true
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "x64.nsh"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskGrid"
!define TITLE "桌格 DeskGrid"
Name "桌格 DeskGrid"
OutFile "..\DeskGrid-Setup-${VERSION}-x64.exe"
; NSIS consumes /D= before .onInit. An empty default distinguishes an
; explicit /D= (including the standard path) from an omitted directory.
InstallDir ""
BrandingText "DeskGrid   ·   x64"
Icon "..\src\DeskGrid.ico"
UninstallIcon "..\src\DeskGrid.ico"
VIProductVersion "${FILEVERSION}"
VIAddVersionKey "ProductName" "桌格 DeskGrid"
VIAddVersionKey "CompanyName" "yesir01"
VIAddVersionKey "LegalCopyright" "DeskGrid"
VIAddVersionKey "FileDescription" "桌格 DeskGrid 安装程序"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
Var Mode
Var NoLaunch
Var ExplicitDir
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "安装桌格 DeskGrid ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "桌面分区、悬停展开和文件夹入口。$\r$\n$\r$\n本程序仅安装到当前 Windows 用户。更新会关闭正在运行的桌格，保留原有布局与设置。请先完成正在进行的文件操作。"
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipUpdatePage
!insertmacro MUI_PAGE_WELCOME
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipUpdatePage
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\DeskGrid.exe"
!define MUI_FINISHPAGE_RUN_TEXT "启动桌格"
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipUpdatePage
!insertmacro MUI_PAGE_FINISH
!define MUI_UNCONFIRMPAGE_TEXT_TOP "卸载将关闭桌格、恢复桌面图标偏好并移除桌格自启。个人布局、备份和桌面文件会保留。"
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"
Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "需要 64 位 Windows。" /SD IDOK
    Abort
  ${EndIf}
  SetShellVarContext current
  SetRegView 64
  ${GetParameters} $0
  StrCpy $Mode "Install"
  StrCpy $NoLaunch "0"
  ClearErrors
  ${GetOptions} $0 "/UPDATE" $1
  ${IfNot} ${Errors}
    StrCpy $Mode "Update"
    SetAutoClose true
  ${EndIf}
  ClearErrors
  ${GetOptions} $0 "/NOLAUNCH" $1
  ${IfNot} ${Errors}
    StrCpy $NoLaunch "1"
  ${EndIf}
  StrCpy $ExplicitDir "$INSTDIR"
  ${If} $ExplicitDir == ""
    ReadRegStr $INSTDIR HKCU "${KEY}" "InstallLocation"
    ${If} $INSTDIR == ""
      StrCpy $INSTDIR "$LOCALAPPDATA\Programs\DeskGrid"
    ${EndIf}
  ${EndIf}
FunctionEnd
Function SkipUpdatePage
  ${If} $Mode == "Update"
    Abort
  ${EndIf}
FunctionEnd
Section "桌格"
  SetRegView 64
  SetShellVarContext current
  ReadRegStr $2 HKCU "${KEY}" "InstallLocation"
  ${If} $2 != ""
  ${AndIf} $INSTDIR != $2
  ${AndIf} $INSTDIR != $ExplicitDir
    MessageBox MB_ICONSTOP "已有安装。更换目录前请先卸载原安装，个人布局将保留。" /SD IDOK
    SetErrorLevel 2
    Abort
  ${EndIf}
  ${If} $2 != $INSTDIR
  ${AndIf} ${FileExists} "$INSTDIR\Uninstall-DeskGrid.exe"
    ; SetupBridge validates the existing executable before replacing it.
    ${If} $Mode != "Update"
    ${OrIfNot} ${FileExists} "$INSTDIR\DeskGrid.exe"
      MessageBox MB_ICONSTOP "安装目录中已存在同名卸载文件，请换一个目录。" /SD IDOK
      SetErrorLevel 2
      Abort
    ${EndIf}
  ${EndIf}
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File /oname=DeskGridPayload.exe "..\DeskGrid.exe"
  DetailPrint "正在安装桌格 ${VERSION}"
  StrCpy $0 "4"
  ExecWait '"$PLUGINSDIR\DeskGridPayload.exe" --install-product "$INSTDIR"' $0
  ${If} $0 != 0
    ${If} $0 == 3
      MessageBox MB_ICONSTOP "请完成文件操作、关闭桌格的弹窗或退出其他目录的桌格后重试。" /SD IDOK
    ${Else}
      MessageBox MB_ICONSTOP "无法写入程序。请检查目录权限，或确认目录中没有更高版本或其他同名文件。" /SD IDOK
    ${EndIf}
    SetErrorLevel 3
    Abort
  ${EndIf}
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall-DeskGrid.exe"
  CreateShortcut "$SMPROGRAMS\桌格 DeskGrid.lnk" "$INSTDIR\DeskGrid.exe" "" "$INSTDIR\DeskGrid.exe" 0
  WriteRegStr HKCU "${KEY}" "DisplayName" "桌格 DeskGrid"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" '"$INSTDIR\DeskGrid.exe",0'
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "Publisher" "yesir01"
  WriteRegStr HKCU "${KEY}" "URLInfoAbout" "https://github.com/yesir01/DeskGrid"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall-DeskGrid.exe"'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  ${If} $Mode == "Update"
  ${AndIf} $NoLaunch == "0"
    Exec '"$INSTDIR\DeskGrid.exe"'
  ${EndIf}
SectionEnd
Section "Uninstall"
  SetRegView 64
  SetShellVarContext current
  ReadRegStr $2 HKCU "${KEY}" "InstallLocation"
  ${If} $INSTDIR != $2
    MessageBox MB_ICONSTOP "请从 Windows 的已安装应用中卸载桌格。" /SD IDOK
    SetErrorLevel 2
    Abort
  ${EndIf}
  StrCpy $0 "4"
  ExecWait '"$INSTDIR\DeskGrid.exe" --unregister-product' $0
  ${If} $0 != 0
    MessageBox MB_ICONSTOP "请先完成文件操作并退出桌格，然后重试。" /SD IDOK
    SetErrorLevel 3
    Abort
  ${EndIf}
  Sleep 500
  ClearErrors
  Delete "$INSTDIR\DeskGrid.exe"
  ${If} ${Errors}
    MessageBox MB_ICONSTOP "程序文件仍在使用，请稍后重试。" /SD IDOK
    SetErrorLevel 4
    Abort
  ${EndIf}
  Delete "$SMPROGRAMS\桌格 DeskGrid.lnk"
  DeleteRegKey HKCU "${KEY}"
  Delete "$INSTDIR\Uninstall-DeskGrid.exe"
  RMDir "$INSTDIR"
SectionEnd
