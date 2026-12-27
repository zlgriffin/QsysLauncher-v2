; Inno Setup script for the C# Q-SYS Launcher.
; Build the app first (dotnet build -c Release), then compile this script with Inno Setup 6.
; All paths are relative to this file, so it works from any clone of the repository.

#define MyAppName "Q-SYS Launcher"
#define MyAppVersion "2.0.1"
#define MyAppPublisher "LiskoLabs"
#define MyAppExeName "QSysLauncher.exe"
#define MyAppAssocName "Q-SYS Design File"
#define MyAppAssocExt ".qsys"
#define MyAppAssocKey "QSysLauncher.Design"
#define BuildDir "..\src\QSysLauncher\bin\Release\net48"

[Setup]
; A new AppId: this installs alongside, not over, the older Python and Tauri launchers
AppId={{61799BA6-E57F-4DD4-A715-5A83B915BA2A}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DisableProgramGroupPage=yes
; Registers the .qsys association and tells Explorer to refresh it
ChangesAssociations=yes
; Lets the user choose between installing for everyone or just themselves
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=Output
OutputBaseFilename=QSysLauncher-Setup-{#MyAppVersion}
SetupIconFile=..\src\QSysLauncher\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#BuildDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\{#MyAppExeName}.config"; DestDir: "{app}"; Flags: ignoreversion

[Registry]
; Offer the launcher for .qsys files and describe how to open them with it
Root: HKA; Subkey: "Software\Classes\{#MyAppAssocExt}\OpenWithProgids"; ValueType: string; ValueName: "{#MyAppAssocKey}"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\{#MyAppAssocKey}"; ValueType: string; ValueName: ""; ValueData: "{#MyAppAssocName}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\{#MyAppAssocKey}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName},0"
Root: HKA; Subkey: "Software\Classes\{#MyAppAssocKey}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: "{#MyAppAssocExt}"; ValueData: ""; Flags: uninsdeletekey

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
