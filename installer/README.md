# Installer

`bash build.sh <app build folder> <app.ico> <output folder>` makes `Never60Hz-Setup-<version>.exe`. It needs `nsis`.

- Names and GitHub page: `../app-shared/AppInfo.cs`. Version: `<Version>` in `../app/PCMonitor.csproj`. Nothing else to change.
- Installs to `Program Files\Never60Hz` with no folder choice. Other programs can't change its files there. The app runs without admin rights. Only `Never60HzSensors.exe` gets them, after Windows asks.
- Settings are in `%APPDATA%\Never60Hz`. Installing and updating never touch them. Uninstalling removes them only if the person ticks the box.
- `/S` installs silently, with starting with Windows on. An update keeps that as it was. Add `/DRIVER` to install the PawnIO driver too, also silently.
- The PawnIO box starts unticked. If someone ticks it, PawnIO's own installer opens in plain view.
- PawnIO: the official 2.2.0 installer, checked by SHA-256. Its own text says it "can be redistributed unmodified". The driver is GPL-2.0-or-later, so its licence and source are in `licenses/`. An existing PawnIO is left alone, and it stays after uninstall.
- Exit codes: 0 done, 1 cancelled, 2 app still running or files locked, 3 unsupported Windows or .NET.
- Pictures: `side/make.sh` redraws the side picture (welcome and finish pages) and the corner logo (all other pages), one of each per display scale. The logo and the icons come from `../app/art`.

## Before you install

`before-you-install.txt` is the text that opens each GitHub release. `python3 before_you_install.py "<name>" <owner/repo>` prints it. The installer itself has no such page.

## Releasing

The repository's top folder is this one's parent, so `.github/workflows/release.yml` finds `app/`, `app-shared/`, `battery-reader/` and `installer/`.

1. Set `Repo` in `app-shared/AppInfo.cs` once, to `owner/name`.
2. Raise `<Version>` in `app/PCMonitor.csproj` and `sensors/Sensors.csproj`. Write it as `1.0` or `1.0.1`, never `1.0.0`.
3. On GitHub, open Actions > Release > Run workflow. GitHub builds the installer and puts it with its `.sha256` file in a draft release that only you can see.
4. Check the draft, then publish it. From then on the app offers that version to everyone. Pushing code or a tag never starts a release.

The app's update button downloads that installer from the release page, compares the checksum and only then opens it. The checksum catches a damaged or altered download. It does not help if someone takes over the GitHub account, because they could replace both files. Use two-factor login. Signing the installer would add protection.
