; Desinstalador avulso do Bohrer (Bohrer-Desinstalar.exe).
; Não instala nada: encontra a instalação do usuário e executa o desinstalador dela.
; Se só restarem arquivos soltos nas pastas do Revit, oferece apagá-los.
; Gerado pelo build.ps1.

#include "common.iss"

[Setup]
AppName=Desinstalador do {#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
CreateAppDir=no
Uninstallable=no
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=Bohrer-Desinstalar
SetupIconFile=..\assets\bohrer.ico
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription=Desinstalador do plugin Bohrer para Revit

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Code]
#include "common_code.iss"

function FindUninstaller(var Path: String): Boolean;
begin
  Result := RegQueryStringValue(HKCU, '{#AppUninstallKey}', 'UninstallString', Path);
  if not Result then
    Result := RegQueryStringValue(HKLM, '{#AppUninstallKey}', 'UninstallString', Path);
  if Result then
    Path := RemoveQuotes(Path);
  Result := Result and FileExists(Path);
end;

function HasLeftovers(): Boolean;
begin
  Result := FileExists(AddinsFolder('2025') + '\Bohrer.addin') or DirExists(AddinsFolder('2025') + '\Bohrer') or
            FileExists(AddinsFolder('2026') + '\Bohrer.addin') or DirExists(AddinsFolder('2026') + '\Bohrer');
end;

procedure RemoveLeftovers(const Version: String);
begin
  DeleteFile(AddinsFolder(Version) + '\Bohrer.addin');
  DelTree(AddinsFolder(Version) + '\Bohrer', True, True, True);
end;

// Toda a lógica roda aqui; o assistente nunca é exibido (InitializeSetup sempre retorna False).
function InitializeSetup(): Boolean;
var
  Uninstaller, Params: String;
  ResultCode: Integer;
begin
  Result := False;

  if FindUninstaller(Uninstaller) then
  begin
    Params := '';
    if WizardSilent() then
      Params := '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART';
    if not Exec(Uninstaller, Params, '', SW_SHOWNORMAL, ewWaitUntilTerminated, ResultCode) then
      SuppressibleMsgBox('Não foi possível iniciar o desinstalador do Bohrer.' + #13#10 + SysErrorMessage(ResultCode),
        mbError, MB_OK, IDOK);
    Exit;
  end;

  if HasLeftovers() then
  begin
    if not WaitForRevitToClose() then
      Exit;
    if SuppressibleMsgBox('Encontrei arquivos do Bohrer nas pastas do Revit, mas não o registro da instalação.' + #13#10#13#10 +
        'Deseja apagar esses arquivos?', mbConfirmation, MB_YESNO, IDYES) = IDYES then
    begin
      RemoveLeftovers('2025');
      RemoveLeftovers('2026');
      SuppressibleMsgBox('O Bohrer foi removido.', mbInformation, MB_OK, IDOK);
    end;
    Exit;
  end;

  SuppressibleMsgBox('O Bohrer não está instalado neste computador.', mbInformation, MB_OK, IDOK);
end;
