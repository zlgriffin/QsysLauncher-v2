; Inno Setup 6 script for Q-SYS Launcher.
;
; Build the app first (dotnet build -c Release), then compile this script:
;   iscc installer\QSysLauncher.iss
; The release workflow does both and passes the version with /DMyAppVersion=x.y.z.
; All paths are relative to this file, so it works from any clone of the repository.
;
; Installing: per user, no administrator prompt, and .qsys files open with the launcher.
; Updating:   run a newer setup; it has the same AppId, so it replaces the installed copy.
; Removing:   Settings > Apps > Installed apps > Q-SYS Launcher > Uninstall.

#define MyAppName "Q-SYS Launcher"
#define MyAppPublisher "GriffinLabs"
#define MyAppUrl "https://github.com/zlgriffin/QsysLauncher-v2"
#define MyAppExeName "QSysLauncher.exe"
#define MyAppAssocName "Q-SYS Design File"
#define MyAppAssocExt ".qsys"
#define MyAppAssocKey "QSysLauncher.Design"
#define BuildDir "..\src\QSysLauncher\bin\Release\net48"

; Without a version on the command line, use the one stamped on the built program
#ifndef MyAppVersion
  #define MyAppVersion GetVersionNumbersString(AddBackslash(SourcePath) + BuildDir + "\" + MyAppExeName)
#endif

[Setup]
; Never change the AppId: it is how a newer setup finds the installed copy to update
AppId={{61799BA6-E57F-4DD4-A715-5A83B915BA2A}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppUrl}
AppSupportURL={#MyAppUrl}/issues
AppUpdatesURL={#MyAppUrl}/releases/latest
VersionInfoVersion={#MyAppVersion}
; Installs for the current user only, so no administrator prompt is needed. It also means
; the file association lives in the user's part of the registry, where a later Q-SYS
; Designer install does not overwrite it and where removing it gives .qsys files back to
; Designer.
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#MyAppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
; An update goes where the app already is, with the choices made the first time
UsePreviousAppDir=yes
UsePreviousTasks=yes
; A running launcher is closed so its files can be replaced
CloseApplications=yes
RestartApplications=no
; Tells Explorer that the .qsys association changed
ChangesAssociations=yes
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=Output
OutputBaseFilename=QSysLauncher-Setup-{#MyAppVersion}
SetupIconFile=..\src\QSysLauncher\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
LicenseFile=..\LICENSE
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "associate"; Description: "Open .qsys design files with {#MyAppName}"; GroupDescription: "File association:"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#BuildDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\{#MyAppExeName}.config"; DestDir: "{app}"; Flags: ignoreversion
; The browser component behind the QSC sign-in window
Source: "{#BuildDir}\Microsoft.Web.WebView2.Core.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\Microsoft.Web.WebView2.WinForms.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\runtimes\*"; DestDir: "{app}\runtimes"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Registry]
; What a .qsys file is when the launcher opens it, and how to open it
Root: HKCU; Subkey: "Software\Classes\{#MyAppAssocKey}"; ValueType: string; ValueName: ""; ValueData: "{#MyAppAssocName}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\{#MyAppAssocKey}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName},0"
Root: HKCU; Subkey: "Software\Classes\{#MyAppAssocKey}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""
; Lists the launcher under "Open with" for .qsys files
Root: HKCU; Subkey: "Software\Classes\{#MyAppAssocExt}\OpenWithProgids"; ValueType: string; ValueName: "{#MyAppAssocKey}"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#MyAppName}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: "{#MyAppAssocExt}"; ValueData: ""
; Makes the launcher what a double-click on a .qsys file opens. This value sits in front of
; the one Q-SYS Designer writes for all users; removing it on uninstall puts Designer back.
Root: HKCU; Subkey: "Software\Classes\{#MyAppAssocExt}"; ValueType: string; ValueName: ""; ValueData: "{#MyAppAssocKey}"; Flags: uninsdeletevalue uninsdeletekeyifempty; Tasks: associate
; The launcher's own settings (the chosen theme) go when it is uninstalled
Root: HKCU; Subkey: "Software\QSysLauncher"; Flags: dontcreatekey uninsdeletekey

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent unchecked

[UninstallDelete]
; The saved QSC sign-in, and any downloads and unpacked installers the launcher kept
Type: filesandordirs; Name: "{localappdata}\QSysLauncher"
