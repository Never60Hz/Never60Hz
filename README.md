# Never60Hz

**Is your 240 Hz monitor quietly running at 60?** Never60Hz is a small Windows app that shows the refresh rate of every monitor and turns red if one gets set back to a lower rate than it should be running at. It also keeps an eye on temperatures, fan speeds, memory, network speed, and mouse and headset battery.

It only shows you what's going on, and never changes your PC's settings.

[<img src="docs/download-button.svg" width="520" alt="Download Never60Hz for Windows 10 and 11">](https://github.com/Never60Hz/Never60Hz/releases/download/v1.1/Never60Hz-Setup-1.1.exe)

Free and open source. Windows may say it doesn't recognize the app, because it isn't signed yet. If a warning names a virus, don't install it.

<p><img src="docs/screenshot.png" width="640" alt="The full window, and the compact one in dark and light mode, with example readings. The second monitor is red because it runs at 60 Hz instead of 100."></p>

## Everything at a glance

<table>
  <tr>
    <td width="33%" valign="top"><img src="docs/icons/monitor.svg" width="40" alt=""><br><br><b>Refresh rates</b><br>Turns red when a monitor runs slower than it should, and warns you if it's in the wrong port.</td>
    <td width="33%" valign="top"><img src="docs/icons/temperature.svg" width="40" alt=""><br><br><b>Temperatures and fans</b><br>See how hot your PC is running, with warning limits you can change.</td>
    <td width="33%" valign="top"><img src="docs/icons/network.svg" width="40" alt=""><br><br><b>Internet speed</b><br>Live download and upload speeds, and a clear alert if your connection goes down.</td>
  </tr>
  <tr></tr>
  <tr>
    <td width="33%" valign="top"><img src="docs/icons/battery.svg" width="40" alt=""><br><br><b>Battery levels</b><br>Know when your wireless mouse, headset or AirPods need a charge. Works with many models.</td>
    <td width="33%" valign="top"><img src="docs/icons/window.svg" width="40" alt=""><br><br><b>Fits your desktop</b><br>Full or compact, dark or light. Press Ctrl + Alt + H to show or hide it.</td>
    <td width="33%" valign="top"><img src="docs/icons/private.svg" width="40" alt=""><br><br><b>Private</b><br>No accounts, no ads and no tracking.</td>
  </tr>
</table>

[Help and details](docs/help.md) · [What it sends](docs/help.md#what-it-sends) · [Report a problem](https://github.com/Never60Hz/Never60Hz/issues) · [Build it yourself](docs/help.md#build-it-yourself)

## License

Copyright (C) 2026 Never60Hz. Free software under the [GNU General Public License](LICENSE), version 3 or later, with no warranty.

The battery reader builds on [BatteryHub](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor), [AirPodsDesktop](https://github.com/SpriteOvO/AirPodsDesktop) and the projects behind them ([credits](battery-reader/NOTICE.txt)). Temperatures come from [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) and [PawnIO](https://github.com/namazso/PawnIO). All parts and their licenses are listed in [THIRD-PARTY.txt](installer/licenses/THIRD-PARTY.txt).

Never60Hz isn't connected to the makers of the hardware or software it names.
