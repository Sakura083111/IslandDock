Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "nsDialogs.nsh"
!include "FileFunc.nsh"

Var UpdatePid
Var ParentProcess
Var ReadyEvent
Var Stage

Var WeatherBox
Var EnableWeather

!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\IslandDock"
Name "IslandDock"
OutFile "..\dist\IslandDock-Setup-${VERSION}-x64.exe"
InstallDir "$LOCALAPPDATA\Programs\IslandDock"
RequestExecutionLevel user
SetCompressor /SOLID lzma
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "IslandDock"
VIAddVersionKey "ProductVersion" "${VERSION}.0"
VIAddVersionKey "FileDescription" "IslandDock Setup"
VIAddVersionKey "FileVersion" "${VERSION}.0"
VIAddVersionKey "LegalCopyright" "IslandDock contributors"

!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\IslandDock.exe"
!define MUI_FINISHPAGE_RUN_TEXT "启动 IslandDock"
Page custom DesktopOptions ReadDesktopOptions
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"
!insertmacro MUI_LANGUAGE "English"

Function DesktopOptions
  !insertmacro MUI_HEADER_TEXT "安装 IslandDock" "仅为当前 Windows 账户安装"
  nsDialogs::Create 1018
  Pop $0
  ${If} $0 == error
    Abort
  ${EndIf}
  ${NSD_CreateLabel} 0 0 100% 38u "运行时会为 Dock 和菜单栏预留屏幕空间，首次启动默认隐藏桌面图标。右键 Dock 可恢复图标或退出。每天向 GitHub 检查正式版，可在「浮岛 → 检查更新」关闭。仅在点击「立即更新」后下载安装。"
  Pop $0
  ${NSD_CreateCheckbox} 0 42u 100% 16u "启用天气小组件（首次使用时选择城市）"
  Pop $WeatherBox
  ${If} ${FileExists} "$INSTDIR\IslandDock.exe"
  ${AndIfNot} ${FileExists} "$INSTDIR\tile-2.txt.off"
    ${NSD_Check} $WeatherBox
  ${EndIf}
  ${NSD_CreateLabel} 0 63u 100% 41u "搜索和选定城市后，Open-Meteo 可接收查询词、城市坐标和网络 IP。设置和天气缓存保存在本机，可右键天气组件关闭。"
  Pop $0
  ${NSD_CreateLink} 0 110u 100% 16u "查看完整隐私政策"
  Pop $0
  ${NSD_OnClick} $0 OpenPrivacy
  nsDialogs::Show
FunctionEnd

Function OpenPrivacy
  Pop $0
  ExecShell "open" "https://github.com/Sakura083111/IslandDock/blob/main/PRIVACY.md"
FunctionEnd

Function ReadDesktopOptions
  ${NSD_GetState} $WeatherBox $EnableWeather
FunctionEnd

Function .onInit
  SetShellVarContext current
  SetRegView 64
  ReadRegStr $0 HKLM "SOFTWARE\Microsoft\Windows NT\CurrentVersion" "CurrentBuildNumber"
  ${IfNot} ${IsNativeAMD64}
  ${OrIf} $0 < 22000
    MessageBox MB_ICONSTOP "IslandDock 需要 Windows 11 x64。" /SD IDOK
    SetErrorLevel 1
    Quit
  ${EndIf}
FunctionEnd

; Do not overwrite or remove the executable while Windows has it mapped.
!macro RequireClosed
  ${If} ${FileExists} "$INSTDIR\IslandDock.exe"
    System::Call 'kernel32::CreateFileW(w "$INSTDIR\IslandDock.exe", i 0x40000000, i 0, p 0, i 3, i 0x80, p 0) p.r0'
    ${If} $0 == -1
      MessageBox MB_ICONSTOP "请从 Dock 右键菜单退出 IslandDock，然后重试。" /SD IDOK
      SetErrorLevel 2
      Quit
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r0)'
  ${EndIf}
!macroend


; Stage both binaries on the target volume before asking the old Dock to exit.
Function PrepareUpdate
  System::Call 'kernel32::OpenProcess(i 0x100000, i 0, i $UpdatePid) p.r0'
  StrCpy $ParentProcess $0
  System::Call 'kernel32::OpenEventW(i 2, i 0, w "Local\IslandDock.Update.$UpdatePid") p.r0'
  StrCpy $ReadyEvent $0
  ${If} $ParentProcess == 0
  ${OrIf} $ReadyEvent == 0
  ${OrIfNot} ${FileExists} "$INSTDIR\IslandDock.exe"
    SetErrorLevel 3
    Quit
  ${EndIf}
  ClearErrors
  GetTempFileName $Stage "$INSTDIR"
  IfErrors prepareFailed
  Delete "$Stage"
  CreateDirectory "$Stage"
  IfErrors prepareFailed
  Return
prepareFailed:
  SetErrorLevel 4
  Quit
FunctionEnd

Function ApplyUpdate
  SetOutPath "$INSTDIR"
  StrCpy $0 $ReadyEvent
  System::Call 'kernel32::SetEvent(p r0) i.r1'
  System::Call 'kernel32::CloseHandle(p r0)'
  StrCpy $0 $ParentProcess
  System::Call 'kernel32::WaitForSingleObject(p r0, i 30000) i.r1'
  System::Call 'kernel32::CloseHandle(p r0)'
  ${If} $1 != 0
    Delete "$Stage\IslandDock.exe"
    Delete "$Stage\IslandGlass.dll"
    RMDir "$Stage"
    SetErrorLevel 5
    Quit
  ${EndIf}

  ClearErrors
  Rename "$INSTDIR\IslandDock.exe" "$Stage\old.exe"
  IfErrors retryOld
  ${If} ${FileExists} "$INSTDIR\IslandGlass.dll"
    Rename "$INSTDIR\IslandGlass.dll" "$Stage\old.dll"
    IfErrors restoreExe
  ${EndIf}
  Rename "$Stage\IslandGlass.dll" "$INSTDIR\IslandGlass.dll"
  IfErrors restoreDll
  Rename "$Stage\IslandDock.exe" "$INSTDIR\IslandDock.exe"
  IfErrors removeDll
  Delete "$Stage\old.exe"
  Delete "$Stage\old.dll"
  RMDir "$Stage"
  Return

removeDll:
  Delete "$INSTDIR\IslandGlass.dll"
restoreDll:
  Rename "$Stage\old.dll" "$INSTDIR\IslandGlass.dll"
restoreExe:
  Rename "$Stage\old.exe" "$INSTDIR\IslandDock.exe"
retryOld:
  Delete "$Stage\IslandDock.exe"
  Delete "$Stage\IslandGlass.dll"
  RMDir "$Stage"
  Exec '"$INSTDIR\IslandDock.exe"'
  MessageBox MB_ICONSTOP "更新未完成，请关闭占用程序文件的应用后重试。"
  SetErrorLevel 6
  Quit
FunctionEnd

Section "IslandDock"
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/ISLANDUPDATE=" $UpdatePid
  ${If} ${Errors}
    StrCpy $UpdatePid ""
  ${EndIf}
  ${If} $UpdatePid != ""
    Call PrepareUpdate
    SetOutPath "$Stage"
  ${Else}
    !insertmacro RequireClosed
    SetOutPath "$INSTDIR"
  ${EndIf}
  ; An unattended update keeps the existing preference.
  ${If} $EnableWeather == ""
  ${AndIfNot} ${FileExists} "$INSTDIR\IslandDock.exe"
    StrCpy $EnableWeather ${BST_UNCHECKED}
  ${EndIf}
  File "..\dist\IslandDock.exe"
  File "..\dist\IslandGlass.dll"
  ${If} $UpdatePid != ""
    Call ApplyUpdate
    ; Standalone builds should not acquire a second registered installation.
    ${IfNot} ${FileExists} "$INSTDIR\Uninstall.exe"
      Goto launchUpdate
    ${EndIf}
  ${EndIf}
  ${If} $EnableWeather == "${BST_UNCHECKED}"
    ClearErrors
    FileOpen $0 "$INSTDIR\tile-2.txt.off" w
    ${If} ${Errors}
      Abort "无法保存天气选项。"
    ${EndIf}
    FileClose $0
  ${ElseIf} $EnableWeather == "${BST_CHECKED}"
    Delete "$INSTDIR\tile-2.txt.off"
  ${EndIf}
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\IslandDock.lnk" "$INSTDIR\IslandDock.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "IslandDock"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\IslandDock.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '$\"$INSTDIR\Uninstall.exe$\" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
launchUpdate:
  ${If} $UpdatePid != ""
    ClearErrors
    Exec '"$INSTDIR\IslandDock.exe"'
    ${If} ${Errors}
      MessageBox MB_ICONSTOP "升级完成，请重新启动 IslandDock。"
    ${EndIf}
  ${EndIf}
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  SetRegView 64
  !insertmacro RequireClosed
  Delete "$SMPROGRAMS\IslandDock.lnk"
  Delete "$INSTDIR\IslandDock.exe"
  Delete "$INSTDIR\IslandGlass.dll"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
SectionEnd
