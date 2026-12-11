Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "staging\version.nsh"
Name "Checkpoint Companion"
OutFile "release\CheckpointCompanion-Setup.exe"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\Checkpoint Companion"
InstallDirRegKey HKCU "Software\CheckpointCompanion\Installer" "Directory"
SetCompressor /SOLID lzma
AllowSkipFiles off
SetOverwrite on
BrandingText "Checkpoint Companion"
VIProductVersion "${APP_FILE_VERSION}"
VIAddVersionKey "ProductName" "Checkpoint Companion"
VIAddVersionKey "FileVersion" "${APP_FILE_VERSION}"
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

Var AppMutex
; Keep the same named mutex as the app until installation is complete. This
; prevents the app from starting halfway through file replacement as well as
; refusing an update while an existing copy is running. Never kill the process.
!macro AcquireAppMutex
  System::Call 'kernel32::SetLastError(i 0)'
  System::Call 'kernel32::CreateMutexW(p 0, i 0, w "Local\CheckpointCompanion-66BDC614") p .r0 ?e'
  Pop $1
  ${If} $0 == 0
    SetErrorLevel 3
    MessageBox MB_OK|MB_ICONEXCLAMATION "Checkpoint could not check whether the app is running. Close the app and try again." /SD IDOK
    Abort
  ${EndIf}
  ${If} $1 == 183
    System::Call 'kernel32::CloseHandle(p r0)'
    SetErrorLevel 2
    MessageBox MB_OK|MB_ICONEXCLAMATION "Checkpoint Companion or another installer is running. Close it before installing or removing the app." /SD IDOK
    Abort
  ${EndIf}
  StrCpy $AppMutex $0
!macroend

!macro ReleaseAppMutex
  ${If} $AppMutex != ""
  ${AndIf} $AppMutex != 0
    System::Call 'kernel32::CloseHandle(p $AppMutex)'
    StrCpy $AppMutex 0
  ${EndIf}
!macroend

Function .onInit
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 528040
    SetErrorLevel 4
    MessageBox MB_OK|MB_ICONEXCLAMATION "Checkpoint Companion needs Microsoft .NET Framework 4.8 or later. Install the official runtime for Windows, then reopen this installer." /SD IDOK
    Abort
  ${EndIf}
  !insertmacro AcquireAppMutex
FunctionEnd

Function un.onInit
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}
  !insertmacro AcquireAppMutex
FunctionEnd

Section
  SetShellVarContext current
  ClearErrors
  !include "staging\install-files.nsh"
  ${If} ${Errors}
    SetErrorLevel 5
    Abort "Checkpoint files could not be installed. Close the app and retry the installer."
  ${EndIf}
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Checkpoint Companion.lnk" "$INSTDIR\CheckpointCompanion.exe"
  WriteRegStr HKCU "Software\CheckpointCompanion\Installer" "Directory" "$INSTDIR"
  WriteRegStr HKCU "Software\CheckpointCompanion\Installer" "Version" "${APP_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "DisplayName" "Checkpoint Companion"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "DisplayIcon" "$INSTDIR\CheckpointCompanion.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "NoModify" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion" "NoRepair" 1
  ${If} ${Errors}
    SetErrorLevel 6
    Abort "Checkpoint installation could not be registered. Retry the installer."
  ${EndIf}
SectionEnd

Function .onInstSuccess
  !insertmacro ReleaseAppMutex
FunctionEnd

Function .onGUIEnd
  !insertmacro ReleaseAppMutex
FunctionEnd

Function un.onUninstSuccess
  !insertmacro ReleaseAppMutex
FunctionEnd

Function un.onGUIEnd
  !insertmacro ReleaseAppMutex
FunctionEnd

Section "Uninstall"
  SetShellVarContext current
  Delete "$SMPROGRAMS\Checkpoint Companion.lnk"
  !include "staging\uninstall-files.nsh"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CheckpointCompanion"
  DeleteRegKey HKCU "Software\CheckpointCompanion\Installer"
SectionEnd
