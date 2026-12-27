## What's new

- **Download other Designer versions from the launcher.** The new **Download…** button lists
  the Q-SYS Designer versions on QSC's download and archive pages that you do not have
  installed. Choose one, sign in to QSC in the window that opens, and the launcher downloads
  the installer, unpacks it and starts it.
- The sign-in window shows QSC's own sign-in page; the launcher never sees your password. It
  can save your sign-in for next time. To use a password manager extension, choose
  **Use my browser** instead and the download goes through your own browser.
- Only an installer with a valid QSC signature is started automatically.
- The repository now keeps a list of QSC's installer links, refreshed weekly, in
  `docs/designer-downloads.md`.

The download feature is new and unofficial. It depends on QSC's website and may stop working
if that changes. It has had limited testing; please report problems.

## Download and use

Download **`QSysLauncher-<version>.zip`**, unzip it anywhere and run `QSysLauncher.exe`. Keep
the files together: the sign-in window needs the ones that come with it.

`QSysLauncher.exe` on its own also works for launching Designer. Without the other files,
downloads go through your default browser instead of the sign-in window.

To open design files with it, right-click a `.qsys` file, choose
**Open with > Choose another app**, pick `QSysLauncher.exe` and select **Always**.

## Good to know

- The executable is not code-signed, so Windows SmartScreen may warn the first time you run it.
- There is no installer in this release.
- Most of the code was written by an AI assistant (Claude) under the direction of the
  repository owner. It was checked against Q-SYS Designer 9.13 and 10.5 on one Windows 11
  machine and has not been tested on other machines or Designer versions.
