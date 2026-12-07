Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
Name "Checkpoint Companion"
OutFile "release\CheckpointCompanion-Setup.exe"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\Checkpoint Companion"
InstallDirRegKey HKCU "Software\CheckpointCompanion\Installer" "Directory"
SetCompressor /SOLID lzma
BrandingText "Checkpoint Companion"
VIProductVersion "1.2.0.0"
VIAddVersionKey "ProductName" "Checkpoint Companion"
VIAddVersionKey "FileVersion" "1.2.0.0"
VIAddVersionKey "FileDescription" "Checkpoint Companion per-user installer"
VIAddVersionKey "LegalCopyright" "Checkpoint Companion"
!define MUI_ICON "checkpoint.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\CheckpointCompanion.exe"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 528040
    MessageBox MB_OK|MB_ICONEXCLAMATION "Checkpoint Companion needs Microsoft .NET Framework 4.8 or later. Install the official runtime for Windows, then reopen this installer."
    Abort
  ${EndIf}
FunctionEnd

Function un.onInit
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}
FunctionEnd

Section
  SetShellVarContext current
  !include "staging\install-files.nsh"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Checkpoint Companion.lnk" "$INSTDIR\CheckpointCompanion.exe"
  WriteRegStr HKCU "Software\CheckpointCompanion\Installer" "Directory" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "DisplayName" "Checkpoint Companion"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "DisplayVersion" "1.2.0"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "DisplayIcon" "$INSTDIR\CheckpointCompanion.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "NoModify" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  Delete "$SMPROGRAMS\Checkpoint Companion.lnk"
  !include "staging\uninstall-files.nsh"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion"
  DeleteRegKey HKCU "Software\CheckpointCompanion\Installer"
SectionEnd
