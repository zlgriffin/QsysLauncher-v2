First release of the C# rewrite of the Q-SYS Launcher.

## What it does

- Lists the installed Q-SYS Designer versions, found from the Windows installed-programs list
- Reads the Designer version from a `.qsys` design file and selects the matching install
- Arrow keys, Enter and Escape work from the keyboard
- Dark theme by default, with a light theme toggle that remembers your choice

## Download and use

Download `QSysLauncher.exe` (or the zip, which adds the licence and readme) and put it
anywhere. It needs nothing else installed on Windows 10 or 11.

To open design files with it, right-click a `.qsys` file, choose
**Open with > Choose another app**, pick `QSysLauncher.exe` and select **Always**.

## Good to know

- The executable is not code-signed, so Windows SmartScreen may warn the first time you run it.
- There is no installer in this release.
- Most of the code was written by an AI assistant (Claude) under the direction of the
  repository owner. It was checked against Q-SYS Designer 9.13 and 10.5 on one Windows 11
  machine and has not been tested on other machines or Designer versions.
