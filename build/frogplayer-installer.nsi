; Frog Player Windows x64 Pro NSIS Installer Script (ADVANCED EDITION)
; -------------------------------------------------------------------
; Features:
;   - Single-instance mutex guard (prevents concurrent setup runs)
;   - Previous-version detection with safe in-place upgrade or clean reinstall
;   - Pre-install free disk space check (MB-based, safe on 2TB+ drives)
;   - Multi-language UI: English + Hindi
;   - Branded sidebar/header graphics + Finish page Quick Start & Compatibility links
;   - Custom Playback Profile & Theme page (LAV HW decode, WASAPI, Theme, Auto-update)
;   - Safe backup of settings.json & library.db before overwrite
;   - Pre-created CrashLogs directory
;   - Windows Default Apps registration & Explorer right-click integration
;   - Enterprise silent & repair CLI switches:
;       /S /THEME=<FrogCobalt|FrogDark|FrogEmerald|FrogLight>
;       /NOAUTOUPDATE=1 /HWDECODE=<Auto|DXVA2|D3D11|Software> /NORMALIZER=1
;       /REPAIR (re-creates shortcuts, context menus, and core file associations)
; -------------------------------------------------------------------

Unicode True
XPStyle on
ManifestDPIAware true
ManifestSupportedOS all

!ifndef PUBLISH_DIR
  !define PUBLISH_DIR "..\artifacts\portable\FrogPlayer-win-x64"
!endif
!ifndef OUT_FILE
  !define OUT_FILE "..\artifacts\installer\setup-frogplayer-win64.exe"
!endif
!ifndef ICON_FILE
  !define ICON_FILE "..\assets\branding\FrogPlayerIcon.ico"
!endif
!ifndef HEADER_BMP
  !define HEADER_BMP "..\assets\branding\installer-header.bmp"
!endif
!ifndef SIDEBAR_BMP
  !define SIDEBAR_BMP "..\assets\branding\installer-sidebar.bmp"
!endif
!ifndef PRODUCT_VERSION
  !error "Pass /DPRODUCT_VERSION=<application version>."
!endif
!ifndef FILE_VERSION
  !error "Pass /DFILE_VERSION=<four-part numeric file version>."
!endif
!ifndef PRODUCT_PUBLISHER
  !error "Pass /DPRODUCT_PUBLISHER=<verified legal publisher name>."
!endif

!define PRODUCT_NAME "Frog Player"
!define PRODUCT_EXE "FrogPlayer.App.exe"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\FrogPlayer"
!define CLIENT_MEDIA_KEY "Software\Clients\Media\Frog Player"
; Minimum free disk space required, in MB (500 MB)
!define MIN_FREE_SPACE_MB 500

Name "${PRODUCT_NAME}"
Caption "${PRODUCT_NAME} Setup"
BrandingText "${PRODUCT_PUBLISHER} - ${PRODUCT_NAME}"
OutFile "${OUT_FILE}"
InstallDir "$PROGRAMFILES64\FrogPlayer"
InstallDirRegKey HKLM "Software\FrogPlayer" "InstallDir"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
SetOverwrite on
ShowInstDetails hide
ShowUnInstDetails hide

VIProductVersion "${FILE_VERSION}"
VIAddVersionKey "ProductName" "${PRODUCT_NAME}"
VIAddVersionKey "CompanyName" "${PRODUCT_PUBLISHER}"
VIAddVersionKey "FileDescription" "${PRODUCT_NAME} Studio Installer (x64)"
VIAddVersionKey "FileVersion" "${FILE_VERSION}"
VIAddVersionKey "ProductVersion" "${PRODUCT_VERSION}"
VIAddVersionKey "OriginalFilename" "setup-frogplayer-win64.exe"
VIAddVersionKey "ProductArchitecture" "x64"
VIAddVersionKey "LegalCopyright" "Copyright (c) 2026 ${PRODUCT_PUBLISHER}"

!include "MUI2.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "nsDialogs.nsh"

; Branded MUI2 Wizard Configuration
!define MUI_ABORTWARNING
!define MUI_ICON "${ICON_FILE}"
!define MUI_UNICON "${ICON_FILE}"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "${HEADER_BMP}"
!define MUI_HEADERIMAGE_UNBITMAP "${HEADER_BMP}"
!define MUI_WELCOMEFINISHPAGE_BITMAP "${SIDEBAR_BMP}"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "${SIDEBAR_BMP}"
!define MUI_COMPONENTSPAGE_SMALLDESC
!define MUI_LANGDLL_ALLLANGUAGES
!define MUI_LANGDLL_REGISTRY_ROOT "HKCU"
!define MUI_LANGDLL_REGISTRY_KEY "Software\FrogPlayer"
!define MUI_LANGDLL_REGISTRY_VALUENAME "InstallerLanguage"

!define MUI_WELCOMEPAGE_TITLE "Welcome to ${PRODUCT_NAME} Setup"
!define MUI_WELCOMEPAGE_TEXT "Setup will guide you through the installation of ${PRODUCT_NAME} ${PRODUCT_VERSION}.$\r$\n$\r$\nIt is recommended that you close all other applications before starting Setup. This will make it possible to update relevant system files without having to reboot your computer.$\r$\n$\r$\nClick Next to continue."

; Preset Install Types
InstType "Full (Recommended)"
InstType "Standard (Shortcuts & Media)"
InstType "Minimal (Core Only)"

; ---------------------------------------------------------------------------
; Variables
; ---------------------------------------------------------------------------
Var DialogProfile
Var CtlHwDecode
Var CtlAudioOut
Var CtlTheme
Var CtlNormalizer
Var CtlSeekThumbs
Var CtlApplySettings
Var CtlAutoUpdate
Var CtlDetectInfo

Var ValHwDecode
Var ValAudioOut
Var ValTheme
Var ValNormalizer
Var ValSeekThumbs
Var ValApplySettings
Var ValAutoUpdate
Var HasCliProfileOverride
Var ExistingSettingsFound
Var InstallSizeKB

Var PrevVersion
Var PrevInstallDir
Var PrevUninstaller
Var IsUpgrade

; ---------------------------------------------------------------------------
; File Association Macro
; ---------------------------------------------------------------------------
!macro RegisterExt EXT
  WriteRegStr HKCR "${EXT}\OpenWithProgids" "FrogPlayer.MediaFile" ""
  WriteRegStr HKLM "${CLIENT_MEDIA_KEY}\Capabilities\FileAssociations" "${EXT}" "FrogPlayer.MediaFile"
!macroend

; ---------------------------------------------------------------------------
; Helper Functions
; ---------------------------------------------------------------------------

Function EnsureAppClosed
  nsExec::ExecToStack '"$SYSDIR\cmd.exe" /C tasklist /NH /FI "IMAGENAME eq ${PRODUCT_EXE}" | find /I "${PRODUCT_EXE}"'
  Pop $0
  Pop $1
  ${If} $0 == 0
    ${If} ${Silent}
      nsExec::ExecToLog '"$SYSDIR\taskkill.exe" /F /IM ${PRODUCT_EXE}'
      Sleep 600
    ${Else}
      MessageBox MB_ICONQUESTION|MB_YESNO "$(MSG_APP_RUNNING)" IDYES do_kill
      Abort
      do_kill:
      nsExec::ExecToLog '"$SYSDIR\taskkill.exe" /F /IM ${PRODUCT_EXE}'
      Sleep 600
    ${EndIf}
  ${EndIf}
FunctionEnd

Function un.EnsureAppClosed
  nsExec::ExecToStack '"$SYSDIR\cmd.exe" /C tasklist /NH /FI "IMAGENAME eq ${PRODUCT_EXE}" | find /I "${PRODUCT_EXE}"'
  Pop $0
  Pop $1
  ${If} $0 == 0
    ${If} ${Silent}
      nsExec::ExecToLog '"$SYSDIR\taskkill.exe" /F /IM ${PRODUCT_EXE}'
      Sleep 600
    ${Else}
      MessageBox MB_ICONQUESTION|MB_YESNO "$(MSG_APP_RUNNING_UN)" IDYES do_ukill
      Abort
      do_ukill:
      nsExec::ExecToLog '"$SYSDIR\taskkill.exe" /F /IM ${PRODUCT_EXE}'
      Sleep 600
    ${EndIf}
  ${EndIf}
FunctionEnd

Function CheckDiskSpace
  ${GetRoot} "$INSTDIR" $0
  ${DriveSpace} "$0" "/D=F /S=M" $1
  IntCmpU $1 ${MIN_FREE_SPACE_MB} space_ok space_low space_ok
  space_low:
    MessageBox MB_ICONSTOP|MB_OK "$(MSG_LOW_DISK_SPACE)"
    Abort
  space_ok:
FunctionEnd

Function CheckSingleInstance
  System::Call 'kernel32::CreateMutex(i 0, i 0, t "FrogPlayerSetupMutex") i .r1 ?e'
  Pop $0
  ${If} $0 == 183 ; ERROR_ALREADY_EXISTS
    ${IfNot} ${Silent}
      MessageBox MB_ICONSTOP|MB_OK "$(MSG_ALREADY_RUNNING)"
    ${EndIf}
    Abort
  ${EndIf}
FunctionEnd

Function ParseCommandLineOverrides
  StrCpy $HasCliProfileOverride "0"
  ${GetParameters} $9

  StrCpy $R8 "0"
  ClearErrors
  ${GetOptions} "$9" "/RESTART=" $0
  ${IfNot} ${Errors}
    ${If} $0 == "1"
      StrCpy $R8 "1"
    ${EndIf}
  ${EndIf}

  ClearErrors
  ${GetOptions} "$9" "/THEME=" $0
  ${IfNot} ${Errors}
    StrCpy $ValTheme $0
    StrCpy $HasCliProfileOverride "1"
  ${EndIf}

  ClearErrors
  ${GetOptions} "$9" "/HWDECODE=" $0
  ${IfNot} ${Errors}
    ${If} $0 == "DXVA2"
      StrCpy $ValHwDecode "DXVA2 (Legacy GPU)"
    ${ElseIf} $0 == "D3D11"
      StrCpy $ValHwDecode "Direct3D11 Zero-Copy"
    ${ElseIf} $0 == "Software"
      StrCpy $ValHwDecode "Software (FFmpeg CPU)"
    ${Else}
      StrCpy $ValHwDecode "Auto (D3D11VA)"
    ${EndIf}
    StrCpy $HasCliProfileOverride "1"
  ${EndIf}

  ClearErrors
  ${GetOptions} "$9" "/NOAUTOUPDATE=" $0
  ${IfNot} ${Errors}
    ${If} $0 == "1"
      StrCpy $ValAutoUpdate ${BST_UNCHECKED}
      StrCpy $HasCliProfileOverride "1"
    ${EndIf}
  ${EndIf}

  ClearErrors
  ${GetOptions} "$9" "/NORMALIZER=" $0
  ${IfNot} ${Errors}
    ${If} $0 == "1"
      StrCpy $ValNormalizer ${BST_CHECKED}
      StrCpy $HasCliProfileOverride "1"
    ${EndIf}
  ${EndIf}

  ClearErrors
  ${GetOptions} "$9" "/REPAIR" $0
  ${IfNot} ${Errors}
    StrCpy $R9 "1"
  ${Else}
    ClearErrors
    ${GetOptions} "$9" "/REPAIR=" $0
    ${IfNot} ${Errors}
      StrCpy $R9 "1"
    ${EndIf}
  ${EndIf}
FunctionEnd

Function DetectPreviousInstall
  StrCpy $IsUpgrade "0"
  ReadRegStr $PrevInstallDir HKLM "Software\FrogPlayer" "InstallDir"
  ReadRegStr $PrevVersion HKLM "Software\FrogPlayer" "Version"
  ${If} $PrevInstallDir != ""
    StrCpy $PrevUninstaller "$PrevInstallDir\uninstall.exe"
    IfFileExists "$PrevUninstaller" 0 no_prev_uninstaller
      StrCpy $IsUpgrade "1"
      StrCpy $INSTDIR $PrevInstallDir
    no_prev_uninstaller:
  ${EndIf}
FunctionEnd

Function RunRepairOnly
  SetRegView 64
  SetShellVarContext current

  CreateDirectory "$SMPROGRAMS\${PRODUCT_NAME}"
  CreateShortCut "$SMPROGRAMS\${PRODUCT_NAME}\${PRODUCT_NAME}.lnk" "$INSTDIR\${PRODUCT_EXE}" "" "$INSTDIR\${PRODUCT_EXE}" 0
  CreateShortCut "$SMPROGRAMS\${PRODUCT_NAME}\User Guide & Shortcuts.lnk" "$INSTDIR\USER_GUIDE.md"
  CreateShortCut "$SMPROGRAMS\${PRODUCT_NAME}\Uninstall ${PRODUCT_NAME}.lnk" "$INSTDIR\uninstall.exe" "" "$INSTDIR\uninstall.exe" 0
  CreateShortCut "$DESKTOP\${PRODUCT_NAME}.lnk" "$INSTDIR\${PRODUCT_EXE}" "" "$INSTDIR\${PRODUCT_EXE}" 0

  WriteRegStr HKCR "Directory\shell\FrogPlayer" "" "Play with Frog Player"
  WriteRegStr HKCR "Directory\shell\FrogPlayer" "Icon" "$INSTDIR\${PRODUCT_EXE},0"
  WriteRegStr HKCR "Directory\shell\FrogPlayer\command" "" '"$INSTDIR\${PRODUCT_EXE}" "%1"'

  WriteRegStr HKCR "SystemFileAssociations\video\shell\FrogPlayer" "" "Play with Frog Player"
  WriteRegStr HKCR "SystemFileAssociations\video\shell\FrogPlayer" "Icon" "$INSTDIR\${PRODUCT_EXE},0"
  WriteRegStr HKCR "SystemFileAssociations\video\shell\FrogPlayer\command" "" '"$INSTDIR\${PRODUCT_EXE}" "%1"'

  WriteRegStr HKCR "SystemFileAssociations\audio\shell\FrogPlayer" "" "Play with Frog Player"
  WriteRegStr HKCR "SystemFileAssociations\audio\shell\FrogPlayer" "Icon" "$INSTDIR\${PRODUCT_EXE},0"
  WriteRegStr HKCR "SystemFileAssociations\audio\shell\FrogPlayer\command" "" '"$INSTDIR\${PRODUCT_EXE}" "%1"'

  WriteRegStr HKCR "FrogPlayer.MediaFile" "" "Frog Player Media File"
  WriteRegStr HKCR "FrogPlayer.MediaFile\DefaultIcon" "" "$INSTDIR\${PRODUCT_EXE},0"
  WriteRegStr HKCR "FrogPlayer.MediaFile\shell\open\command" "" '"$INSTDIR\${PRODUCT_EXE}" "%1"'

  !insertmacro RegisterExt ".mp4"
  !insertmacro RegisterExt ".mkv"
  !insertmacro RegisterExt ".webm"
  !insertmacro RegisterExt ".avi"
  !insertmacro RegisterExt ".mov"
  !insertmacro RegisterExt ".mp3"
  !insertmacro RegisterExt ".flac"
  !insertmacro RegisterExt ".wav"
  !insertmacro RegisterExt ".m4a"
  !insertmacro RegisterExt ".ogg"

  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
  ${IfNot} ${Silent}
    MessageBox MB_ICONINFORMATION|MB_OK "$(MSG_REPAIR_DONE)"
  ${EndIf}
FunctionEnd

; ---------------------------------------------------------------------------
; Wizard Page Sequence
; ---------------------------------------------------------------------------
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "..\docs\INSTALLER-LICENSE.txt"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
Page custom ProfilePageCreate ProfilePageLeave
!insertmacro MUI_PAGE_INSTFILES

!define MUI_FINISHPAGE_TITLE "Completing ${PRODUCT_NAME} Setup"
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "$(MSG_LAUNCH_APP)"
!define MUI_FINISHPAGE_RUN_FUNCTION LaunchFrogPlayerNonElevated
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\USER_GUIDE.md"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "$(MSG_OPEN_USER_GUIDE)"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_LINK "$(MSG_VIEW_COMPAT)"
!define MUI_FINISHPAGE_LINK_LOCATION "$INSTDIR\COMPATIBILITY.md"

Function LaunchFrogPlayerNonElevated
  Exec '"$WINDIR\explorer.exe" "$INSTDIR\${PRODUCT_EXE}"'
FunctionEnd
!insertmacro MUI_PAGE_FINISH

; Uninstaller Pages
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

; Languages - must come after all pages and before .onInit (MUI_LANGDLL_DISPLAY)
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "Hindi"

Function .onInit
  Call CheckSingleInstance

  ; Initialize defaults before CLI overrides
  StrCpy $R9 "0"
  StrCpy $ValHwDecode "Auto (D3D11VA)"
  StrCpy $ValAudioOut "Auto"
  StrCpy $ValTheme "FrogCobalt"
  StrCpy $ValNormalizer ${BST_UNCHECKED}
  StrCpy $ValSeekThumbs ${BST_CHECKED}
  StrCpy $ValAutoUpdate ${BST_CHECKED}

  Call ParseCommandLineOverrides

  ${IfNot} ${Silent}
    ${If} $R9 != "1"
      !insertmacro MUI_LANGDLL_DISPLAY
    ${EndIf}
  ${EndIf}

  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP|MB_OK "$(MSG_REQUIRES_X64)"
    Abort
  ${EndIf}

  ${IfNot} ${AtLeastWin10}
    ${IfNot} ${Silent}
      MessageBox MB_ICONEXCLAMATION|MB_YESNO "$(MSG_OLD_WINDOWS)" IDYES win_ok
      Abort
    ${EndIf}
    win_ok:
  ${EndIf}

  SetRegView 64
  SetShellVarContext current

  Call EnsureAppClosed
  Call DetectPreviousInstall

  ${If} $R9 == "1"
    ${If} $IsUpgrade != "1"
      ${IfNot} ${Silent}
        MessageBox MB_ICONSTOP|MB_OK "$(MSG_REPAIR_NO_INSTALL)"
      ${EndIf}
      Quit
    ${EndIf}
    Call RunRepairOnly
    Quit
  ${EndIf}

  ${If} $IsUpgrade == "1"
    ${IfNot} ${Silent}
      MessageBox MB_ICONINFORMATION|MB_YESNO "$(MSG_UPGRADE_FOUND)" IDYES do_upgrade
      ExecWait '"$PrevUninstaller" /S _?=$PrevInstallDir'
      Goto after_upgrade_choice
      do_upgrade:
      after_upgrade_choice:
    ${EndIf}
  ${EndIf}

  IfFileExists "$LOCALAPPDATA\FrogPlayer\settings.json" 0 fresh_cfg
    StrCpy $ExistingSettingsFound "1"
    ${If} $HasCliProfileOverride == "1"
      StrCpy $ValApplySettings ${BST_CHECKED}
    ${Else}
      StrCpy $ValApplySettings ${BST_UNCHECKED}
    ${EndIf}
    Goto done_init
  fresh_cfg:
    StrCpy $ExistingSettingsFound "0"
    StrCpy $ValApplySettings ${BST_CHECKED}
  done_init:
FunctionEnd

Function un.onInit
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}
  SetShellVarContext current
  Call un.EnsureAppClosed
FunctionEnd

; ---------------------------------------------------------------------------
; Translated Strings
; ---------------------------------------------------------------------------
LangString MSG_ALREADY_RUNNING ${LANG_ENGLISH} "${PRODUCT_NAME} Setup is already running in another window."
LangString MSG_ALREADY_RUNNING ${LANG_HINDI} "${PRODUCT_NAME} Setup pehle se kisi doosri window mein chal raha hai."

LangString MSG_APP_RUNNING ${LANG_ENGLISH} "${PRODUCT_NAME} is currently running.$\r$\n$\r$\nClose ${PRODUCT_NAME} automatically so setup can safely update all files?"
LangString MSG_APP_RUNNING ${LANG_HINDI} "${PRODUCT_NAME} abhi chal raha hai.$\r$\n$\r$\nKya setup ise band karke saari files surakshit roop se update kar sakta hai?"

LangString MSG_APP_RUNNING_UN ${LANG_ENGLISH} "${PRODUCT_NAME} is currently running.$\r$\n$\r$\nClose ${PRODUCT_NAME} before uninstalling?"
LangString MSG_APP_RUNNING_UN ${LANG_HINDI} "${PRODUCT_NAME} abhi chal raha hai.$\r$\n$\r$\nUninstall karne se pehle ise band karein?"

LangString MSG_REQUIRES_X64 ${LANG_ENGLISH} "${PRODUCT_NAME} Setup requires 64-bit Windows (x64)."
LangString MSG_REQUIRES_X64 ${LANG_HINDI} "${PRODUCT_NAME} Setup ke liye 64-bit Windows (x64) zaroori hai."

LangString MSG_OLD_WINDOWS ${LANG_ENGLISH} "${PRODUCT_NAME} is built for Windows 10 or Windows 11 (x64). Hardware D3D11VA and Mica features may be unavailable on older versions.$\r$\n$\r$\nContinue anyway?"
LangString MSG_OLD_WINDOWS ${LANG_HINDI} "${PRODUCT_NAME} Windows 10 ya Windows 11 (x64) ke liye bana hai. Purane versions par D3D11VA aur Mica features available nahi ho sakte.$\r$\n$\r$\nPhir bhi aage badhein?"

LangString MSG_LOW_DISK_SPACE ${LANG_ENGLISH} "Not enough free disk space (${MIN_FREE_SPACE_MB} MB required) to install ${PRODUCT_NAME}. Please free up space on the selected drive and try again."
LangString MSG_LOW_DISK_SPACE ${LANG_HINDI} "${PRODUCT_NAME} install karne ke liye paryapt disk space (${MIN_FREE_SPACE_MB} MB zaroori) nahi hai. Kripya drive par jagah banayein aur dobara chalayein."

LangString MSG_UPGRADE_FOUND ${LANG_ENGLISH} "An existing installation of ${PRODUCT_NAME} ($PrevVersion) was found at:$\r$\n$PrevInstallDir$\r$\n$\r$\nDo you want to upgrade in place (keep your library and settings)?$\r$\n$\r$\nChoose No to remove the old version first and do a clean install."
LangString MSG_UPGRADE_FOUND ${LANG_HINDI} "${PRODUCT_NAME} ($PrevVersion) pehle se install hai:$\r$\n$PrevInstallDir$\r$\n$\r$\nKya aap isi jagah upgrade karna chahte hain (library aur settings surakshit rahengi)?$\r$\n$\r$\nNo chunein taaki purana version hataakar clean install ho."

LangString MSG_REPAIR_DONE ${LANG_ENGLISH} "${PRODUCT_NAME} shortcuts, context menus, and file associations have been repaired."
LangString MSG_REPAIR_DONE ${LANG_HINDI} "${PRODUCT_NAME} ke shortcuts, context menus, aur file associations repair ho gaye hain."

LangString MSG_REPAIR_NO_INSTALL ${LANG_ENGLISH} "No existing ${PRODUCT_NAME} installation was found to repair. Run Setup without /REPAIR to install."
LangString MSG_REPAIR_NO_INSTALL ${LANG_HINDI} "Repair karne ke liye ${PRODUCT_NAME} ka koi existing install nahi mila. Install karne ke liye Setup bina /REPAIR ke chalayein."

LangString MSG_LAUNCH_APP ${LANG_ENGLISH} "Launch ${PRODUCT_NAME}"
LangString MSG_LAUNCH_APP ${LANG_HINDI} "${PRODUCT_NAME} shuru karein"

LangString MSG_OPEN_USER_GUIDE ${LANG_ENGLISH} "Open User Guide & Keyboard Shortcuts"
LangString MSG_OPEN_USER_GUIDE ${LANG_HINDI} "User Guide aur Keyboard Shortcuts kholein"

LangString MSG_VIEW_COMPAT ${LANG_ENGLISH} "View Supported Codecs & Compatibility Matrix"
LangString MSG_VIEW_COMPAT ${LANG_HINDI} "Supported Codecs aur Compatibility dekhein"

LangString MSG_SET_DEFAULT_PLAYER ${LANG_ENGLISH} "Installation complete! Would you like to open Windows Default Apps settings now to set ${PRODUCT_NAME} as your default media player?"
LangString MSG_SET_DEFAULT_PLAYER ${LANG_HINDI} "Installation poori ho gayi! Kya aap abhi Windows Default Apps settings kholkar ${PRODUCT_NAME} ko default media player banana chahenge?"

; ---------------------------------------------------------------------------
; Custom Setup Configuration Page
; ---------------------------------------------------------------------------
Function ProfilePageCreate
  !insertmacro MUI_HEADER_TEXT "Playback Profile and Theme" "Configure GPU hardware acceleration, audio backend, and visual theme."

  nsDialogs::Create 1018
  Pop $DialogProfile
  ${If} $DialogProfile == error
    Abort
  ${EndIf}

  ${NSD_CreateLabel} 0 0 58% 11u "Hardware Video Decoder (LAV / LibVLC):"
  Pop $0
  ${NSD_CreateDropList} 0 12u 58% 12u ""
  Pop $CtlHwDecode
  ${NSD_CB_AddString} $CtlHwDecode "Auto (D3D11VA)"
  ${NSD_CB_AddString} $CtlHwDecode "DXVA2 (Legacy GPU)"
  ${NSD_CB_AddString} $CtlHwDecode "Direct3D11 Zero-Copy"
  ${NSD_CB_AddString} $CtlHwDecode "Software (FFmpeg CPU)"
  ${NSD_CB_SelectString} $CtlHwDecode $ValHwDecode

  ${NSD_CreateLabel} 0 30u 58% 11u "Audio Output Backend:"
  Pop $0
  ${NSD_CreateDropList} 0 42u 58% 12u ""
  Pop $CtlAudioOut
  ${NSD_CB_AddString} $CtlAudioOut "Auto"
  ${NSD_CB_AddString} $CtlAudioOut "MMDevice (WASAPI)"
  ${NSD_CB_AddString} $CtlAudioOut "DirectSound"
  ${NSD_CB_AddString} $CtlAudioOut "WaveOut"
  ${NSD_CB_SelectString} $CtlAudioOut $ValAudioOut

  ${NSD_CreateLabel} 62% 0 38% 11u "Color Theme:"
  Pop $0
  ${NSD_CreateDropList} 62% 12u 38% 12u ""
  Pop $CtlTheme
  ${NSD_CB_AddString} $CtlTheme "FrogCobalt"
  ${NSD_CB_AddString} $CtlTheme "FrogDark"
  ${NSD_CB_AddString} $CtlTheme "FrogEmerald"
  ${NSD_CB_AddString} $CtlTheme "FrogLight"
  ${NSD_CB_SelectString} $CtlTheme $ValTheme

  ${NSD_CreateCheckBox} 0 62u 100% 12u "Enable Dynamic Range Volume Normalizer (Night Mode)"
  Pop $CtlNormalizer
  ${NSD_SetState} $CtlNormalizer $ValNormalizer

  ${NSD_CreateCheckBox} 0 76u 100% 12u "Enable Seekbar Hover Thumbnail Previews (FFmpeg)"
  Pop $CtlSeekThumbs
  ${NSD_SetState} $CtlSeekThumbs $ValSeekThumbs

  ${NSD_CreateCheckBox} 0 90u 100% 12u "Check for ${PRODUCT_NAME} updates automatically on launch"
  Pop $CtlAutoUpdate
  ${NSD_SetState} $CtlAutoUpdate $ValAutoUpdate

  ${If} $ExistingSettingsFound == "1"
    ${NSD_CreateCheckBox} 0 104u 100% 12u "Overwrite existing settings.json (automatic backup saved)"
    Pop $CtlApplySettings
  ${Else}
    ${NSD_CreateCheckBox} 0 104u 100% 12u "Save default settings.json to %LOCALAPPDATA%\FrogPlayer"
    Pop $CtlApplySettings
  ${EndIf}
  ${NSD_SetState} $CtlApplySettings $ValApplySettings

  ${NSD_CreateLabel} 0 122u 100% 12u "Includes .NET 8 x64 runtime, LibVLC 3.0.24 codecs, and SQLite engine."
  Pop $CtlDetectInfo

  nsDialogs::Show
FunctionEnd

Function ProfilePageLeave
  ${NSD_GetText} $CtlHwDecode $ValHwDecode
  ${NSD_GetText} $CtlAudioOut $ValAudioOut
  ${NSD_GetText} $CtlTheme $ValTheme
  ${NSD_GetState} $CtlNormalizer $ValNormalizer
  ${NSD_GetState} $CtlSeekThumbs $ValSeekThumbs
  ${NSD_GetState} $CtlAutoUpdate $ValAutoUpdate
  ${NSD_GetState} $CtlApplySettings $ValApplySettings
FunctionEnd

Function BackupUserDataOnUpgrade
  ${If} $IsUpgrade == "1"
    IfFileExists "$LOCALAPPDATA\FrogPlayer\library.db" 0 skip_db_bak
      CopyFiles /SILENT "$LOCALAPPDATA\FrogPlayer\library.db" "$LOCALAPPDATA\FrogPlayer\library.backup-${PRODUCT_VERSION}.db"
    skip_db_bak:
  ${EndIf}
  IfFileExists "$LOCALAPPDATA\FrogPlayer\settings.json" 0 no_backup_needed
    CopyFiles /SILENT "$LOCALAPPDATA\FrogPlayer\settings.json" "$LOCALAPPDATA\FrogPlayer\settings.backup-${PRODUCT_VERSION}.json"
  no_backup_needed:
FunctionEnd

Function WriteInitialSettingsIfSelected
  CreateDirectory "$LOCALAPPDATA\FrogPlayer"
  CreateDirectory "$LOCALAPPDATA\FrogPlayer\CrashLogs"

  ${If} $ValApplySettings != ${BST_CHECKED}
    ${If} $IsUpgrade == "1"
      Call BackupUserDataOnUpgrade
    ${EndIf}
    Return
  ${EndIf}

  Call BackupUserDataOnUpgrade

  StrCpy $0 "true"
  ${If} $ValHwDecode == "Software (FFmpeg CPU)"
    StrCpy $0 "false"
  ${EndIf}

  StrCpy $1 "false"
  ${If} $ValNormalizer == ${BST_CHECKED}
    StrCpy $1 "true"
  ${EndIf}

  StrCpy $2 "true"
  ${If} $ValSeekThumbs != ${BST_CHECKED}
    StrCpy $2 "false"
  ${EndIf}

  StrCpy $4 "true"
  ${If} $ValAutoUpdate != ${BST_CHECKED}
    StrCpy $4 "false"
  ${EndIf}

  FileOpen $3 "$LOCALAPPDATA\FrogPlayer\settings.json" w
  IfErrors skip_cfg
  FileWrite $3 '{$\r$\n'
  FileWrite $3 '  "SchemaVersion": 1,$\r$\n'
  FileWrite $3 '  "Theme": "$ValTheme",$\r$\n'
  FileWrite $3 '  "EnableHardwareDecoding": $0,$\r$\n'
  FileWrite $3 '  "HardwareDecoderProfile": "$ValHwDecode",$\r$\n'
  FileWrite $3 '  "AudioOutputEngine": "$ValAudioOut",$\r$\n'
  FileWrite $3 '  "EnableDynamicRangeNormalizer": $1,$\r$\n'
  FileWrite $3 '  "ShowSeekbarThumbnails": $2,$\r$\n'
  FileWrite $3 '  "CheckForUpdatesOnLaunch": $4$\r$\n'
  FileWrite $3 '}$\r$\n'
  FileClose $3
  skip_cfg:
FunctionEnd

; ---------------------------------------------------------------------------
; Install Sections
; ---------------------------------------------------------------------------
Section "Frog Player Core (Required)" SecCore
  SectionIn 1 2 3 RO
  SetRegView 64
  SetShellVarContext current

  Call CheckDiskSpace

  DetailPrint "Installing ${PRODUCT_NAME} core binaries and native LibVLC codecs..."
  SetOutPath "$INSTDIR"
  File /r "${PUBLISH_DIR}\*.*"

  Call WriteInitialSettingsIfSelected

  WriteRegStr HKLM "Software\FrogPlayer" "InstallDir" "$INSTDIR"
  WriteRegStr HKLM "Software\FrogPlayer" "Version" "${PRODUCT_VERSION}"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\App Paths\${PRODUCT_EXE}" "" "$INSTDIR\${PRODUCT_EXE}"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\App Paths\${PRODUCT_EXE}" "Path" "$INSTDIR"

  WriteUninstaller "$INSTDIR\uninstall.exe"

  ; Measure actual installed footprint in KB for Windows Installed Apps
  ${GetSize} "$INSTDIR" "/S=0K" $InstallSizeKB $0 $1

  ; Windows Add/Remove Programs Registration
  WriteRegStr HKLM "${UNINSTALL_KEY}" "DisplayName" "${PRODUCT_NAME}"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKLM "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
  WriteRegStr HKLM "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\${PRODUCT_EXE},0"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "Publisher" "${PRODUCT_PUBLISHER}"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "DisplayVersion" "${PRODUCT_VERSION}"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "Comments" "Frog Player 64-bit Windows Media Player (LibVLC + FFmpeg)"
  WriteRegDWORD HKLM "${UNINSTALL_KEY}" "EstimatedSize" $InstallSizeKB
  WriteRegDWORD HKLM "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTALL_KEY}" "NoRepair" 1

  ; Windows Default Apps / Capabilities Registration
  WriteRegStr HKLM "${CLIENT_MEDIA_KEY}" "" "${PRODUCT_NAME}"
  WriteRegStr HKLM "${CLIENT_MEDIA_KEY}\Capabilities" "ApplicationName" "${PRODUCT_NAME}"
  WriteRegStr HKLM "${CLIENT_MEDIA_KEY}\Capabilities" "ApplicationDescription" "High-performance 64-bit media player with hardware decoding, equalizer, subtitles, and streaming."
  WriteRegStr HKLM "${CLIENT_MEDIA_KEY}\DefaultIcon" "" "$INSTDIR\${PRODUCT_EXE},0"
  WriteRegStr HKLM "${CLIENT_MEDIA_KEY}\shell\open\command" "" '"$INSTDIR\${PRODUCT_EXE}" "%1"'
  WriteRegStr HKLM "Software\RegisteredApplications" "${PRODUCT_NAME}" "${CLIENT_MEDIA_KEY}\Capabilities"

  WriteRegStr HKCR "FrogPlayer.MediaFile" "" "Frog Player Media File"
  WriteRegStr HKCR "FrogPlayer.MediaFile\DefaultIcon" "" "$INSTDIR\${PRODUCT_EXE},0"
  WriteRegStr HKCR "FrogPlayer.MediaFile\shell\open\command" "" '"$INSTDIR\${PRODUCT_EXE}" "%1"'
SectionEnd

SectionGroup /e "Desktop & Explorer" SecGroupShell
  Section "Start Menu Shortcuts" SecStartMenu
    SectionIn 1 2
    DetailPrint "Creating Start Menu shortcuts..."
    CreateDirectory "$SMPROGRAMS\${PRODUCT_NAME}"
    CreateShortCut "$SMPROGRAMS\${PRODUCT_NAME}\${PRODUCT_NAME}.lnk" "$INSTDIR\${PRODUCT_EXE}" "" "$INSTDIR\${PRODUCT_EXE}" 0
    CreateShortCut "$SMPROGRAMS\${PRODUCT_NAME}\User Guide & Shortcuts.lnk" "$INSTDIR\USER_GUIDE.md"
    CreateShortCut "$SMPROGRAMS\${PRODUCT_NAME}\Uninstall ${PRODUCT_NAME}.lnk" "$INSTDIR\uninstall.exe" "" "$INSTDIR\uninstall.exe" 0
  SectionEnd

  Section "Desktop Shortcut" SecDesktop
    SectionIn 1 2
    DetailPrint "Creating Desktop shortcut..."
    CreateShortCut "$DESKTOP\${PRODUCT_NAME}.lnk" "$INSTDIR\${PRODUCT_EXE}" "" "$INSTDIR\${PRODUCT_EXE}" 0
  SectionEnd

  Section "Explorer Context Menu" SecContextMenu
    SectionIn 1
    DetailPrint "Registering Windows Explorer context menus..."
    WriteRegStr HKCR "Directory\shell\FrogPlayer" "" "Play with Frog Player"
    WriteRegStr HKCR "Directory\shell\FrogPlayer" "Icon" "$INSTDIR\${PRODUCT_EXE},0"
    WriteRegStr HKCR "Directory\shell\FrogPlayer\command" "" '"$INSTDIR\${PRODUCT_EXE}" "%1"'

    WriteRegStr HKCR "SystemFileAssociations\video\shell\FrogPlayer" "" "Play with Frog Player"
    WriteRegStr HKCR "SystemFileAssociations\video\shell\FrogPlayer" "Icon" "$INSTDIR\${PRODUCT_EXE},0"
    WriteRegStr HKCR "SystemFileAssociations\video\shell\FrogPlayer\command" "" '"$INSTDIR\${PRODUCT_EXE}" "%1"'

    WriteRegStr HKCR "SystemFileAssociations\audio\shell\FrogPlayer" "" "Play with Frog Player"
    WriteRegStr HKCR "SystemFileAssociations\audio\shell\FrogPlayer" "Icon" "$INSTDIR\${PRODUCT_EXE},0"
    WriteRegStr HKCR "SystemFileAssociations\audio\shell\FrogPlayer\command" "" '"$INSTDIR\${PRODUCT_EXE}" "%1"'
  SectionEnd
SectionGroupEnd

SectionGroup /e "Media File Associations" SecGroupAssoc
  Section "Video (.mp4, .mkv, .webm, .avi...)" SecAssocVideo
    SectionIn 1 2
    DetailPrint "Registering video formats..."
    !insertmacro RegisterExt ".mp4"
    !insertmacro RegisterExt ".mkv"
    !insertmacro RegisterExt ".webm"
    !insertmacro RegisterExt ".avi"
    !insertmacro RegisterExt ".mov"
    !insertmacro RegisterExt ".wmv"
    !insertmacro RegisterExt ".flv"
    !insertmacro RegisterExt ".m4v"
    !insertmacro RegisterExt ".ts"
    !insertmacro RegisterExt ".m2ts"
    !insertmacro RegisterExt ".mts"
    !insertmacro RegisterExt ".mpg"
    !insertmacro RegisterExt ".mpeg"
    !insertmacro RegisterExt ".vob"
    !insertmacro RegisterExt ".3gp"
    !insertmacro RegisterExt ".ogv"
    !insertmacro RegisterExt ".asf"
    System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
  SectionEnd

  Section "Audio (.mp3, .flac, .wav, .aac...)" SecAssocAudio
    SectionIn 1 2
    DetailPrint "Registering audio formats..."
    !insertmacro RegisterExt ".mp3"
    !insertmacro RegisterExt ".flac"
    !insertmacro RegisterExt ".wav"
    !insertmacro RegisterExt ".aac"
    !insertmacro RegisterExt ".m4a"
    !insertmacro RegisterExt ".m4b"
    !insertmacro RegisterExt ".ogg"
    !insertmacro RegisterExt ".opus"
    !insertmacro RegisterExt ".wma"
    !insertmacro RegisterExt ".alac"
    !insertmacro RegisterExt ".aiff"
    !insertmacro RegisterExt ".aif"
    !insertmacro RegisterExt ".mka"
    System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
  SectionEnd

  Section "Playlists (M3U, M3U8, PLS, XSPF)" SecAssocPlaylist
    SectionIn 1
    DetailPrint "Registering playlist formats..."
    !insertmacro RegisterExt ".m3u"
    !insertmacro RegisterExt ".m3u8"
    !insertmacro RegisterExt ".pls"
    !insertmacro RegisterExt ".xspf"
    System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
  SectionEnd
SectionGroupEnd

Function .onInstSuccess
  FileOpen $0 "$TEMP\FrogPlayerInstall.log" w
  IfErrors skip_log
  FileWrite $0 "Frog Player ${PRODUCT_VERSION} installed to: $INSTDIR$\r$\n"
  FileWrite $0 "Theme=$ValTheme | HWDecode=$ValHwDecode | Audio=$ValAudioOut | Normalizer=$ValNormalizer$\r$\n"
  FileClose $0
  skip_log:

  ${IfNot} ${Silent}
    MessageBox MB_ICONQUESTION|MB_YESNO "$(MSG_SET_DEFAULT_PLAYER)" IDNO skip_default_apps
      ExecShell "" "ms-settings:defaultapps"
    skip_default_apps:
  ${EndIf}
FunctionEnd

; Component Descriptions
LangString DESC_SecCore ${LANG_ENGLISH} "Core Frog Player executable, self-contained .NET 8 runtime, LibVLC 3.0.24 codecs, and third-party license notices."
LangString DESC_SecCore ${LANG_HINDI} "Core Frog Player executable, self-contained .NET 8 runtime, LibVLC 3.0.24 codecs, aur third-party license notices."
LangString DESC_SecGroupShell ${LANG_ENGLISH} "Desktop icons, Start Menu folder, and Windows Explorer right-click integration."
LangString DESC_SecGroupShell ${LANG_HINDI} "Desktop icons, Start Menu folder, aur Windows Explorer right-click integration."
LangString DESC_SecStartMenu ${LANG_ENGLISH} "Create Start Menu shortcuts for Frog Player, User Guide, and Uninstaller."
LangString DESC_SecStartMenu ${LANG_HINDI} "Frog Player, User Guide, aur Uninstaller ke liye Start Menu shortcuts banayein."
LangString DESC_SecDesktop ${LANG_ENGLISH} "Create a Frog Player shortcut on the Windows Desktop."
LangString DESC_SecDesktop ${LANG_HINDI} "Windows Desktop par Frog Player ka shortcut banayein."
LangString DESC_SecContextMenu ${LANG_ENGLISH} "Add 'Play with Frog Player' to Windows Explorer right-click menus for folders, videos, and audio files."
LangString DESC_SecContextMenu ${LANG_HINDI} "Folders, videos aur audio files ke right-click menu mein 'Play with Frog Player' add karein."
LangString DESC_SecGroupAssoc ${LANG_ENGLISH} "Register media and playlist extensions with Windows 'Open with' and Default Apps."
LangString DESC_SecGroupAssoc ${LANG_HINDI} "Media aur playlist extensions ko Windows 'Open with' aur Default Apps ke saath register karein."
LangString DESC_SecAssocVideo ${LANG_ENGLISH} "Register common video formats (.mp4, .mkv, .webm, .avi, .mov, .ts, .m2ts, .wmv, .flv, etc.)."
LangString DESC_SecAssocVideo ${LANG_HINDI} "Common video formats register karein (.mp4, .mkv, .webm, .avi, .mov, .ts, .m2ts, .wmv, .flv, etc.)."
LangString DESC_SecAssocAudio ${LANG_ENGLISH} "Register audio formats (.mp3, .flac, .wav, .aac, .m4a, .ogg, .opus, .alac, .aiff, etc.)."
LangString DESC_SecAssocAudio ${LANG_HINDI} "Audio formats register karein (.mp3, .flac, .wav, .aac, .m4a, .ogg, .opus, .alac, .aiff, etc.)."
LangString DESC_SecAssocPlaylist ${LANG_ENGLISH} "Register playlist formats (.m3u, .m3u8, .pls, .xspf)."
LangString DESC_SecAssocPlaylist ${LANG_HINDI} "Playlist formats register karein (.m3u, .m3u8, .pls, .xspf)."

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecCore} $(DESC_SecCore)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecGroupShell} $(DESC_SecGroupShell)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecStartMenu} $(DESC_SecStartMenu)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} $(DESC_SecDesktop)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecContextMenu} $(DESC_SecContextMenu)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecGroupAssoc} $(DESC_SecGroupAssoc)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecAssocVideo} $(DESC_SecAssocVideo)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecAssocAudio} $(DESC_SecAssocAudio)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecAssocPlaylist} $(DESC_SecAssocPlaylist)
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "-Automatic Update Restart"
  ${If} ${Silent}
    ${If} $R8 == "1"
      Exec '"$WINDIR\explorer.exe" "$INSTDIR\${PRODUCT_EXE}"'
    ${EndIf}
  ${EndIf}
SectionEnd

; ---------------------------------------------------------------------------
; Uninstaller
; ---------------------------------------------------------------------------
Section "Uninstall"
  SetRegView 64
  SetShellVarContext current

  Delete "$DESKTOP\${PRODUCT_NAME}.lnk"
  RMDir /r "$SMPROGRAMS\${PRODUCT_NAME}"

  DeleteRegKey HKLM "${UNINSTALL_KEY}"
  DeleteRegKey HKLM "Software\FrogPlayer"
  DeleteRegKey HKCU "Software\FrogPlayer"
  DeleteRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\App Paths\${PRODUCT_EXE}"
  DeleteRegKey HKLM "${CLIENT_MEDIA_KEY}"
  DeleteRegValue HKLM "Software\RegisteredApplications" "${PRODUCT_NAME}"

  DeleteRegKey HKCR "Directory\shell\FrogPlayer"
  DeleteRegKey HKCR "SystemFileAssociations\video\shell\FrogPlayer"
  DeleteRegKey HKCR "SystemFileAssociations\audio\shell\FrogPlayer"
  DeleteRegKey HKCR "FrogPlayer.MediaFile"

  RMDir /r "$INSTDIR"

  ${IfNot} ${Silent}
    IfFileExists "$LOCALAPPDATA\FrogPlayer\*.*" 0 done_un
      MessageBox MB_ICONQUESTION|MB_YESNO "Do you also want to remove your personal ${PRODUCT_NAME} settings, media library database, and watch history?" IDNO done_un
      RMDir /r "$LOCALAPPDATA\FrogPlayer"
  ${EndIf}
  done_un:

  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd
