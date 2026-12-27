# Q-SYS Launcher (C#)

A small Windows app that opens a Q-SYS design file (`.qsys`) in the matching installed
version of Q-SYS Designer. It replaces the earlier Python and Tauri launchers.

It targets .NET Framework 4.8, which ships with Windows 10 and 11, so the built
`QSysLauncher.exe` runs with nothing else installed.

## What it does

- Lists every installed Q-SYS Designer, oldest first. Versions come from the Windows
  installed-programs list, with the `Program Files\QSC` folders as a fallback.
- Reads the Designer version a design was saved with from the file's header.
- Selects the Designer whose major and minor version match the file (a 9.1 file matches
  Designer 9.1, not 9.10 or 9.13).
- Launches the chosen Designer with the file, then exits.

## Using it

| Action | Result |
|---|---|
| Click a version | Launches it |
| Up / Down | Moves the selection |
| Enter, or the Launch button | Launches the selected version |
| Escape, or the Cancel button | Closes without launching |
| Sun / moon button (top right) | Switches between the dark and light themes |

The window opens in the dark theme by default. Switching theme is remembered for next time
(in the registry under `HKEY_CURRENT_USER\Software\QSysLauncher`).

Command line: `QSysLauncher.exe [design.qsys]`, `--file <path>` or `--file=<path>`.

## Building and testing

Requires the [.NET SDK](https://dotnet.microsoft.com/download) (built and tested with .NET SDK 10).

```
dotnet build -c Release
dotnet test -c Release
```

The app is written to `src\QSysLauncher\bin\Release\net48\QSysLauncher.exe`.

## Installer

`installer\QSysLauncher.iss` is an [Inno Setup 6](https://jrsoftware.org/isinfo.php) script
that installs the app and registers it for `.qsys` files. Build the app first, then compile
the script; the installer is written to `installer\Output`.

## Layout

| Path | Contents |
|---|---|
| `src/QSysLauncher/MainForm.cs` | The window |
| `src/QSysLauncher/Theme.cs` | Dark and light colours, and the saved theme choice |
| `src/QSysLauncher/ThemedControls.cs` | The custom-drawn buttons, cards and version list |
| `src/QSysLauncher/DesignerLocator.cs` | Finds installed Designer versions |
| `src/QSysLauncher/DesignFile.cs` | Reads the version from a design file |
| `src/QSysLauncher/VersionMatcher.cs` | Matches a file to an installed version |
| `src/QSysLauncher/CommandLine.cs` | Finds the design file in the arguments |
| `src/QSysLauncher/DesignerLauncher.cs` | Starts Designer |
| `tests/QSysLauncher.Tests` | Unit tests, including tests that drive the window |
