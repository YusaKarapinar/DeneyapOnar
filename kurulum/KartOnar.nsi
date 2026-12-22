Unicode true
RequestExecutionLevel admin
AllowSkipFiles off
SetCompressor /SOLID lzma
!include "MUI2.nsh"
!include "x64.nsh"

Name "KartOnar"
OutFile "..\dist\windows\KartOnar-Setup.exe"
!define MUI_ICON "..\src\KartOnar.ico"
!define MUI_UNICON "..\src\KartOnar.ico"
!define KAYIT "Software\Microsoft\Windows\CurrentVersion\Uninstall\KartOnar"
!define DIZIN "$PROGRAMFILES64\KartOnar"
!define MUI_WELCOMEPAGE_TITLE "KartOnar kurulumu"
!define MUI_WELCOMEPAGE_TEXT "KartOnar tüm kullanıcılar için Program Files klasörüne kurulacak. Başlat menüsüne ve masaüstüne kısayollar eklenecek.$\r$\n$\r$\nDevam etmeden önce açık KartOnar pencerelerini kapatın."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!define MUI_UNCONFIRMPAGE_TEXT_TOP "Yalnızca KartOnar ve kısayolları kaldırılacak. Arduino IDE, sürücüler, kart paketleri, projeler ve KartOnar verileri korunacak."
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Turkish"

!macro Hazirla
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "KartOnar için 64 bit Windows gerekir." /SD IDOK
    Abort
  ${EndIf}
  SetRegView 64
  SetShellVarContext all
  StrCpy $INSTDIR "${DIZIN}"
!macroend

; Kapanan pencerenin süreci günlüğü göndermek için exe'yi en çok 20 saniye açık tutar.
!macro ExeBekle
  ${If} ${FileExists} "$INSTDIR\KartOnar.exe"
    ${For} $1 1 25
      ClearErrors
      FileOpen $0 "$INSTDIR\KartOnar.exe" a
      ${IfNot} ${Errors}
        FileClose $0
        ${ExitFor}
      ${EndIf}
      ${If} $1 = 1
        DetailPrint "KartOnar'ın kapanması bekleniyor."
      ${EndIf}
      Sleep 1000
    ${Next}
    ClearErrors
  ${EndIf}
!macroend

Function .onInit
  !insertmacro Hazirla
FunctionEnd

Function un.onInit
  !insertmacro Hazirla
FunctionEnd

Section "KartOnar"
  SetOutPath "$INSTDIR"
  !insertmacro ExeBekle
  File "/oname=KartOnar.exe" "..\dist\windows\KartOnar-Portable.exe"
  ClearErrors
  WriteUninstaller "$INSTDIR\Kaldir.exe"
  CreateShortcut "$SMPROGRAMS\KartOnar.lnk" "$INSTDIR\KartOnar.exe"
  CreateShortcut "$DESKTOP\KartOnar.lnk" "$INSTDIR\KartOnar.exe"
  WriteRegStr HKLM "${KAYIT}" "DisplayName" "KartOnar"
  WriteRegStr HKLM "${KAYIT}" "DisplayIcon" "$INSTDIR\KartOnar.exe,0"
  WriteRegStr HKLM "${KAYIT}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${KAYIT}" "UninstallString" '"$INSTDIR\Kaldir.exe"'
  WriteRegStr HKLM "${KAYIT}" "QuietUninstallString" '"$INSTDIR\Kaldir.exe" /S'
  WriteRegDWORD HKLM "${KAYIT}" "NoModify" 1
  WriteRegDWORD HKLM "${KAYIT}" "NoRepair" 1
  IfErrors 0 +2
    Abort "Kurulum tamamlanamadı."
SectionEnd

Section "Uninstall"
  !insertmacro ExeBekle
  ClearErrors
  Delete "$INSTDIR\KartOnar.exe"
  IfErrors 0 +2
    Abort "KartOnar kapatıldıktan sonra yeniden deneyin."
  Delete "$INSTDIR\KartOnar.exe.old"
  Delete "$INSTDIR\KartOnar.exe.yeni"
  Delete "$SMPROGRAMS\KartOnar.lnk"
  Delete "$DESKTOP\KartOnar.lnk"
  DeleteRegKey HKLM "${KAYIT}"
  Delete "$INSTDIR\Kaldir.exe"
  RMDir "$INSTDIR"
SectionEnd
