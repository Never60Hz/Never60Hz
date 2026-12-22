# Never60Hz

**Is your 240 Hz monitor quietly running at 60?** Never60Hz is a small Windows app that shows the refresh rate of every monitor and turns red if one gets set back to a lower rate than it should be running at. It also keeps an eye on temperatures, fan speeds, memory, network speed, and mouse and headset battery.

It only shows you what's going on, and never changes your PC's settings.

### [Download Never60Hz 1.0](https://github.com/Never60Hz/Never60Hz/releases/latest)

Free and open source. Works on 64-bit Windows 11, and on Windows 10 with .NET Framework 4.8.

![The full and the compact window, with example readings. The second monitor is red because it runs at 60 Hz instead of 100.](docs/screenshot.png)

## What it shows

| | What you see |
|---|---|
| **Monitors** | Refresh rate, checked against your monitor's maximum or a rate you pick. It can also check resolution, HDR and G-Sync. |
| **Graphics card and processor** | Temperature and usage, with warning limits you can change |
| **Memory** | How much is in use, its speed and its temperature |
| **Fans** | Fan speeds, with a warning if a fan stops while things are warm. Hidden until you turn it on. |
| **Network** | Live download and upload speed with a 30-second graph. Turns red if your internet drops. |
| **Mouse and headset** | Battery level for many wireless models |

Switch between a full and a compact window. You can rename, reorder or hide anything in the list, make the window see-through, and press Ctrl + Alt + H to show or hide it, even in a game.

## Before you install

- **Windows may show a blue "Windows protected your PC" box.** That's because Never60Hz is new and isn't signed with a paid certificate. If you downloaded it from this page and want to continue, click **More info**, then **Run anyway**. Windows will then ask for permission and say "Unknown publisher", for the same reason.
- **Some readings need a driver.** Processor temperature, RAM temperature and case fan speeds need [PawnIO](https://pawnio.eu), a free, signed driver by namazso. It's optional: the installer leaves it out unless you tick the box, and everything else works without it. If you add it, the app asks whether to show those readings each time you open it.
- **It starts with Windows unless you untick that box.** It opens as a small window, and you can change this later in the settings.

**Check your download (optional).** Open PowerShell in your download folder, run this, and compare the result with the SHA-256 on the download page:

```powershell
Get-FileHash .\Never60Hz-Setup-1.0.exe
```

## What it sends

- **A small ping every 5 seconds**, to notice when your internet drops. It goes to Cloudflare (1.1.1.1), and to Google (8.8.8.8) and your router if that fails. You can turn this off in the settings.
- **Update checks with GitHub**, only when you click **Check for updates** or **Download and install**.

That's all. No accounts, no ads, no tracking.

## Known limits

- Version 1.0 was tested on Windows Server 2022 and 2025. Every PC is different, so some readings may be missing on yours.
- Battery levels have mostly been tested with simulated mice and headsets, not real ones. If yours can't be read, it says "Unsupported".
- To report a problem, [open an issue](https://github.com/Never60Hz/Never60Hz/issues). **Settings > About > Copy details** copies your readings so you can paste them in. Check them first, because they include the names and IDs of your devices.

## Uninstall

Open Windows Settings > Apps and remove Never60Hz. You can delete your settings at the same time. If you added PawnIO, it stays, because other programs may use it. You can remove it from the same list.

## Build it yourself

On Ubuntu 24.04 with the .NET 10 SDK:

```bash
sudo apt install nsis g++-mingw-w64-x86-64 make python3
make -C battery-reader
dotnet build app/PCMonitor.csproj -c Release
bash installer/build.sh app/bin/Release/net48 app/app.ico dist
```

| Folder | What's in it |
|---|---|
| [`app`](app) | the window (C#, WPF) |
| [`app-shared`](app-shared) | name, updates and starting with Windows |
| [`sensors`](sensors) | the small program that reads temperatures and fans with admin rights |
| [`battery-reader`](battery-reader) | mouse and headset batteries (C++) |
| [`installer`](installer) | the installer, and how releases are made |
| [`tests`](tests) | the app's tests, which run on Windows |

## License

Copyright (C) 2026 Never60Hz. Free software under the [GNU General Public License](LICENSE), version 3 or later, with no warranty.

The battery reader builds on [BatteryHub](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor) and the projects behind it ([credits](battery-reader/NOTICE.txt)). Temperatures come from [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) and [PawnIO](https://github.com/namazso/PawnIO). All parts and their licenses are listed in [THIRD-PARTY.txt](installer/licenses/THIRD-PARTY.txt).

Never60Hz isn't connected to the makers of the hardware or software it names.
