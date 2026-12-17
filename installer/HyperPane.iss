; HyperPane installer script (Inno Setup 6) - Designed by Nadhim Al.riyami
#define AppName "HyperPane"
#define AppVersion "1.3.7"
#define AppAuthor "Nadhim Al.riyami"

[Setup]
AppId={{6C1D0E9B-7B4F-4B55-9E0E-48595045524E}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppAuthor}
AppCopyright=Designed by {#AppAuthor}
VersionInfoCompany={#AppAuthor}
VersionInfoCopyright=Designed by {#AppAuthor}
VersionInfoDescription={#AppName} Setup - Author: {#AppAuthor}
VersionInfoProductName={#AppName}
VersionInfoVersion=1.0.0.0
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=Output
OutputBaseFilename=HyperPane-Setup
SetupIconFile=..\src\app.ico
UninstallDisplayIcon={app}\HyperPane.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
Name: "autostart"; Description: "Start HyperPane with Windows (minimized to the system tray)"; Flags: unchecked

[Files]
Source: "..\HyperPane.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\Restore-Explorer.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\HyperPane"; Filename: "{app}\HyperPane.exe"
Name: "{userdesktop}\HyperPane"; Filename: "{app}\HyperPane.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "HyperPane"; ValueData: """{app}\HyperPane.exe"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\HyperPane.exe"; Description: "Launch HyperPane"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; give folders back to Windows Explorer if HyperPane was set as the default file manager
Filename: "{app}\Restore-Explorer.cmd"; Parameters: "silent"; Flags: runhidden; RunOnceId: "RestoreExplorer"
