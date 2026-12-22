; BeamRoom installer (Inno Setup)
;
; Build from the repository root after `dotnet publish`:
;   iscc /DAppVersion=0.1.0 /DArch=x64 installer\BeamRoom.iss
;
; Output: installer-output\BeamRoom-Setup-<version>-<arch>.exe

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

#ifndef Arch
  #define Arch "x64"
#endif

#ifndef SourceDir
  #define SourceDir "..\publish\BeamRoom-win-" + Arch
#endif

#define AppName "BeamRoom"
#define AppExe "BeamRoom.exe"
#define AppUrl "https://github.com/AbdulRehman-Pro/BeamRoom"

[Setup]
; Keep AppId stable forever so upgrades replace the existing install.
AppId={{8C3D6F2A-4B1E-4F7A-9E25-6D0B7A1C3E94}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Per-user install (%LOCALAPPDATA%\Programs\BeamRoom) so BeamRoom can update itself
; silently without an administrator prompt on the TV laptop.
PrivilegesRequired=lowest
MinVersion=10.0.19041
OutputDir=..\installer-output
OutputBaseFilename=BeamRoom-Setup-{#AppVersion}-{#Arch}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
CloseApplications=yes
RestartApplications=no
UsePreviousTasks=yes
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif

[Tasks]
Name: "autostart"; Description: "Start BeamRoom automatically when Windows starts (recommended for the TV laptop)"; GroupDescription: "Meeting room setup:"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
#if Arch == "x64"
Name: "airplay"; Description: "AirPlay support for iPhone, iPad and Mac (UxPlay)"; GroupDescription: "Sharing:"
#endif

[Files]
; App files are replaced on every upgrade.
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "appsettings.json,*.pdb,\uxplay\*"; Flags: ignoreversion recursesubdirs createallsubdirs
#if Arch == "x64"
; UxPlay AirPlay receiver (GPL 3.0), a separate program with its own DLLs and GStreamer plugins.
Source: "{#SourceDir}\uxplay\*"; DestDir: "{app}\uxplay"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist; Tasks: airplay
#endif
; Room settings are installed once and kept on upgrade and uninstall.
Source: "{#SourceDir}\appsettings.json"; DestDir: "{app}"; Flags: onlyifdoesntexist uninsneveruninstall

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autoprograms}\{#AppName} room settings"; Filename: "notepad.exe"; Parameters: """{app}\appsettings.json"""
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExe}"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; Silent installs come from the auto updater: start BeamRoom again when done.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: WizardSilent
