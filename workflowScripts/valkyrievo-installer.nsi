Unicode true
!include "MUI2.nsh"

!ifndef SOURCE_DIR
  !define SOURCE_DIR "..\build\windows"
!endif
!ifndef SOURCE_PLAYER
  !define SOURCE_PLAYER "valkyrie"
!endif
!ifndef OUTPUT
  !define OUTPUT "..\build\ValkyrieVO-Setup.exe"
!endif
!ifndef VERSION
  !define VERSION "3.28"
!endif

!define PRODUCT "ValkyrieVO"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ValkyrieVO"

Name "${PRODUCT}"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\${PRODUCT}"
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetCompressorDictSize 32
ShowInstDetails show

!define MUI_ICON "..\web\logo.ico"
!define MUI_ABORTWARNING
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Section "ValkyrieVO"
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  File /r /x "Player*.log" /x "libritts-r-v1" /x "${SOURCE_PLAYER}.exe" /x "${SOURCE_PLAYER}_Data" "${SOURCE_DIR}\*"
  File /oname=valkyrievo.exe "${SOURCE_DIR}\${SOURCE_PLAYER}.exe"
  SetOutPath "$INSTDIR\valkyrievo_Data"
  File /r /x "libritts-r-v1" "${SOURCE_DIR}\${SOURCE_PLAYER}_Data\*"
  SetOutPath "$INSTDIR"

  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${PRODUCT}.lnk" "$INSTDIR\valkyrievo.exe"

  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${PRODUCT}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\valkyrievo.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  ReadRegStr $0 HKCU "${UNINSTALL_KEY}" "InstallLocation"
  StrCmp $0 $INSTDIR registered_install
  Abort

registered_install:
  Delete "$SMPROGRAMS\${PRODUCT}.lnk"
  Delete "$INSTDIR\valkyrievo.exe"
  Delete "$INSTDIR\valkyrie.exe"
  Delete "$INSTDIR\UnityCrashHandler64.exe"
  Delete "$INSTDIR\UnityPlayer.dll"
  Delete "$INSTDIR\dstorage.dll"
  Delete "$INSTDIR\dstoragecore.dll"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\NOTICE"
  Delete "$INSTDIR\LICENSE.txt"
  Delete "$INSTDIR\NOTICE.txt"
  Delete "$INSTDIR\.NET-Ogg-Vorbis-Encoder-LICENSE.txt"
  Delete "$INSTDIR\dotnetzip-license.rtf"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir /r "$INSTDIR\D3D12"
  RMDir /r "$INSTDIR\MonoBleedingEdge"
  RMDir /r "$INSTDIR\valkyrievo_Data"
  RMDir /r "$INSTDIR\valkyrie_Data"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
SectionEnd
