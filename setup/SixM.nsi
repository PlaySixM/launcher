Unicode true
ManifestSupportedOS all
RequestExecutionLevel user
!include MUI2.nsh
!include LogicLib.nsh
!include x64.nsh
!include WinVer.nsh
!include FileFunc.nsh
!include build.nsh
Name "${PRODUCT}"
OutFile "SixM Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\${PRODUCT}"
InstallDirRegKey HKCU "${KEY}" "InstallLocation"
SetCompressor zlib
BrandingText "SixM"
VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1033 "ProductName" "SixM Launcher"
VIAddVersionKey /LANG=1033 "FileDescription" "SixM Setup"
VIAddVersionKey /LANG=1033 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "CompanyName" "SixM"
VIAddVersionKey /LANG=1033 "Comments" "${RELEASE_AUDIENCE}"
VIAddVersionKey /LANG=1033 "LegalCopyright" "SixM contributors"
!define MUI_ICON "sixm.ico"
!define MUI_UNICON "sixm.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\SixM.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Open SixM Launcher"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ${IfNot} ${IsNativeAMD64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "SixM requires Windows 10 or Windows 11 on an x64 PC." /SD IDOK
    SetErrorLevel 2
    Abort
  ${EndIf}
  SetRegView 64
  ReadRegStr $0 HKCU "${KEY}" "InstallLocation"
  StrCmp $0 "" +2
  StrCpy $INSTDIR $0
FunctionEnd

Function WebViewReady
  SetRegView 32
  ReadRegStr $0 HKLM "Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
  StrCmp $0 "" usercheck
  StrCmp $0 "0.0.0.0" usercheck done
  usercheck:
  ReadRegStr $0 HKCU "Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
  StrCmp $0 "0.0.0.0" 0 done
  StrCpy $0 ""
  done:
  SetRegView 64
FunctionEnd

Section
  SetShellVarContext current
  SetRegView 64
  ReadRegStr $0 HKCU "${KEY}" "InstallLocation"
  StrCmp $0 "" directory_ok
  StrCmp $0 $INSTDIR directory_ok
  MessageBox MB_OK|MB_ICONSTOP "An existing installation was found in $0. Upgrade it there or uninstall it first." /SD IDOK
  SetErrorLevel 3
  Abort
  directory_ok:
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File "SixM.exe"
  Call WebViewReady
  StrCmp $0 "" 0 deps_done
  DetailPrint "Installing the Microsoft Edge WebView2 Runtime for this user..."
  File "MicrosoftEdgeWebview2Setup.exe"
  ExecWait '"$PLUGINSDIR\MicrosoftEdgeWebview2Setup.exe" /silent /install' $1
  Call WebViewReady
  StrCmp $0 "" 0 deps_done
  MessageBox MB_OK|MB_ICONSTOP "WebView2 could not be installed. Check your internet connection and run SixM Setup again." /SD IDOK
  SetErrorLevel 4
  Abort
  deps_done:
  DetailPrint "Verifying and installing SixM ${VERSION}..."
  SetCompress off
  File "package.zip"
  SetCompress auto
  StrCpy $1 1
  ClearErrors
  ExecWait '"$PLUGINSDIR\SixM.exe" install "$INSTDIR" "$PLUGINSDIR\package.zip" "${PAYLOAD_HASH}" "${VERSION}"' $1
  IfErrors failed
  StrCmp $1 0 register failed
  failed:
  MessageBox MB_OK|MB_ICONSTOP "SixM could not finish installation. Check %TEMP%\SixM-setup.log for the reason." /SD IDOK
  SetErrorLevel 5
  Abort
  register:
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall SixM.exe"
  CreateDirectory "$SMPROGRAMS\${PRODUCT}"
  CreateShortCut "$SMPROGRAMS\${PRODUCT}\${PRODUCT}.lnk" "$INSTDIR\SixM.exe"
  CreateShortCut "$SMPROGRAMS\${PRODUCT}\Roll back SixM.lnk" "$INSTDIR\SixM.exe" "--rollback-ui"
  CreateShortCut "$DESKTOP\${PRODUCT}.lnk" "$INSTDIR\SixM.exe"
  WriteRegStr HKCU "${KEY}" "DisplayName" "${PRODUCT}"
  WriteRegStr HKCU "${KEY}" "Publisher" "SixM"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\SixM.exe"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall SixM.exe"'
  WriteRegStr HKCU "${KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall SixM.exe" /S'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  ; Preserve third-party or user-replaced handlers, including machine-wide registrations.
  System::Call 'advapi32::RegOpenKeyExW(p 0x80000000, w "${SCHEME}", i 0, i 0x20019, *p .r2) i.r3'
  StrCmp $3 2 protocol_register
  StrCmp $3 0 0 protocol_done
  System::Call 'advapi32::RegCloseKey(p r2)'
  ReadRegStr $0 HKCU "Software\Classes\${SCHEME}" "SixMInstallOwner"
  StrCmp $0 $INSTDIR 0 protocol_done
  ClearErrors
  ReadRegStr $0 HKCU "Software\Classes\${SCHEME}\shell\open\command" ""
  IfErrors protocol_register
  StrCmp $0 '"$INSTDIR\SixM.exe" --from-browser "%1"' 0 protocol_done
  protocol_register:
  WriteRegStr HKCU "Software\Classes\${SCHEME}" "" "URL:SixM Online"
  WriteRegStr HKCU "Software\Classes\${SCHEME}" "URL Protocol" ""
  WriteRegStr HKCU "Software\Classes\${SCHEME}" "SixMInstallOwner" "$INSTDIR"
  WriteRegStr HKCU "Software\Classes\${SCHEME}\DefaultIcon" "" '"$INSTDIR\SixM.exe",0'
  WriteRegStr HKCU "Software\Classes\${SCHEME}\shell\open\command" "" '"$INSTDIR\SixM.exe" --from-browser "%1"'
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
  protocol_done:
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  SetRegView 64
  ReadRegStr $0 HKCU "${KEY}" "InstallLocation"
  StrCmp $0 $INSTDIR 0 refused
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  ClearErrors
  CopyFiles /SILENT "$INSTDIR\SixM.exe" "$PLUGINSDIR"
  IfErrors refused
  StrCpy $1 1
  ExecWait '"$PLUGINSDIR\SixM.exe" uninstall "$INSTDIR"' $1
  IfErrors refused
  StrCmp $1 0 clean refused
  refused:
  MessageBox MB_OK|MB_ICONSTOP "Close SixM and retry uninstalling from Windows Installed Apps." /SD IDOK
  SetErrorLevel 6
  Abort
  clean:
  ReadRegStr $0 HKCU "Software\Classes\${SCHEME}" "SixMInstallOwner"
  StrCmp $0 $INSTDIR 0 protocol_kept
  ReadRegStr $0 HKCU "Software\Classes\${SCHEME}\shell\open\command" ""
  StrCmp $0 '"$INSTDIR\SixM.exe" --from-browser "%1"' 0 protocol_kept
  DeleteRegKey HKCU "Software\Classes\${SCHEME}"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
  protocol_kept:
  Delete "$SMPROGRAMS\${PRODUCT}\${PRODUCT}.lnk"
  Delete "$SMPROGRAMS\${PRODUCT}\Roll back SixM.lnk"
  RMDir "$SMPROGRAMS\${PRODUCT}"
  Delete "$DESKTOP\${PRODUCT}.lnk"
  DeleteRegKey HKCU "${KEY}"
  Delete "$INSTDIR\SixM.exe"
  Delete "$INSTDIR\Uninstall SixM.exe"
  RMDir "$INSTDIR"
SectionEnd
