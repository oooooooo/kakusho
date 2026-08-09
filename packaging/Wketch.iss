; Inno Setup script for the redistributable Wketch installer.
;
; Built by .github/workflows/release.yml, which passes the version from the
; git tag:
;
;   dotnet publish src/Wketch/Wketch.csproj -c Release -r win-x64 --self-contained true -o publish
;   ISCC.exe /DAppVersion=0.1.0 packaging\Wketch.iss
;
; The defaults below match that layout, so a bare `ISCC.exe packaging\Wketch.iss`
; also works locally once `publish` exists.
;
; Installs per-user (PrivilegesRequired=lowest) rather than into Program Files:
; Wketch is a personal tray app with per-user settings, and a UAC prompt would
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

#define AppName "Wketch"
#define AppPublisher "oooooooo"
#define AppUrl "https://github.com/oooooooo/wketch"

[Setup]
; This GUID is the package's permanent identity -- upgrades and winget's
; ProductCode ("{...}_is1") are keyed off it, so it must never change.
AppId={{aa70d83a-e505-408d-961b-d6839cca425c}
AppName={#AppName}
AppVersion={#AppVersion}
; Without this, Inno builds the "Apps & features" name from the installer's
; language ("Wketch バージョン 0.1.0" on a Japanese system).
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
OutputBaseFilename=Wketch-{#AppVersion}-x64-setup
SetupIconFile=..\src\Wketch\icon.ico
UninstallDisplayIcon={app}\Wketch.exe
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
; A resident tray instance holds Wketch.exe open, which would otherwise make
; both upgrades and uninstalls fail on a locked file.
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
; Checked by default: Wketch is driven by a global hotkey and has no window of
; its own, so an install that doesn't come back after a reboot is close to
; useless.
Name: "startup"; Description: "{cm:StartupTask}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\Wketch.exe"
Name: "{autostartup}\{#AppName}"; Filename: "{app}\Wketch.exe"; Tasks: startup

[Run]
; skipifsilent keeps `winget install` from launching a GUI app unattended.
Filename: "{app}\Wketch.exe"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent
