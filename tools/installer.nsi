; Installer for one Windows account, so it asks for no administrator rights. Built by tools/release.sh.
Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "FileFunc.nsh"

!define NAME "Ostrich Farm"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\OstrichFarm"
Name "${NAME}"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\${NAME}"
InstallDirRegKey HKCU "${KEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "${NAME} ${VERSION}, made by TooManyHooks"
VIProductVersion "${NUMBER}"
VIAddVersionKey "ProductName" "${NAME}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileVersion" "${NUMBER}"
VIAddVersionKey "FileDescription" "${NAME} Setup"
VIAddVersionKey "CompanyName" "TooManyHooks"
VIAddVersionKey "LegalCopyright" "Copyright 2026 TooManyHooks"

!define MUI_ICON "${__FILEDIR__}/../game/icon.ico"
!define MUI_UNICON "${__FILEDIR__}/../game/icon.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "${NAME} ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "This installs ${NAME} for your Windows account.$\r$\n$\r$\nIf you already have it, it is replaced. Your ostriches, settings and Twitch sign-in stay."
!define MUI_FINISHPAGE_RUN "$INSTDIR\OstrichFarm.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Start ${NAME}"
!define MUI_FINISHPAGE_NOAUTOCLOSE
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

; A program that is running cannot be replaced: its file cannot be opened for writing.
!macro NOTRUNNING un
Function ${un}NotRunning
  StrCpy $R1 0
  again:
  IfFileExists "$INSTDIR\OstrichFarm.exe" 0 free
  ClearErrors
  FileOpen $R0 "$INSTDIR\OstrichFarm.exe" a
  IfErrors 0 closed
  ; After an update from inside the app it needs a moment to save and close.
  IntOp $R1 $R1 + 1
  Sleep 500
  IntCmp $R1 20 ask again ask
  ask:
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "${NAME} is still running. Close it, also next to the clock, and try again." /SD IDCANCEL IDRETRY retry
  Abort
  retry:
  StrCpy $R1 0
  Goto again
  closed:
  FileClose $R0
  free:
FunctionEnd
!macroend
!insertmacro NOTRUNNING ""
!insertmacro NOTRUNNING "un."

; Only what the installer brought. A folder that somebody else also uses is never emptied.
!macro REMOVEFILES
  RMDir /r "$INSTDIR\web"
  RMDir /r "$INSTDIR\data_OstrichFarm_windows_x86_64"
  Delete "$INSTDIR\OstrichFarm.exe"
  Delete "$INSTDIR\THIRD-PARTY.txt"
  Delete "$INSTDIR\FONT-LICENSES.txt"
  Delete "$INSTDIR\Update log.md"
!macroend

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "${NAME} needs 64-bit Windows." /SD IDOK
    Abort
  ${EndIf}
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "${NAME} needs Windows 10 or 11." /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

Section "${NAME}" Main
  SectionIn RO
  Call NotRunning
  !insertmacro REMOVEFILES
  SetOutPath "$INSTDIR"
  File /r "${FILES}/*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\OstrichFarm.exe"
  WriteRegStr HKCU "${KEY}" "DisplayName" "${NAME}"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\OstrichFarm.exe"
  WriteRegStr HKCU "${KEY}" "Publisher" "TooManyHooks"
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${KEY}" "EstimatedSize" "$0"
SectionEnd

Section "Shortcut on the desktop" Desktop
  CreateShortcut "$DESKTOP\${NAME}.lnk" "$INSTDIR\OstrichFarm.exe"
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${Main} "The program."
  !insertmacro MUI_DESCRIPTION_TEXT ${Desktop} "Puts the ostrich on your desktop."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

UninstallText "Your ostriches, settings and backups stay in %APPDATA%\OstrichFarm. Delete that folder yourself if you no longer want them."
Section "Uninstall"
  Call un.NotRunning
  !insertmacro REMOVEFILES
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${NAME}.lnk"
  Delete "$DESKTOP\${NAME}.lnk"
  DeleteRegKey HKCU "${KEY}"
SectionEnd
