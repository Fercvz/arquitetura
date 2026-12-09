; Instalador do plugin Bohrer para Revit 2025 e 2026.
; Instala por usuário, sem precisar de administrador, em %AppData%\Autodesk\Revit\Addins\<versão>.
; Só mexe no que é do Bohrer: a pasta Bohrer e o Bohrer.addin de cada versão (e %AppData%\Bohrer). Os outros
; add-ins da pasta Addins nunca são apagados nem sobrescritos, nem na instalação nem na desinstalação.
; Gerado pelo build.ps1.

#include "common.iss"

[Setup]
AppId={{{#AppGuid}}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={userappdata}\Bohrer
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=Bohrer-Setup-{#AppVersion}
SetupIconFile=..\assets\bohrer.ico
WizardSmallImageFile=..\assets\bohrer-512.png
UninstallDisplayIcon={app}\bohrer.ico
UninstallDisplayName={#AppName} para Revit
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=no
RestartApplications=no
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription=Instalador do plugin Bohrer para Revit

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Messages]
WelcomeLabel2=Este assistente vai instalar o [name/ver] no Revit 2025 e no Revit 2026 deste usuário.%n%nNão é preciso ser administrador. Feche o Revit antes de continuar.
SelectComponentsLabel2=Escolha em quais versões do Revit o Bohrer será instalado e clique em Avançar.

[Types]
Name: "custom"; Description: "Personalizada"; Flags: iscustom

[Components]
Name: "revit2025"; Description: "Revit 2025"; Types: custom; Check: RevitAvailable('2025')
Name: "revit2026"; Description: "Revit 2026"; Types: custom; Check: RevitAvailable('2026')

[InstallDelete]
; Remove restos de uma versão anterior antes de copiar a nova.
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2025\Bohrer"; Components: revit2025
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2026\Bohrer"; Components: revit2026

[Files]
Source: "{#StagingDir}\2025\Bohrer\*"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2025\Bohrer"; Components: revit2025; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#StagingDir}\2025\Bohrer.addin"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2025"; Components: revit2025; Flags: ignoreversion
Source: "{#StagingDir}\2026\Bohrer\*"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2026\Bohrer"; Components: revit2026; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#StagingDir}\2026\Bohrer.addin"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2026"; Components: revit2026; Flags: ignoreversion
Source: "..\assets\bohrer.ico"; DestDir: "{app}"; Flags: ignoreversion

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2025\Bohrer"
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2026\Bohrer"
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2025\Bohrer.addin"
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2026\Bohrer.addin"
Type: filesandordirs; Name: "{app}\logs"
Type: files; Name: "{app}\settings.json"

[Code]
#include "common_code.iss"

var
  InstallForAllVersions: Boolean;

function RevitInstalled(const Version: String): Boolean;
begin
  Result := FileExists(ExpandConstant('{commonpf64}\Autodesk\Revit ') + Version + '\Revit.exe');
end;

function RevitAvailable(const Version: String): Boolean;
begin
  Result := InstallForAllVersions or RevitInstalled(Version);
end;

function InitializeSetup(): Boolean;
begin
  Result := WaitForRevitToClose();
  if not Result then
    Exit;

  if not (RevitInstalled('2025') or RevitInstalled('2026')) then
  begin
    if SuppressibleMsgBox('Não encontrei o Revit 2025 nem o Revit 2026 neste computador.' + #13#10#13#10 +
        'Deseja instalar o Bohrer mesmo assim?', mbConfirmation, MB_YESNO, IDNO) = IDYES then
      InstallForAllVersions := True
    else
      Result := False;
  end;
end;

function InitializeUninstall(): Boolean;
begin
  Result := WaitForRevitToClose();
end;
