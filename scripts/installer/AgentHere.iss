#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef AppPublisher
  #define AppPublisher "TheoChen"
#endif
#ifndef CertificateSubject
  #define CertificateSubject "CN=TheoChen"
#endif
; SHA-1 thumbprint of the certificate that signed AgentHere.msix (and this installer); passed by package-release.ps1.
#ifndef SignerThumbprint
  #define SignerThumbprint ""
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
Name: "contextmenu"; Description: "Add ""Ask Agent Here"" to the File Explorer context menu"; GroupDescription: "Additional options:"
Name: "autostart"; Description: "Launch AgentHere in the background at Windows startup"; GroupDescription: "Additional options:"
Name: "sendto"; Description: "Add AgentHere to the File Explorer ""Send to"" menu"; GroupDescription: "Additional options:"; Flags: unchecked

[Files]
Source: "{#StagingDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs restartreplace

[Icons]
Name: "{autoprograms}\AgentHere"; Filename: "{app}\AgentHere.Desktop.exe"

[Run]
#if SignerThumbprint != ""
; Drops package certificates left by earlier releases (each 1.0.x build had its own), then imports the current one if missing.
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command ""$store = 'Cert:\LocalMachine\TrustedPeople'; $thumbprint = '{#SignerThumbprint}'; Get-ChildItem -LiteralPath $store | Where-Object {{ $_.Subject -eq '{#CertificateSubject}' -and $_.Thumbprint -ne $thumbprint } | Remove-Item -Force; if (-not (Test-Path -LiteralPath (Join-Path $store $thumbprint))) {{ Import-Certificate -FilePath '{app}\AgentHere.cer' -CertStoreLocation $store | Out-Null }"""; StatusMsg: "Installing package signing certificate..."; Flags: runhidden waituntilterminated; MinVersion: 10.0.22000
#else
Filename: "{sys}\certutil.exe"; Parameters: "-addstore TrustedPeople ""{app}\AgentHere.cer"""; StatusMsg: "Installing package signing certificate..."; Flags: runhidden waituntilterminated; MinVersion: 10.0.22000
#endif
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--register-explorer"; Tasks: contextmenu and not autostart; StatusMsg: "Registering File Explorer context menu..."; Flags: runhidden waituntilterminated runasoriginaluser; Check: not IsRelaunchRequested
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--register-explorer --enable-autostart"; Tasks: contextmenu and autostart; StatusMsg: "Registering File Explorer context menu..."; Flags: runhidden waituntilterminated runasoriginaluser; Check: not IsRelaunchRequested
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--sync-cli-alias"; Tasks: not contextmenu and not autostart; StatusMsg: "Configuring agenthere command..."; Flags: runhidden waituntilterminated runasoriginaluser; Check: not IsRelaunchRequested
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--sync-cli-alias --enable-autostart"; Tasks: not contextmenu and autostart; StatusMsg: "Configuring AgentHere..."; Flags: runhidden waituntilterminated runasoriginaluser; Check: not IsRelaunchRequested
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--enable-send-to"; Tasks: sendto; StatusMsg: "Adding AgentHere to the Send to menu..."; Flags: runhidden waituntilterminated runasoriginaluser; Check: not IsRelaunchRequested
; In-app silent updates preserve the user's current context menu state: refresh if registered, otherwise keep the CLI alias synced.
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--refresh-explorer"; StatusMsg: "Updating File Explorer integration..."; Flags: runhidden waituntilterminated runasoriginaluser; Check: IsRelaunchRequested
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--welcome"; Description: "Launch AgentHere"; Flags: nowait postinstall skipifsilent runasoriginaluser
; In-app updates run the installer silently with /AGENTHERE_RELAUNCH, where the postinstall entry above is skipped.
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--background --after-update"; Flags: nowait runasoriginaluser; Check: IsRelaunchRequested

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM AgentHere.Desktop.exe"; Flags: runhidden waituntilterminated; RunOnceId: "KillAgentHere"
Filename: "{app}\AgentHere.Desktop.exe"; Parameters: "--unregister-explorer"; Flags: runhidden waituntilterminated; RunOnceId: "UnregisterAgentHere"
#if SignerThumbprint != ""
Filename: "{sys}\certutil.exe"; Parameters: "-delstore TrustedPeople {#SignerThumbprint}"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveAgentHereCertificate"; MinVersion: 10.0.22000
#endif

[Code]
function IsRelaunchRequested: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
  begin
    if CompareText(ParamStr(I), '/AGENTHERE_RELAUNCH') = 0 then
    begin
      Result := True;
      Exit;
    end;
  end;
end;
