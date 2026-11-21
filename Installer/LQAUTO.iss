; LQAUTO custom installer
; IMPORTANT:
; This is the installer customers must use when you want drive/folder selection.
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
AppVerName={#MyAppName} {#MyAppVersion}
AppVersion={#MyAppVersion}
VersionInfoVersion={#MyAppVersion}
AppPublisher=LQAUTO
DefaultDirName={code:GetDefaultDir}
DefaultGroupName={#MyAppName}
CreateAppDir=yes
DisableDirPage=no
DisableProgramGroupPage=yes
AlwaysShowDirOnReadyPage=yes
OutputDir=..\Releases
OutputBaseFilename=LQAUTO-Setup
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

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent

[Code]
function GetDefaultDir(Param: string): string;
begin
  if DirExists('D:\') then
    Result := 'D:\LQAUTO'
  else
    Result := ExpandConstant('{localappdata}\LQAUTO');
end;


[Registry]
Root: HKCU; Subkey: "Software\LQAUTO"; ValueType: string; ValueName: "InstallDir"; ValueData: "{app}"; Flags: uninsdeletekey
