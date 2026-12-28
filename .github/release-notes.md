## What's new

- **An installer.** `QSysLauncher-Setup-2.2.0.exe` installs the launcher for your Windows
  account (no administrator prompt), adds it to the Start menu and makes `.qsys` design files
  open with it. Run a newer setup to update; remove it from
  **Settings > Apps > Installed apps**.
- **Downloaded Designer versions now install on their own.** The launcher picks the Designer
  installer out of QSC's download and runs it silently, after Windows asks you to approve it.
- **A status screen while it works.** Once you choose a version, the list gives way to a
  screen showing the three steps (download, unpack, install) and the progress of the current
  one.
- A Designer zip that is already in your Downloads folder is used instead of downloading it
  again.
- After a successful install the launcher tidies up its own download and unpacked files.

## Download and use

Download **`QSysLauncher-Setup-2.2.0.exe`** and run it. Windows may ask once which app should
open `.qsys` files; choose Q-SYS Launcher and **Always**.

Prefer not to install? Download **`QSysLauncher-v2.2.0.zip`**, unzip it anywhere and run
`QSysLauncher.exe`. Keep the files together: the sign-in window needs the ones that come with
it. `QSysLauncher.exe` on its own also works for launching Designer; without the other files,
downloads go through your default browser.

## Good to know

- Nothing here is code-signed, so Windows SmartScreen may warn the first time you run it.
- Installing a newer release of a Designer version you already have (for example 9.13.3 over
  9.13.1) replaces it, as QSC's installer always does.
- The download feature is unofficial. It depends on QSC's website and may stop working if
  that changes.
- Most of the code was written by an AI assistant (Claude). It has automated tests but limited
  real-world testing; the installer and the silent install are new. Please report problems.
