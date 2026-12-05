#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef AppPublisher
  #define AppPublisher "TheoChen"
#endif
#ifndef StagingDir
  #define StagingDir "..\..\artifacts\release\staging"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\artifacts\release"
#endif
#ifndef IconPath
  #define IconPath "..\..\src\AgentHere.Desktop\Assets\AgentHere.ico"
#endif

[Setup]
AppId={{7E4D92B1-8C35-4A6E-9F14-2B8D6C5E0A93}
AppName=AgentHere
AppVersion={#AppVersion}
AppVerName=AgentHere {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL=https://github.com/Theochenxiyuan/AgentHere
AppSupportURL=https://github.com/Theochenxiyuan/AgentHere/issues
AppUpdatesURL=https://github.com/Theochenxiyuan/AgentHere/releases
VersionInfoVersion={#AppVersion}.0
DefaultDirName={autopf}\AgentHere
DefaultGroupName=AgentHere
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
PrivilegesRequired=admin
OutputDir={#OutputDir}
OutputBaseFilename=AgentHere-Setup-{#AppVersion}-win-x64
SetupIconFile={#IconPath}
UninstallDisplayIcon={app}\AgentHere.Desktop.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter=AgentHere.Desktop.exe,AgentHere.Shim.exe
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "autostart"; Description: "Launch AgentHere in the background at Windows startup"; GroupDescription: "Additional options:"

[Files]
Source: "{#StagingDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs restartreplace

[Icons]
Name: "{autoprograms}\AgentHere"; Filename: "{app}\AgentHere.Desktop.exe"

[Run]
Filename: "{sys}\certutil.exe"; Parameters: "-addstore TrustedPeople ""{app}\AgentHere.cer"""; StatusMsg: "Installing package signing certificate..."; Flags: runhidden waituntilterminated; MinVersion: 10.0.22000
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--register-explorer"; Tasks: not autostart; StatusMsg: "Registering File Explorer context menu..."; Flags: runhidden waituntilterminated runasoriginaluser
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--register-explorer --enable-autostart"; Tasks: autostart; StatusMsg: "Registering File Explorer context menu..."; Flags: runhidden waituntilterminated runasoriginaluser
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--background"; Description: "Launch AgentHere in the background"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM AgentHere.Desktop.exe"; Flags: runhidden waituntilterminated; RunOnceId: "KillAgentHere"
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--unregister-explorer"; Flags: runhidden waituntilterminated runasoriginaluser; RunOnceId: "UnregisterAgentHere"
