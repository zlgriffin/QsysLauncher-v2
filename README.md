# Q-SYS Launcher v2

A small Windows launcher for QSC Q-SYS Designer. Open a `.qsys` design file and it picks
the installed Designer version the design was saved with, or lets you choose another.

<p align="center">
  <img src="docs/screenshot.png" alt="Q-SYS Launcher showing a design file and the installed Designer versions" width="430" />
</p>

> [!NOTE]
> **Built with AI.** Most of the code in this repository was written by an AI assistant
> (Claude, by Anthropic) working under the direction of the repository owner, who reviewed
> and tried the result. It has automated tests and was checked against Q-SYS Designer 9.13
> and 10.5 on one Windows 11 machine. It has not been tested on other machines or Designer
> versions, and the installer script has not been built yet. Please read the code and try
> it yourself before relying on it.

## Features

- **Finds your Designer versions** from the Windows installed-programs list, wherever
  they were installed, with the `Program Files\QSC` folders as a fallback
- **Matches the design file** by reading the Designer version from the file's header and
  selecting the install with the same major and minor version (a 9.1 file matches
  Designer 9.1, not 9.10 or 9.13)
- **Keyboard friendly**: arrow keys to choose, Enter to launch, Escape to cancel
- **Dark and light themes**: dark by default, with a toggle that remembers your choice
- **High DPI support**
- **Nothing else to install**: one small executable that runs on the .NET Framework 4.8
  included with Windows 10 and 11

## Using it

Run `QSysLauncher.exe`, or open a `.qsys` file with it. The version matching the design is
already selected.

| Action | Result |
|---|---|
| Click a version | Launches it |
| Up / Down | Moves the selection |
| Enter, or the Launch button | Launches the selected version |
| Escape, or the Cancel button | Closes without launching |
| Sun / moon button (top right) | Switches between the dark and light themes |

To have design files open in the launcher, right-click a `.qsys` file, choose
**Open with > Choose another app**, pick `QSysLauncher.exe` and select **Always**.

The theme choice is stored in the registry under `HKEY_CURRENT_USER\Software\QSysLauncher`.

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
the script; the installer is written to `installer\Output`. This script is untested.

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

## Designer download links

[docs/designer-downloads.md](docs/designer-downloads.md) is a backup of every Q-SYS Designer
installer link on QSC's public download and archive pages. The files themselves are hosted by QSC.

## History

This is a C# rewrite of the earlier Python and Tauri versions of
[QSC-QSYS-Launcher](https://github.com/zlgriffin/QSC-QSYS-Launcher).

## License

GNU General Public License v3.0. See [LICENSE](LICENSE).

---

*QSC and Q-SYS are trademarks of QSC, LLC. This project is not affiliated with or endorsed by QSC.*
