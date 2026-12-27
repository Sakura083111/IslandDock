Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"

!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\IslandDock"
Name "IslandDock"
OutFile "..\dist\IslandDock-Setup-${VERSION}-x64.exe"
InstallDir "$LOCALAPPDATA\Programs\IslandDock"
RequestExecutionLevel user
SetCompressor /SOLID lzma
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "IslandDock"
VIAddVersionKey "FileDescription" "IslandDock Setup"
VIAddVersionKey "FileVersion" "${VERSION}.0"
VIAddVersionKey "LegalCopyright" "IslandDock contributors"

!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\IslandDock.exe"
!define MUI_FINISHPAGE_RUN_TEXT "启动 IslandDock"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"
!insertmacro MUI_LANGUAGE "English"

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

Section "IslandDock"
  !insertmacro RequireClosed
  SetOutPath "$INSTDIR"
  File "..\dist\IslandDock.exe"
  File "..\dist\IslandGlass.dll"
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
