[Setup]
AppId={{AC60AB00-1519-4DB1-8102-C1DF0E991A6A}
AppName=Taskly
AppVersion={#AppVersion}
AppPublisher=Muhammad Zia ul Qamar
AppPublisherURL=https://github.com/buildwithzia/Taskly
DefaultDirName={localappdata}\Programs\Taskly
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.19041
DisableProgramGroupPage=yes
DisableDirPage=yes
UninstallDisplayName=Taskly
UninstallDisplayIcon={app}\Taskly.exe
SetupIconFile=..\src\Taskly\Assets\Taskly.ico
OutputBaseFilename=Taskly-Setup-{#AppVersion}
VersionInfoVersion={#AppVersion}.0
WizardStyle=modern
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Taskly"; Filename: "{app}\Taskly.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Taskly"; Filename: "{app}\Taskly.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\Taskly.exe"; Description: "{cm:LaunchProgram,Taskly}"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

function StartupCommand: String;
begin
  Result := '"' + ExpandConstant('{app}\Taskly.exe') + '" --startup';
end;

// Carry forward only a previously enabled Taskly launch command.
procedure CurStepChanged(CurStep: TSetupStep);
var
  Previous, Suffix: String;
begin
  if CurStep <> ssPostInstall then Exit;
  Suffix := '\Taskly.exe" --startup';
  if RegQueryStringValue(HKCU, RunKey, 'Taskly', Previous) and
     (Copy(Previous, 1, 1) = '"') and
     (CompareText(Copy(Previous, Length(Previous) - Length(Suffix) + 1, Length(Suffix)), Suffix) = 0) then
    RegWriteStringValue(HKCU, RunKey, 'Taskly', StartupCommand);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Current: String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  if RegQueryStringValue(HKCU, RunKey, 'Taskly', Current) and
     (CompareText(Current, StartupCommand) = 0) then
    RegDeleteValue(HKCU, RunKey, 'Taskly');
end;
