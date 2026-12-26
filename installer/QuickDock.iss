; Compilar con installer\build.ps1. Instala por usuario, sin permisos de administrador.
#define AppVersion "1.1.0"
[Setup]
AppId={{7B0D5C1E-52C4-4C0B-9B55-0E4B6D1C9A21}
AppName=QuickDock
AppVersion={#AppVersion}
AppPublisher=QuickDock
DefaultDirName={localappdata}\Programs\QuickDock
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts
OutputBaseFilename=QuickDock-Setup-{#AppVersion}
SetupIconFile=..\src\QuickDock.App\Assets\quickdock.ico
WizardSmallImageFile=asistente.bmp
UninstallDisplayIcon={app}\QuickDock.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=no

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "autostart"; Description: "Iniciar QuickDock con Windows"; Flags: unchecked
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; Flags: unchecked

[InstallDelete]
Type: files; Name: "{app}\*.dll"

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\QuickDock"; Filename: "{app}\QuickDock.exe"
Name: "{autodesktop}\QuickDock"; Filename: "{app}\QuickDock.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "QuickDock"; ValueData: """{app}\QuickDock.exe"" --background"; Tasks: autostart

[Run]
Filename: "{app}\QuickDock.exe"; Description: "Abrir QuickDock"; Flags: nowait postinstall skipifsilent

[Code]
function CloseRunning(): Boolean;
var Code, I: Integer;
begin
  if CheckForMutexes('Local\QuickDock.Instance') and FileExists(ExpandConstant('{app}\QuickDock.exe')) then
    Exec(ExpandConstant('{app}\QuickDock.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  for I := 1 to 200 do
  begin
    if not CheckForMutexes('Local\QuickDock.Instance') then break;
    Sleep(100);
  end;
  Result := not CheckForMutexes('Local\QuickDock.Instance');
  if Result then Sleep(300);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not CloseRunning() then Result := 'QuickDock sigue abierto. Ciérralo desde el icono de la bandeja y vuelve a intentarlo.';
end;

function InitializeUninstall(): Boolean;
begin
  Result := CloseRunning();
  if not Result then SuppressibleMsgBox('QuickDock sigue abierto. Ciérralo desde el icono de la bandeja y vuelve a intentarlo.', mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Data: String;
begin
  if Step <> usPostUninstall then exit;
  RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'QuickDock');
  Data := ExpandConstant('{localappdata}\QuickDock');
  { En modo silencioso se conservan siempre }
  if DirExists(Data) and (SuppressibleMsgBox('¿Borrar también tu historial, snippets y configuración?' + #13#10#13#10 + 'Si eliges No, los recuperarás al reinstalar.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then
    DelTree(Data, True, True, True);
end;
