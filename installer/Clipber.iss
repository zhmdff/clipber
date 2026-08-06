; Clipber — Inno Setup 6 script
#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif

#define MyAppName "Clipber"
#define MyAppExeName "Clipber.exe"
#define MyAppPublisher "Clipber"
#define MyAppURL "https://github.com/local/Clipber"
#define MyAppId "{{A7C3E9F1-4B2D-4E8A-9C1F-6D5E8A2B3C4D}"
#define MyStartupValueName "ClipboardVault"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=Clipber-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &Desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked
Name: "startup"; Description: "Launch {#MyAppName} at Windows &startup"; GroupDescription: "Startup:"; Flags: checkedonce
Name: "launchafter"; Description: "Launch {#MyAppName} after installation"; GroupDescription: "After install:"; Flags: checkedonce

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Per-user install → HKCU
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; \
    ValueType: string; ValueName: "{#MyStartupValueName}"; ValueData: """{app}\{#MyAppExeName}"""; \
    Flags: uninsdeletevalue; Tasks: startup; Check: not IsAdminInstallMode
; All-users install → HKLM
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; \
    ValueType: string; ValueName: "{#MyStartupValueName}"; ValueData: """{app}\{#MyAppExeName}"""; \
    Flags: uninsdeletevalue; Tasks: startup; Check: IsAdminInstallMode

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; \
    Flags: nowait postinstall skipifsilent; Tasks: launchafter

[Code]
procedure CurPageChanged(CurPageID: Integer);
var
  CurrentDir, PerUserDefault, AllUsersDefault: String;
begin
  { Sync default dir when mode changes, but keep a user-chosen custom path }
  if CurPageID = wpSelectDir then
  begin
    CurrentDir := WizardForm.DirEdit.Text;
    PerUserDefault := ExpandConstant('{localappdata}\Programs\{#MyAppName}');
    AllUsersDefault := ExpandConstant('{autopf}\{#MyAppName}');
    if IsAdminInstallMode then
    begin
      if (CurrentDir = '') or (CurrentDir = PerUserDefault) then
        WizardForm.DirEdit.Text := AllUsersDefault;
    end
    else
    begin
      if (CurrentDir = '') or (CurrentDir = AllUsersDefault) then
        WizardForm.DirEdit.Text := PerUserDefault;
    end;
  end;
end;
