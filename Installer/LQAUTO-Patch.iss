; LQAUTO patch installer
; Contains only files changed since the previous release manifest.
;
; Build with:
;   .\scripts\pack-release.ps1 -Version 1.0.0

#ifndef MyAppVersion
#define MyAppVersion "1.0.0"
#endif

#define MyAppName "LQAUTO"
#define MyAppExeName "LQAUTO.exe"

[Setup]
AppId={{8B28AA32-352D-44B6-9F66-9C1A53B8C420}
AppName={#MyAppName}
AppVerName={#MyAppName} Patch {#MyAppVersion}
AppVersion={#MyAppVersion}
VersionInfoVersion={#MyAppVersion}
AppPublisher=LQAUTO
DefaultDirName={code:GetDefaultDir}
DefaultGroupName={#MyAppName}
CreateAppDir=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
OutputDir=..\Releases
OutputBaseFilename=LQAUTO-Patch
Compression=lzma
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "..\Releases\patch-stage\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent

[Code]
function GetDefaultDir(Param: string): string;
var
  InstallDir: string;
begin
  if RegQueryStringValue(HKCU, 'Software\LQAUTO', 'InstallDir', InstallDir) and (InstallDir <> '') then
    Result := InstallDir
  else if DirExists('D:\LQAUTO') then
    Result := 'D:\LQAUTO'
  else
    Result := ExpandConstant('{localappdata}\LQAUTO');
end;

[Registry]
Root: HKCU; Subkey: "Software\LQAUTO"; ValueType: string; ValueName: "InstallDir"; ValueData: "{app}"; Flags: uninsdeletekey
