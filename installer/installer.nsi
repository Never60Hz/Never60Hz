; Built by build.sh, which passes NAME, ID, VERSION (1.0), NUMBERS (1.0.0.0), REPO and STAGE and writes files.nsh (the list the uninstaller removes).
Unicode true
SetCompressor /SOLID lzma
!include MUI2.nsh
!include LogicLib.nsh
!include x64.nsh
!include FileFunc.nsh
!include nsDialogs.nsh
!include WinVer.nsh

!define EXE "${ID}.exe"
!define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${ID}"
!define PAWNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"
!define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"
!define APPROVEDKEY "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"

Name "${NAME}"
OutFile "${OUT}"
RequestExecutionLevel admin
ManifestDPIAware true
BrandingText "${NAME} ${VERSION}"
SpaceTexts none
ShowInstDetails nevershow
ShowUninstDetails nevershow

VIProductVersion "${NUMBERS}"
VIAddVersionKey "ProductName" "${NAME}"
VIAddVersionKey "FileDescription" "${NAME} installer"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "GPL-3.0-or-later"

Var Driver
Var DriverBox
Var DriverThere
Var Start
Var StartBox
Var Person
Var Note

!define MUI_ICON "${STAGE}/../app.ico"
!define MUI_UNICON "${STAGE}/../app.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "side/100.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "side/header-100.bmp"
!define MUI_CUSTOMFUNCTION_GUIINIT Pictures
!define MUI_CUSTOMFUNCTION_UNGUIINIT un.Pictures
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Welcome to ${NAME}"
!define MUI_WELCOMEPAGE_TEXT "You paid for a fast monitor. ${NAME} makes sure you're getting it.$\r$\n$\r$\nIf Windows or a game puts your monitor back to 60 Hz, you'll see it right away.$\r$\n$\r$\nAnd while it's there, you can check your CPU and GPU temps, fan speeds, RAM, internet up and down speeds, and wireless mouse and headset batteries."
!define MUI_PAGE_CUSTOMFUNCTION_SHOW WelcomeBold
!insertmacro MUI_PAGE_WELCOME
!define MUI_LICENSEPAGE_TEXT_BOTTOM "This is free, open-source software. Click Next to continue."
!define MUI_LICENSEPAGE_BUTTON "&Next >"
!insertmacro MUI_PAGE_LICENSE "${STAGE}/licenses/GPL-3.0.txt"
Page custom OptionsPage OptionsLeave
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TEXT "$Note"
!define MUI_FINISHPAGE_TEXT_LARGE
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "Open ${NAME} now"
!define MUI_FINISHPAGE_RUN_FUNCTION OpenApp
!insertmacro MUI_PAGE_FINISH

!define MUI_COMPONENTSPAGE_NODESC
!define MUI_COMPONENTSPAGE_TEXT_TOP "The PawnIO driver stays if you have it, because other programs may use it. To remove it, look for PawnIO in Windows Settings > Apps."
!define MUI_COMPONENTSPAGE_TEXT_COMPLIST "Choose what to remove:"
!define MUI_PAGE_HEADER_TEXT "Uninstall ${NAME}"
!define MUI_PAGE_HEADER_SUBTEXT "Choose whether to delete your settings too."
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

; ---------------------------------------------------------------- shared

; Sets $2 to 1 if the file is still in use.
!macro CheckUnlocked FILE
  ${If} ${FileExists} "$INSTDIR\${FILE}"
    ClearErrors
    FileOpen $0 "$INSTDIR\${FILE}" a
    ${If} ${Errors}
      StrCpy $2 1
    ${Else}
      FileClose $0
    ${EndIf}
  ${EndIf}
!macroend

; Asks a running copy to close, then waits until its files can be replaced.
!macro CloseApp UN
Function ${UN}CloseApp
  ${IfNot} ${FileExists} "$INSTDIR\${EXE}"
    Return
  ${EndIf}
  retry:
  ExecWait '"$INSTDIR\${EXE}" --quit'
  StrCpy $1 0
  ${Do}
    StrCpy $2 0
    !insertmacro CheckUnlocked "${EXE}"
    !insertmacro CheckUnlocked "${ID}Sensors.exe"
    !insertmacro CheckUnlocked "battery-reader.exe"
    ${If} $2 = 0
      Return
    ${EndIf}
    Sleep 250
    IntOp $1 $1 + 1
  ${LoopUntil} $1 > 40
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "${NAME} is still running. Close it, then click Retry." /SD IDCANCEL IDRETRY retry
  SetErrorLevel 2
  Abort "${NAME} was still running, so nothing was changed."
FunctionEnd
!macroend
!insertmacro CloseApp ""
!insertmacro CloseApp "un."

; Version 3.0.0 could make a scheduled task that started the app as administrator. The app no longer does that.
!macro RemoveOldTask UN
Function ${UN}RemoveOldTask
  Delete "$INSTDIR\PawnIO_setup.exe"
  DeleteRegKey HKLM "Software\${ID}"
  ${DisableX64FSRedirection}
  ${If} ${FileExists} "$WINDIR\System32\Tasks\${NAME}"
    nsExec::Exec '"$WINDIR\System32\schtasks.exe" /delete /f /tn "${NAME}"'
    Pop $0
  ${EndIf}
  ${EnableX64FSRedirection}
FunctionEnd
!macroend
!insertmacro RemoveOldTask ""
!insertmacro RemoveOldTask "un."

; Always Program Files, where other programs can't change the app's files. /D= is ignored.
!macro Common
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "${NAME} needs 64-bit Windows." /SD IDOK
    SetErrorLevel 3
    Quit
  ${EndIf}
  SetRegView 64
  StrCpy $INSTDIR "$PROGRAMFILES64\${ID}"
!macroend

; ---------------------------------------------------------------- install

Function .onInit
  !insertmacro Common
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 528040
    MessageBox MB_ICONSTOP "${NAME} needs .NET Framework 4.8. It is part of Windows 11 and of Windows 10 since 2019. Run Windows Update, then try again." /SD IDOK
    SetErrorLevel 3
    Quit
  ${EndIf}

  ; The driver box starts unticked unless the driver is there. Starting with Windows starts ticked, or as the person left it.
  Call FindPerson
  Call FindDriver
  StrCpy $Start 1
  StrCpy $Driver $DriverThere
  ${If} ${FileExists} "$INSTDIR\Uninstall.exe"
    Call StartsWithWindows
    ; Version 3.0.0 only added the entry when the app was first opened, so its absence there says nothing. Offer it again.
    ReadRegDWORD $0 HKLM "Software\${ID}" "Temperatures"
    ${If} $0 != ""
      StrCpy $Start 1
    ${EndIf}
    StrCpy $Note "${NAME} is updated to version ${VERSION}. Your settings are as you left them."
  ${Else}
    StrCpy $Note "${NAME} is installed."
  ${EndIf}
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/DRIVER" $1
  ${IfNot} ${Errors}
    StrCpy $Driver 1
  ${EndIf}
FunctionEnd

Function FindDriver
  StrCpy $DriverThere 0
  ReadRegStr $0 HKLM "${PAWNKEY}" "DisplayVersion"
  ${If} $0 == ""
    SetRegView 32
    ReadRegStr $0 HKLM "${PAWNKEY}" "DisplayVersion"
    SetRegView 64
  ${EndIf}
  ${If} $0 != ""
    StrCpy $DriverThere 1
  ${EndIf}
  ClearErrors
FunctionEnd

; Sets $Person to the registry branch of whoever is signed in. That can be someone else than the administrator who
; approved this installer, and the start-with-Windows entry belongs to the person.
Function FindPerson
  StrCpy $Person ""
  System::Call 'wtsapi32::WTSQuerySessionInformationW(p 0, i -1, i 5, *p .r1, *i) i .r0'
  ${If} $0 = 0
    Return
  ${EndIf}
  System::Call 'wtsapi32::WTSQuerySessionInformationW(p 0, i -1, i 7, *p .r2, *i) i .r0'
  ${If} $0 <> 0
    System::Call '*$1(&w256 .r3)'
    System::Call '*$2(&w256 .r4)'
    System::Call 'wtsapi32::WTSFreeMemory(p r2)'
    System::Call 'advapi32::LookupAccountNameW(p 0, w "$4\$3", @ r5, *i 512, w .r6, *i 512, *i) i .r0'
    ${If} $0 <> 0
      System::Call 'advapi32::ConvertSidToStringSidW(p r5, *p .r6) i .r0'
      ${If} $0 <> 0
        System::Call '*$6(&w256 .r7)'
        System::Call 'kernel32::LocalFree(p r6)'
        ClearErrors
        EnumRegKey $0 HKU "$7\Software" 0
        ${IfNot} ${Errors}
          StrCpy $Person $7
        ${EndIf}
      ${EndIf}
    ${EndIf}
  ${EndIf}
  System::Call 'wtsapi32::WTSFreeMemory(p r1)'
  ClearErrors
FunctionEnd

; Sets $Start to 1 if the entry exists and Task Manager hasn't disabled it (which it marks with an odd first byte).
Function StartsWithWindows
  StrCpy $Start 0
  StrCpy $1 0
  ${If} $Person == ""
    ReadRegStr $2 HKCU "${RUNKEY}" "${NAME}"
    System::Call 'advapi32::RegGetValueW(p 0x80000001, w "${APPROVEDKEY}", w "${NAME}", i 8, p 0, @ r3, *i 64) i .r0'
  ${Else}
    ReadRegStr $2 HKU "$Person\${RUNKEY}" "${NAME}"
    System::Call 'advapi32::RegGetValueW(p 0x80000003, w "$Person\${APPROVEDKEY}", w "${NAME}", i 8, p 0, @ r3, *i 64) i .r0'
  ${EndIf}
  ${If} $0 = 0
    System::Call '*$3(&i1 .r1)'
    IntOp $1 $1 & 1
  ${EndIf}
  ${If} $2 != ""
  ${AndIf} $1 = 0
    StrCpy $Start 1
  ${EndIf}
  ClearErrors
FunctionEnd

Function SetStartWithWindows
  ${If} $Person == ""
    ${If} $Start = 1
      WriteRegStr HKCU "${RUNKEY}" "${NAME}" '"$INSTDIR\${EXE}" --startup'
      DeleteRegValue HKCU "${APPROVEDKEY}" "${NAME}"
    ${Else}
      DeleteRegValue HKCU "${RUNKEY}" "${NAME}"
    ${EndIf}
  ${Else}
    ${If} $Start = 1
      WriteRegStr HKU "$Person\${RUNKEY}" "${NAME}" '"$INSTDIR\${EXE}" --startup'
      DeleteRegValue HKU "$Person\${APPROVEDKEY}" "${NAME}"
    ${Else}
      DeleteRegValue HKU "$Person\${RUNKEY}" "${NAME}"
    ${EndIf}
  ${EndIf}
FunctionEnd

Function OptionsPage
  !insertmacro MUI_HEADER_TEXT "Options" "How ${NAME} works on this PC"
  nsDialogs::Create 1018
  Pop $0
  ${NSD_CreateCheckbox} 0 0 100% 12u "&Start ${NAME} with Windows, as a small window"
  Pop $StartBox
  ${NSD_SetState} $StartBox $Start
  ${NSD_CreateLabel} 12u 14u -12u 10u "You can change this later in the app's settings."
  Pop $0
  ${NSD_CreateCheckbox} 0 34u 100% 12u "Include the PawnIO &driver, for temperatures and case fans"
  Pop $DriverBox
  ${NSD_SetState} $DriverBox $Driver
  ${If} $DriverThere = 1
    ${NSD_SetState} $DriverBox 1
    EnableWindow $DriverBox 0
    ${NSD_CreateLabel} 12u 48u -12u 42u "The driver, PawnIO, is already on this PC. ${NAME} asks for permission to use it each time you open the app."
  ${Else}
    ${NSD_CreateLabel} 12u 48u -12u 64u "It adds CPU temperature, RAM temperature and case fan speeds, with a warning color if the CPU runs too hot or a fan stops. Everything else works without it.$\r$\n$\r$\nPawnIO is free, signed and made by namazso (pawnio.eu). Its own installer opens, so you can see it being added."
  ${EndIf}
  Pop $0
  nsDialogs::Show
FunctionEnd

Function OptionsLeave
  ${NSD_GetState} $StartBox $Start
  ${NSD_GetState} $DriverBox $Driver
FunctionEnd

; Puts the bold line under the welcome text. That text is one label with one font, so the bold line is a second label.
; Fonts differ between PCs, so this measures how far the text reaches.
Function WelcomeBold
  System::Call '*(i, i, i, i) p .r1'
  System::Call 'user32::GetClientRect(p $mui.WelcomePage.Text, p r1)'
  System::Call '*$1(i, i, i .r2, i)'
  System::Call 'user32::GetDC(p $mui.WelcomePage.Text) p .r3'
  SendMessage $mui.WelcomePage.Text ${WM_GETFONT} 0 0 $4
  System::Call 'gdi32::SelectObject(p r3, p r4) p .r5'
  ; DT_CALCRECT | DT_WORDBREAK | DT_NOPREFIX: $6 is the height of the text, $7 that of a blank line.
  System::Call 'user32::DrawTextW(p r3, w " ", i -1, p r1, i 0xC10) i .r7'
  System::Call '*$1(i 0, i 0, i r2, i 0)'
  System::Call 'user32::GetWindowTextW(p $mui.WelcomePage.Text, w .r8, i ${NSIS_MAX_STRLEN})'
  System::Call 'user32::DrawTextW(p r3, w r8, i -1, p r1, i 0xC10) i .r6'
  System::Call 'gdi32::SelectObject(p r3, p r5)'
  System::Call 'user32::ReleaseDC(p $mui.WelcomePage.Text, p r3)'
  ; Where the text starts inside the page.
  System::Call '*$1(i 0, i 0, i 0, i 0)'
  System::Call 'user32::MapWindowPoints(p $mui.WelcomePage.Text, p $mui.WelcomePage, p r1, i 1)'
  System::Call '*$1(i .r3, i .r4, i, i)'
  System::Free $1
  System::Call 'user32::SetWindowPos(p $mui.WelcomePage.Text, p 0, i 0, i 0, i r2, i r6, i 0x16)'
  IntOp $4 $4 + $6
  IntOp $4 $4 + $7
  IntOp $7 $7 * 4
  ${NSD_CreateLabel} $3 $4 $2 $7 "It only shows readings. It never changes your PC's settings."
  Pop $0
  SetCtlColors $0 "" "${MUI_BGCOLOR}"
  CreateFont $1 "$(^Font)" "$(^FontSize)" 700
  SendMessage $0 ${WM_SETFONT} $1 1
FunctionEnd

; Swaps in the pictures drawn for this display scale, so that Windows doesn't enlarge the small ones.
!macro UsePictures SCALE
  File "/oname=$PLUGINSDIR\modern-wizard.bmp" "side/${SCALE}.bmp"
  File "/oname=$PLUGINSDIR\modern-header.bmp" "side/header-${SCALE}.bmp"
  SetBrandingImage /IMGID=1046 /RESIZETOFIT "$PLUGINSDIR\modern-header.bmp"
!macroend
!macro Pictures UN
Function ${UN}Pictures
  System::Call 'user32::GetDpiForSystem() i .r0'
  ${If} $0 == "error"
    Return
  ${EndIf}
  ${If} $0 > 144
    !insertmacro UsePictures 200
  ${ElseIf} $0 > 120
    !insertmacro UsePictures 150
  ${ElseIf} $0 > 96
    !insertmacro UsePictures 125
  ${EndIf}
FunctionEnd
!macroend
!insertmacro Pictures ""
!insertmacro Pictures "un."

; Through Explorer, so that the app doesn't inherit admin rights from the installer.
Function OpenApp
  Exec '"$WINDIR\explorer.exe" "$INSTDIR\${EXE}"'
FunctionEnd

Section
  Call CloseApp
  SetShellVarContext all
  ; Libraries left from an older version could be loaded by mistake, and old notices may no longer apply.
  Delete "$INSTDIR\*.dll"
  RMDir /r "$INSTDIR\licenses"
  SetOverwrite on
  SetOutPath "$INSTDIR"
  ClearErrors
  File /r "${STAGE}/*"
  ${If} ${Errors}
    MessageBox MB_ICONSTOP "Some files could not be copied. Restart the PC and run this installer again." /SD IDOK
    SetErrorLevel 2
    Abort "Some files could not be copied."
  ${EndIf}
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\${EXE}"

  WriteRegStr HKLM "${UNKEY}" "DisplayName" "${NAME}"
  WriteRegStr HKLM "${UNKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${UNKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKLM "${UNKEY}" "Publisher" "${NAME}"
  WriteRegStr HKLM "${UNKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKLM "${UNKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKLM "${UNKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKLM "${UNKEY}" "EstimatedSize" "$0"
  !if "${REPO}" != ""
    WriteRegStr HKLM "${UNKEY}" "URLInfoAbout" "https://github.com/${REPO}"
  !endif

  Call SetStartWithWindows
  Call RemoveOldTask
  ${If} $Driver = 1
  ${AndIf} $DriverThere = 0
    Call InstallDriver
  ${EndIf}
SectionEnd

; PawnIO's own installer runs in plain view. Only a silent install, which asked for it with /DRIVER, hides it.
; Only called when no copy is there, because PawnIO's installer refuses to run over one.
Function InstallDriver
  DetailPrint "Opening the PawnIO installer"
  File "PawnIO_setup.exe"
  ClearErrors
  ${If} ${Silent}
    ExecWait '"$INSTDIR\PawnIO_setup.exe" -install -silent' $1
  ${Else}
    ExecWait '"$INSTDIR\PawnIO_setup.exe" -install' $1
  ${EndIf}
  ${If} ${Errors}
    StrCpy $1 "not started"
  ${EndIf}
  Delete "$INSTDIR\PawnIO_setup.exe"
  Call FindDriver
  ${If} $DriverThere = 0
    StrCpy $Note "$Note$\r$\n$\r$\nThe PawnIO driver was not installed (code $1), so temperatures and case fans won't show. Everything else works. Run this installer again to add it."
  ${ElseIf} $1 = 3010
    StrCpy $Note "$Note$\r$\n$\r$\nRestart the PC once to finish setting up the PawnIO driver."
  ${EndIf}
FunctionEnd

; ---------------------------------------------------------------- uninstall

Function un.onInit
  !insertmacro Common
FunctionEnd

Section "un.${NAME}"
  SectionIn RO
  Call un.CloseApp
  SetShellVarContext all
  Call un.RemoveOldTask
  Delete "$SMPROGRAMS\${NAME}.lnk"

  ; The start-with-Windows entry belongs to each person, so clear it for everyone who is signed in.
  StrCpy $0 0
  ${Do}
    ClearErrors
    EnumRegKey $1 HKU "" $0
    ${If} $1 == ""
      ${ExitDo}
    ${EndIf}
    DeleteRegValue HKU "$1\${RUNKEY}" "${NAME}"
    DeleteRegValue HKU "$1\${APPROVEDKEY}" "${NAME}"
    DeleteRegKey HKU "$1\Software\${ID}"
    IntOp $0 $0 + 1
  ${Loop}

  !include "${STAGE}/../files.nsh"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKLM "${UNKEY}"
SectionEnd

Section /o "un.Also delete my settings"
  SetShellVarContext current
  Delete "$APPDATA\${ID}\settings.json"
  Delete "$APPDATA\${ID}\settings.json.tmp"
  Delete "$APPDATA\${ID}\settings.broken.json"
  Delete "$APPDATA\${ID}\log.txt"
  RMDir "$APPDATA\${ID}"
SectionEnd
