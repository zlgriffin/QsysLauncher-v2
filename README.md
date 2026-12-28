# Q-SYS Launcher v2

A small Windows launcher for QSC Q-SYS Designer. Open a `.qsys` design file and it picks
the installed Designer version the design was saved with, or lets you choose another.

<p align="center">
  <img src="docs/screenshot.png" alt="Q-SYS Launcher showing a design file and the installed Designer versions" width="430" />
</p>

> [!NOTE]
> **Built with AI.** Most of the code in this repository was written by an AI assistant
> (Claude, by Anthropic). It has automated tests but limited real-world testing: only a couple
> of Q-SYS Designer versions were tried, the download feature has had little testing, and the
> installer is new. Please read the code and try it yourself before relying
> on it.

## Features

- **Finds your Designer versions** from the Windows installed-programs list, wherever
  they were installed, with the `Program Files\QSC` folders as a fallback
- **Matches the design file** by reading the Designer version from the file's header and
  selecting the install with the same major and minor version (a 9.1 file matches
  Designer 9.1, not 9.10 or 9.13)
- **Downloads other versions**: lists the Designer versions QSC offers that you do not have,
  signs you in to QSC in a window inside the launcher, downloads the installer and starts it
- **Keyboard friendly**: arrow keys to choose, Enter to launch, Escape to cancel
- **Dark and light themes**: dark by default, with a toggle that remembers your choice
- **High DPI support**
- **Nothing else to install**: a small program that runs on the .NET Framework 4.8 included
  with Windows 10 and 11

## Installing, updating and removing

Download **`QSysLauncher-Setup-<version>.exe`** from the
[latest release](https://github.com/zlgriffin/QsysLauncher-v2/releases/latest) and run it.

- **Install:** it installs for your Windows account only, so it does not ask for an
  administrator. With **Open .qsys design files with Q-SYS Launcher** ticked (the default),
  double-clicking a design file opens the launcher. Windows may ask once which app to use;
  choose Q-SYS Launcher and **Always**.
- **Update:** download and run the newer setup. It replaces the installed copy and keeps your
  settings and QSC sign-in.
- **Remove:** **Settings > Apps > Installed apps > Q-SYS Launcher > Uninstall**. This also
  removes the saved QSC sign-in and any downloads the launcher kept, and `.qsys` files go back
  to opening in Q-SYS Designer.

The setup is not code-signed, so Windows SmartScreen may warn the first time you run it.

If you would rather not install anything, the release also has a zip: unzip it anywhere and
run `QSysLauncher.exe`.

## Using it

Run Q-SYS Launcher from the Start menu, or open a `.qsys` file with it. The version matching the design is
already selected.

| Action | Result |
|---|---|
| Click a version | Launches it |
| Up / Down | Moves the selection |
| Enter, or the Launch button | Launches the selected version |
| Escape, or the Cancel button | Closes without launching |
| Sun / moon button (top right) | Switches between the dark and light themes |

If you use the zip instead of the setup, right-click a `.qsys` file, choose
**Open with > Choose another app**, pick `QSysLauncher.exe` and select **Always** to have
design files open in the launcher.

## Downloading other Designer versions

**Download…** (bottom left) lists the Q-SYS Designer versions on QSC's download and archive
pages that are not installed. If you opened a design file, the newest version matching it is
already selected.

1. Choose a version and select **Download**.
2. A window shows QSC's own sign-in page. Sign in with your QSC account. The launcher never
   sees your password; QSC's page does the download and the launcher receives the file.
3. The list gives way to a status screen showing the three steps (download, unpack, install)
   and the progress of the current one.
4. The launcher unpacks the download and runs QSC's Designer installer silently, after Windows
   asks you to approve it. It only runs an installer that carries a valid QSC signature;
   anything else is left in its folder for you to look at. The other installers in QSC's zip
   (Administrator, UCI Viewer, Control for MTR) are not run.
5. When the installer finishes, the window closes and the new version appears in the list.

If the installer zip for a version is already in your Downloads folder, the launcher uses it
instead of downloading again. Installing a newer release of a version you already have (for
example 9.13.3 over 9.13.1) replaces it, as QSC's installer always does.

Things to know:

- The sign-in is remembered in the launcher's own browser profile, in
  `%LOCALAPPDATA%\QSysLauncher\WebView2`, for as long as QSC keeps the session. Delete that
  folder to sign out. Downloads and unpacked installers are kept in
  `%LOCALAPPDATA%\QSysLauncher`.
- **Password managers:** the sign-in window can save and fill in your QSC sign-in itself, the
  way Microsoft Edge does. Browser extensions such as 1Password or Bitwarden do not run inside
  it. To use one, choose **Use my browser** instead of **Download**: the sign-in and download
  then happen in your own browser, and the launcher picks the installer up from your Downloads
  folder.
- The sign-in window needs the WebView2 runtime (part of Windows 11, and usually present on
  Windows 10) and the files that come in the release zip. Without them, the launcher opens
  QSC's link in your default browser instead and picks the installer up from your Downloads
  folder.
- The list of versions comes from [docs/designer-downloads.json](docs/designer-downloads.json)
  in this repository, which is refreshed from QSC's pages every week. This is not an official
  QSC feature and it can stop working if QSC changes its website.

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
that installs the app for the current user and registers it for `.qsys` files. Build the app
first, then compile the script with `iscc installer\QSysLauncher.iss`; the setup is written
to `installer\Output`. The release workflow does this for every release. Run from the
Actions tab instead of by a tag, it publishes nothing and keeps the setup as a build artifact.

Every setup has the same `AppId`, which is how a newer one updates an installed copy.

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
| `src/QSysLauncher/DownloadForm.cs` | The download window |
| `src/QSysLauncher/QscDownloader.cs` | The QSC sign-in window and the download itself |
| `src/QSysLauncher/DownloadCatalog.cs` | The list of versions QSC offers |
| `src/QSysLauncher/InstallerPackage.cs` | Unpacks a download, checks its signature and starts the installer |
| `tools/collect-designer-downloads.ps1` | Collects QSC's installer links into `docs` |
| `tests/QSysLauncher.Tests` | Unit tests, including tests that drive the window |

## Designer download links

[docs/designer-downloads.md](docs/designer-downloads.md) is a backup of every Q-SYS Designer
installer link on QSC's public download and archive pages. The files themselves are hosted by QSC.

## License

GNU General Public License v3.0. See [LICENSE](LICENSE).

---

*QSC and Q-SYS are trademarks of QSC, LLC. This project is not affiliated with or endorsed by QSC.*
