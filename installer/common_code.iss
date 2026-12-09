// Funções Pascal comuns ao instalador e ao desinstalador (incluídas dentro de [Code]).

function IsRevitRunning(): Boolean;
var
  Locator, Service, Processes: Variant;
begin
  Result := False;
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\CIMV2');
    Processes := Service.ExecQuery('SELECT ProcessId FROM Win32_Process WHERE Name = ''Revit.exe''');
    Result := Processes.Count > 0;
  except
    Result := False;
  end;
end;

// Os arquivos do plugin ficam travados enquanto o Revit está aberto.
function WaitForRevitToClose(): Boolean;
begin
  Result := True;
  while IsRevitRunning() do
  begin
    if SuppressibleMsgBox('O Revit está aberto.' + #13#10#13#10 +
        'Feche todas as janelas do Revit e clique em Repetir.',
        mbError, MB_RETRYCANCEL, IDCANCEL) = IDCANCEL then
    begin
      Result := False;
      Exit;
    end;
  end;
end;

function AddinsFolder(const Version: String): String;
begin
  Result := ExpandConstant('{userappdata}\Autodesk\Revit\Addins\') + Version;
end;
