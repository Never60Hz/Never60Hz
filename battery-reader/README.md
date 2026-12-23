# battery-reader

Prints the connected mice and headsets with their battery level as JSON lines. Never60Hz runs it hidden.

    battery-reader --watch 30    a line now, then every 30 s; ends when stdin closes
    battery-reader --once        one line

    {"v":1,"devices":[{"key":"logi:unit:ABCD1234","name":"Logitech PRO 2 LIGHTSPEED","kind":"mouse",
      "connection":"wireless","percent":87,"charging":false,"status":"ok","readAt":"2026-12-21T23:00:00Z",
      "diagnostic":"Logitech receiver, 046D:C54D"}],"notes":[]}

| field | meaning |
|---|---|
| `kind` | `mouse`, `headset` |
| `connection` | `wireless`, `bluetooth`, `wired` (only when confirmed), `unknown`. A device with a battery stays `wireless` while it charges on its cable. |
| `status` | `ok`; `asleep` (last known level); `unsupported` (battery can't be read); `not_applicable` (wired) |
| `percent`, `readAt` | null when no level is known. This also happens with `ok`: some headsets give no level while charging. |
| `left`, `right`, `leftCharging`, `rightCharging` | only for AirPods with a level: each side, null when that side isn't known. `percent` is then the lower one, and `charging` means both are. |
| `notes` | text for the copy button: receivers nobody answers behind, a brand that is still reading |

- The first line comes within about 8 s, or 13 s with AirPods connected. If a brand was still busy, a second line follows as soon as it is done.
- **The parent must keep a stdin pipe open.** With no stdin the program ends at once.
- Exit codes: 0 stdin closed or `--once` done, 1 stdout closed, 2 wrong arguments.
- It starts no other program and loads system libraries from System32 only.

## What it sends

Only questions: battery level, charging state, name, connection. Some Razer and Logitech headsets can only be
read by first switching their dongle into another mode or by sending a handshake; some of those pause the sound or
have made headsets go mute. They are never contacted and show as `unsupported`: Razer BlackShark V2 Pro (2023, and
Xbox), BlackShark V3, BlackShark V3 Pro (PC, Xbox, PlayStation), Barracuda X (2022), Barracuda Pro, Logitech G435.
The list is `kUnreadable` in `src/judge.cpp`.

## AirPods

Windows has no battery level for AirPods, but they broadcast one over Bluetooth Low Energy, in steps of 10 %. While
AirPods are connected to this PC, the program listens for that (`src/airpods_radio.cpp`). Listening is passive:
nothing is sent, to the AirPods or anyone else, and it stops when they disconnect.

A broadcast names the model but not the owner. `src/airpods.cpp` therefore takes the strongest sender of the model
that is connected. If another pair of that model is less than 10 dB weaker and reports something else, the last sure
level stays for up to 5 minutes and then there is none. Senders weaker than -80 dBm don't count. Two connected pairs
of the same model have no level either. If the connected pair were silent, a stranger's pair of the same model close
by could be shown instead.

AirPods 1 to 5, AirPods Pro 1 to 3 and AirPods Max are known. Newer ones need their product number in `IsAirPods`.

## Limits

- "Confirmed wired" means: on the list of wired models in `src/wired_ids.inc`, a Logitech mouse that says it has no
  battery, a device that calls itself wired, or the PC's own headphone socket. A wired mouse of another make shows
  as `unknown` and `unsupported`, because Windows does not say whether a USB device is a cable or a receiver.
- A headset or mouse that is switched off when the program starts is not listed until it answers once.
- Tested with simulated devices only. No reader has been run against real hardware from this build.

## Build

On Ubuntu 24.04: `apt install g++-mingw-w64-x86-64-win32 binutils-mingw-w64-x86-64 make`, then `make`.
`make test` also needs `wine64` and `python3`.

The build is repeatable: the same source and packages give the same file, byte for byte, in any folder. The exe in
`bin/` was built with:

| package | version |
|---|---|
| `g++-mingw-w64-x86-64-win32` (GCC) | 13.2.0-6ubuntu1+26.1 |
| `binutils-mingw-w64-x86-64` | 2.41.90.20240122-1ubuntu1+11.4 |
| `mingw-w64-x86-64-dev`, `mingw-w64-common` | 11.0.1-3build1 |

702,976 bytes, sha256 `cd4807be3117f06449f91a1cea9f41490b95d11847ca1c6ee0bb22dcd144d661`

The Makefile names the `-win32` compiler on purpose. The `-posix` one, which plain `x86_64-w64-mingw32-g++` can also
point to, links another threading library and gives a different file (694,272 bytes).
