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

[Files]
; App files are replaced on every upgrade.
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "appsettings.json,*.pdb,\uxplay\*"; Flags: ignoreversion recursesubdirs createallsubdirs
#if Arch == "x64"
; UxPlay AirPlay receiver (GPL 3.0), a separate program with its own DLLs and GStreamer plugins.
; Always installed on x64 (AirPlay can be turned off in Settings) and replaced as a whole on every update.
Source: "{#SourceDir}\uxplay\*"; DestDir: "{app}\uxplay"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
#endif
; Room settings are installed once and kept on upgrade and uninstall.
Source: "{#SourceDir}\appsettings.json"; DestDir: "{app}"; Flags: onlyifdoesntexist uninsneveruninstall

[InstallDelete]
; Remove the previous UxPlay bundle so no outdated DLLs or plugins are left behind.
Type: filesandordirs; Name: "{app}\uxplay"

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autoprograms}\{#AppName} room settings"; Filename: "notepad.exe"; Parameters: """{app}\appsettings.json"""
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExe}"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
; Silent installs come from BeamRoom's auto updater, which starts the new version itself.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
procedure StopRunningCopies();
var
  ResultCode: Integer;
begin
  // Close BeamRoom and its UxPlay so their files can be replaced or removed.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM BeamRoom.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM BeamRoomAirPlay.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM uxplay.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningCopies();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  StopRunningCopies();
  Result := True;
end;

function HasFullParam(): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/FULL') = 0 then
      Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // The startup entry can also be created from BeamRoom's Settings, so always remove it.
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'BeamRoom');

    // "Uninstall" in BeamRoom's Settings passes /FULL: also remove room settings, logs and caches.
    if HasFullParam() then
    begin
      DeleteFile(ExpandConstant('{app}\appsettings.json'));
      DelTree(ExpandConstant('{localappdata}\BeamRoom'), True, True, True);
      RemoveDir(ExpandConstant('{app}'));
    end;
  end;
end;
