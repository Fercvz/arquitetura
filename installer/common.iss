; Definições comuns ao instalador e ao desinstalador do Bohrer.
; O build.ps1 informa AppVersion, StagingDir e OutputDir pela linha de comando.

#define AppName "Bohrer"
#define AppPublisher "Bohrer"
#define AppGuid "A4C1E5B7-2D93-4F68-8E0A-1B7C9D3F6E25"
#define AppUninstallKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\{" + AppGuid + "}_is1"

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

#ifndef StagingDir
  #define StagingDir "..\artifacts\staging"
#endif

#ifndef OutputDir
  #define OutputDir "..\dist"
#endif
