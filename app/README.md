# Never60Hz

A small read-only window for refresh rates, temperatures, RAM, network and batteries. C# and WPF on .NET Framework 4.8, which Windows 10 and 11 already have.

    dotnet build -c Release                     # works on Linux and Windows, output in bin/Release/net48
    dotnet build ../tests -c Release            # then run Tests.exe on Windows; exit code 0 means all passed
    Tests.exe read                              # prints what the real readers find on this PC

`battery-reader.exe` is copied in from `../battery-reader/bin`. Build it there first. `Never60HzSensors.exe` is built from `../sensors` along with the app.

| start option | what it does |
|---|---|
| `--startup` | opens in the compact view, with a "Turn on temperatures" button in place of the question |
| `--quit` | closes a running copy and waits for it |
| `--demo` | made-up readings. Add `compact`, `confirmed`, `fans`, `nofans`, `nodriver`, `wrongport`, `frozen`, `ask`, `button`, `light`, `windows` (match Windows) or `scale=1.5` |

`NetHistory.cs` keeps the last 30 seconds of network speed for `NetGraph.cs` to draw. `RowBuilder.cs` holds every rule about what a row says and which color it gets. `Hardware.cs`, `Displays.cs`, `Ports.cs`, `Memory.cs`, `Network.cs` and `BatteryClient.cs` read the PC. Settings are in `%APPDATA%\Never60Hz`.

`Hotkey.cs` asks Windows for one key combination that shows or hides the window (RegisterHotKey, not a keyboard hook, so the app never sees other keys). Ctrl + Alt + H at first, and people can change or remove it in Settings.

`Palette.cs` has the light colors. Everything else names a color by its dark value, in code through `Ui.Hex`, `Ui.Label` or `Ui.Paint` and in XAML as plain `"#7D8699"`, and gets the right one for the theme. A color that is new to the app needs one line in `Palette.cs`.

## Admin rights

The app never has them. Processor temperature, RAM temperature and case fan speeds can't be read without them, so when someone opens the app it asks whether to show those. After a yes, Windows shows its own permission prompt and starts `Never60HzSensors.exe`. That program only sends readings to the app, takes no commands, and ends when the app closes. After a no, those readings are left out. The question only appears on PCs that have the PawnIO driver, which the installer offers.
