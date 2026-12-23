# Never60Hz help

[Download Never60Hz 1.1](https://github.com/Never60Hz/Never60Hz/releases/download/v1.1/Never60Hz-Setup-1.1.exe) for 64-bit Intel and AMD PCs with Windows 11 or 10.

## Installer options


- **Start with Windows** is on. Never60Hz opens as a small window when you sign in. You can change this later in its settings.
- **PawnIO driver** is off. You only need it for processor temperature, RAM temperature and case fan speeds. [PawnIO](https://pawnio.eu) is a free, signed driver by namazso. If you add it, Never60Hz asks whether to show those readings each time you open it. You can add it later by running the installer again.

## Warnings you may see

Never60Hz is new and isn't signed with a paid certificate, so Windows and browsers don't recognize it yet. Only download it from github.com/Never60Hz/Never60Hz.

| What you see | What to do |
|---|---|
| Your browser says the file **isn't commonly downloaded** | This is normal for a new app. To continue, open your browser's downloads list, find the file and choose **Keep**. In Edge, that's under the **...** next to the file, then **Show more** and **Keep anyway**. |
| A blue box says **Windows protected your PC** | This is normal for an unsigned app. To continue, click **More info**, then **Run anyway**. |
| A warning says the file is **dangerous**, or names a **virus**, **malware** or a **threat** | **Stop, and don't install it.** Please [report it](https://github.com/Never60Hz/Never60Hz/issues) with the exact words of the warning. |
| **Smart App Control** blocked the app | Some Windows 11 PCs have this turned on, and it has no "run anyway" for a single app. Never60Hz may not install on that PC. We don't recommend turning off Smart App Control just for this. |

<details>
<summary>Optional: check that your download is the original file</summary>

Open PowerShell in your Downloads folder and run:

```powershell
Get-FileHash .\Never60Hz-Setup-1.1.exe
```

The result should be `08e4bfac33360700d3a5fb7fcaa6f3897da0497cc5f206f745bfc89af263ef33`. Capital letters don't matter.

</details>

## If something doesn't work

- **You got a folder full of code.** That's the source code, not the app. Use the download button on the [front page](../README.md).
- **The window is gone.** Look for the Never60Hz icon near the clock. It may be behind the small **^** arrow. Click it to bring the window back. If it isn't there, open Never60Hz from the Start menu.
- **It says it needs .NET Framework 4.8.** Run Windows Update, then open the installer again.
- **Something else?** [Open an issue](https://github.com/Never60Hz/Never60Hz/issues) and say what you saw. You need a free GitHub account for that.

## Updating

In Never60Hz, open **Settings > About** and click **Check for updates**. You can also download the newest installer here and run it. Your settings are kept.

## What it shows

| | What you see |
|---|---|
| **Monitors** | Refresh rate, checked against your monitor's maximum or a rate you pick. It can also check resolution, HDR and G-Sync, and it warns you if a monitor is plugged into the motherboard instead of the graphics card. |
| **Graphics card and processor** | Temperature and usage, with warning limits you can change |
| **Memory** | How much is in use, its speed and its temperature |
| **Fans** | Fan speeds, with a warning if a fan stops while things are warm. Hidden until you turn it on. |
| **Network** | Live download and upload speed with a 30-second graph. Turns red if your internet drops. |
| **Mouse and headset** | Battery level for many wireless models, and left and right for AirPods |

Switch between a full and a compact window, in dark or light mode. You can rename, reorder or hide anything in the list, make the window see-through, and press Ctrl + Alt + H to show or hide it, even in a game.

## What it sends

- **A small ping every 5 seconds**, to notice when your internet drops. It goes to Cloudflare (1.1.1.1), and to Google (8.8.8.8) and your router if that fails. You can turn this off in the settings.
- **Update checks with GitHub**, only when you click **Check for updates** or **Download and install**.

That's all. No accounts, no ads, no tracking. For AirPods, it only listens to the battery levels they send out over Bluetooth.

## Known limits

- Version 1.1 was tried on Windows Server 2022 and 2025 and on one home PC. Every PC is different, so some readings may be missing on yours.
- Battery levels have mostly been tested with simulated mice and headsets, not real ones. If yours can't be read, it says "Unsupported".
- The wrong port warning has only been tested with simulated monitors. It works on desktops with a graphics card and Windows 11, or Windows 10 version 2004 or newer.
- AirPods report their battery in steps of 10%. If another pair of the same model is close by, the row may say "N/A".
- To report a problem, [open an issue](https://github.com/Never60Hz/Never60Hz/issues). **Settings > About > Copy details** copies your readings so you can paste them in. Check them first, because they include the names and IDs of your devices.

## Uninstall

1. Open Windows **Settings > Apps > Installed apps** (**Apps & features** on Windows 10).
2. Find **Never60Hz** and choose **Uninstall**. On Windows 11, that's under the three dots.
3. Tick **Also delete my settings** if you want those gone too.

If you added PawnIO, it stays, because other programs may use it. You can remove it from the same list.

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
| [`app`](../app) | the window (C#, WPF) |
| [`app-shared`](../app-shared) | name, updates and starting with Windows |
| [`sensors`](../sensors) | the small program that reads temperatures and fans with admin rights |
| [`battery-reader`](../battery-reader) | mouse and headset batteries (C++) |
| [`installer`](../installer) | the installer, and how releases are made |
| [`tests`](../tests) | the app's tests, which run on Windows |
