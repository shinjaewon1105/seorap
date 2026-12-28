; 서랍 설치 파일. build.sh 가 부른다 (out\app 에 만들어 둔 것과 out\files.nsh 가 있어야 한다).
;   /S            묻지 않고 깔기
;   /FILESONLY    파일만 넣는다. 시작 메뉴와 레지스트리를 건드리지 않는다 (check.sh 가 쓴다)
;   /D=폴더       깔 자리. 맨 끝에 따옴표 없이
Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "LogicLib.nsh"

!define APP "서랍"
!define EXE "서랍.exe"
!define UNEXE "제거.exe"
!define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Seorap"

Name "${APP}"
OutFile "out\seorap-setup.exe"
InstallDir "$LOCALAPPDATA\Programs\${APP}"
RequestExecutionLevel user
SetCompressor /SOLID lzma
ManifestDPIAware true
BrandingText "${APP} ${VERSION}"

VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1042 "ProductName" "${APP}"
VIAddVersionKey /LANG=1042 "FileDescription" "${APP} 설치"
VIAddVersionKey /LANG=1042 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1042 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1042 "LegalCopyright" "MIT License"

!define MUI_ICON "..\build\icon.ico"
!define MUI_UNICON "..\build\icon.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "서랍 켜기"
!define MUI_UNCONFIRMPAGE_TEXT_TOP "서랍을 지웁니다. 과제 자료와 '서랍 파일' 폴더에 모은 파일은 지우지 않습니다."
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Korean"

Var FilesOnly
Var Upgrade

!macro ReadArgs
  StrCpy $FilesOnly 0
  StrCpy $Upgrade 0
  ${GetParameters} $R0
  ClearErrors
  ${GetOptions} $R0 "/FILESONLY" $R1
  ${IfNot} ${Errors}
    StrCpy $FilesOnly 1
  ${EndIf}
  ClearErrors
  ${GetOptions} $R0 "/UPGRADE" $R1
  ${IfNot} ${Errors}
    StrCpy $Upgrade 1
  ${EndIf}
  ClearErrors
!macroend

; 이 자리의 서랍이 켜져 있으면 저장하고 끄게 한다. 다른 자리의 서랍은 건드리지 않는다.
!macro CloseApp
  StrCpy $1 0
  ${DoWhile} ${FileExists} "$INSTDIR\${EXE}"
    ClearErrors
    FileOpen $0 "$INSTDIR\${EXE}" a
    ${IfNot} ${Errors}
      FileClose $0
      ${ExitDo}
    ${EndIf}
    ${If} $1 = 0
      DetailPrint "켜져 있는 서랍을 끄는 중"
      ExecWait '"$INSTDIR\${EXE}" --quit'
    ${EndIf}
    IntOp $1 $1 + 1
    ${If} $1 > 40
      ${If} ${Cmd} `MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "서랍이 아직 켜져 있어요. 알림 영역의 서랍을 끄고 다시 시도해 주세요." /SD IDCANCEL IDCANCEL`
        SetErrorLevel 2
        Abort "서랍이 켜져 있어서 멈췄어요."
      ${EndIf}
      StrCpy $1 0
    ${EndIf}
    Sleep 250
  ${Loop}
  ClearErrors
!macroend

Function .onInit
  !insertmacro ReadArgs
FunctionEnd
Function un.onInit
  !insertmacro ReadArgs
FunctionEnd

Section "서랍"
  !insertmacro CloseApp
  ; 예전 판이 있으면 그 판이 넣은 파일을 먼저 걷는다
  ${If} ${FileExists} "$INSTDIR\${UNEXE}"
    ExecWait '"$INSTDIR\${UNEXE}" /S /UPGRADE _?=$INSTDIR'
  ${EndIf}
  SetOutPath "$INSTDIR"
  File /r "out\app\*.*"
  WriteUninstaller "$INSTDIR\${UNEXE}"
  ${If} $FilesOnly = 0
    CreateShortCut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\${EXE}"
    WriteRegStr HKCU "${UNKEY}" "DisplayName" "${APP}"
    WriteRegStr HKCU "${UNKEY}" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "${UNKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
    WriteRegStr HKCU "${UNKEY}" "Publisher" "shinjaewon1105"
    WriteRegStr HKCU "${UNKEY}" "URLInfoAbout" "https://github.com/shinjaewon1105/seorap"
    WriteRegStr HKCU "${UNKEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${UNKEY}" "UninstallString" '"$INSTDIR\${UNEXE}"'
    WriteRegStr HKCU "${UNKEY}" "QuietUninstallString" '"$INSTDIR\${UNEXE}" /S'
    ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
    WriteRegDWORD HKCU "${UNKEY}" "EstimatedSize" $0
    WriteRegDWORD HKCU "${UNKEY}" "NoModify" 1
    WriteRegDWORD HKCU "${UNKEY}" "NoRepair" 1
  ${EndIf}
SectionEnd

Section "Uninstall"
  !insertmacro CloseApp
  ${If} $FilesOnly = 0
  ${AndIf} $Upgrade = 0
    ExecWait '"$INSTDIR\${EXE}" --uninstall'
    Delete "$SMPROGRAMS\${APP}.lnk"
    DeleteRegKey HKCU "${UNKEY}"
  ${EndIf}
  ; 넣은 파일만 하나씩 지운다. 그 폴더에 사람이 둔 것은 남는다.
  !include "out\files.nsh"
  ${If} $Upgrade = 0
    Delete "$INSTDIR\${UNEXE}"
    SetOutPath "$TEMP"
    RMDir "$INSTDIR"
  ${EndIf}
SectionEnd
