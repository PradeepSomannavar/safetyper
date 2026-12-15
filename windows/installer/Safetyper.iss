#ifndef AppVersion
  #error Define AppVersion when compiling the installer.
#endif
#ifndef PublishDir
  #error Define PublishDir when compiling the installer.
#endif
#ifndef ArtifactDir
  #error Define ArtifactDir when compiling the installer.
#endif

#ifdef SmokeTest
  #define SafetyperId "Safetyper.Windows.InstallerSmoke"
  #define SafetyperName "Safetyper installer test"
#else
  #define SafetyperId "Safetyper.Windows"
  #define SafetyperName "Safetyper"
#endif

[Setup]
AppId={#SafetyperId}
AppName={#SafetyperName}
AppVersion={#AppVersion}
AppPublisher=Safetyper
AppPublisherURL=https://safetyper.vercel.app
AppSupportURL=https://github.com/PradeepSomannavar/safetyper
DefaultDirName={localappdata}\Programs\{#SafetyperName}
DefaultGroupName={#SafetyperName}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
CloseApplications=force
CloseApplicationsFilter=Safetyper.Windows.exe
RestartApplications=no
UninstallDisplayIcon={app}\Safetyper.Windows.exe
SetupIconFile=..\assets\Safetyper.ico
OutputDir={#ArtifactDir}
OutputBaseFilename=Safetyper-Setup-{#AppVersion}-win-x64
VersionInfoVersion={#AppVersion}
#ifdef SmokeTest
Compression=none
#else
Compression=lzma2/fast
#endif
SolidCompression=yes
WizardStyle=modern

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\NOTICE"; DestDir: "{app}"; Flags: ignoreversion

#ifndef SmokeTest
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"
Name: "startup"; Description: "Start Safetyper when I sign in"; Flags: unchecked

[InstallDelete]
Type: files; Name: "{userstartup}\Safetyper.lnk"; Check: not WizardIsTaskSelected('startup')

[Icons]
Name: "{userprograms}\Safetyper"; Filename: "{app}\Safetyper.Windows.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Safetyper"; Filename: "{app}\Safetyper.Windows.exe"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{userstartup}\Safetyper"; Filename: "{app}\Safetyper.Windows.exe"; WorkingDir: "{app}"; Tasks: startup

[Run]
Filename: "{app}\Safetyper.Windows.exe"; Description: "Open Safetyper"; Flags: nowait postinstall skipifsilent

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM Safetyper.Windows.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := '';
end;
#endif
