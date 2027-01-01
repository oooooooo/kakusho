; Inno Setup script for the redistributable Kakusho installer.
;
; Built by .github/workflows/release.yml, which passes the version from the
; git tag:
;
;   dotnet publish src/Kakusho/Kakusho.csproj -c Release -r win-x64 --self-contained true -o publish
;   ISCC.exe /DAppVersion=0.1.0 packaging\Kakusho.iss
;
; The defaults below match that layout, so a bare `ISCC.exe packaging\Kakusho.iss`
; also works locally once `publish` exists.
;
; Installs per-user (PrivilegesRequired=lowest) rather than into Program Files:
; Kakusho is a personal tray app with per-user settings, and a UAC prompt would
; otherwise block `winget install` from running unattended.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

#define AppName "Kakusho"
#define AppPublisher "oooooooo"
#define AppUrl "https://github.com/oooooooo/kakusho"

[Setup]
; This GUID is the package's permanent identity -- upgrades and winget's
; ProductCode ("{...}_is1") are keyed off it, so it must never change.
AppId={{aa70d83a-e505-408d-961b-d6839cca425c}
AppName={#AppName}
AppVersion={#AppVersion}
; Without this, Inno builds the "Apps & features" name from the installer's
; language ("Kakusho バージョン 0.1.0" on a Japanese system).
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#OutputDir}
OutputBaseFilename=Kakusho-{#AppVersion}-x64-setup
SetupIconFile=..\src\Kakusho\icon.ico
UninstallDisplayIcon={app}\Kakusho.exe
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
; A resident tray instance holds Kakusho.exe open. [Code] below stops it
; before files are replaced or deleted (Restart Manager alone can't be relied
; on for an app with no visible window); this stays on as a backstop for any
; other process holding the files.
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[CustomMessages]
english.StartupTask=Start {#AppName} automatically at sign-in
japanese.StartupTask=サインイン時に {#AppName} を自動的に起動する
english.LaunchApp=Launch {#AppName}
japanese.LaunchApp={#AppName} を起動する

[Tasks]
; Checked by default: Kakusho is driven by a global hotkey and has no window of
; its own, so an install that doesn't come back after a reboot is close to
; useless.
Name: "startup"; Description: "{cm:StartupTask}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\Kakusho.exe"
Name: "{autostartup}\{#AppName}"; Filename: "{app}\Kakusho.exe"; Tasks: startup

[Run]
; skipifsilent keeps `winget install` from launching a GUI app unattended.
Filename: "{app}\Kakusho.exe"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent
; A silent upgrade (`winget upgrade`) stopped a running instance to replace its
; files; bring it back, or the hotkeys stay dead until the next sign-in.
Filename: "{app}\Kakusho.exe"; Flags: nowait; Check: ShouldRelaunchAfterSilentUpgrade

[Code]
const
  // Keep in sync with App.xaml.cs.
  SingleInstanceMutexName = 'Local\Kakusho-SingleInstance-aa70d83a-e505-408d-961b-d6839cca425c';
  ExitEventName = 'Local\Kakusho-Exit-aa70d83a-e505-408d-961b-d6839cca425c';
  EVENT_MODIFY_STATE = $0002;

function OpenEvent(DesiredAccess: DWORD; InheritHandle: BOOL; Name: String): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(Event: THandle): BOOL;
  external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';

var
  WasRunning: Boolean;

function IsKakushoRunning(): Boolean;
begin
  Result := CheckForMutexes(SingleInstanceMutexName);
end;

function WaitForKakushoToExit(TimeoutMs: Integer): Boolean;
var
  Waited: Integer;
begin
  Waited := 0;
  while IsKakushoRunning() and (Waited < TimeoutMs) do
  begin
    Sleep(100);
    Waited := Waited + 100;
  end;
  Result := not IsKakushoRunning();
end;

// Asks the running instance to exit cleanly (so its tray icon goes away), then
// kills it if that didn't work: an older build without the exit event, or one
// stuck in a modal dialog.
procedure StopKakusho();
var
  Event: THandle;
  ResultCode: Integer;
begin
  if not IsKakushoRunning() then
    Exit;

  Event := OpenEvent(EVENT_MODIFY_STATE, False, ExitEventName);
  if Event <> 0 then
  begin
    SetEvent(Event);
    CloseHandle(Event);
    if WaitForKakushoToExit(5000) then
    begin
      Log('Kakusho exited after being asked to.');
      Exit;
    end;
  end;

  Log('Kakusho has no exit event (an older build) or did not exit when asked; killing it.');
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM Kakusho.exe', '', SW_HIDE,
    ewWaitUntilTerminated, ResultCode);
  if WaitForKakushoToExit(5000) then
    Log('Kakusho was killed.')
  else
    Log('Kakusho is still running after taskkill.');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  WasRunning := IsKakushoRunning();
  StopKakusho();
  if IsKakushoRunning() then
    Result := 'Kakusho is still running and could not be closed. Exit it from its tray icon, then run Setup again.'
  else
    Result := '';
end;

function ShouldRelaunchAfterSilentUpgrade(): Boolean;
begin
  Result := WasRunning and WizardSilent();
end;

// usUninstall comes after the user confirmed, right before files are deleted,
// so cancelling the uninstall never stops Kakusho.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    StopKakusho();
end;
