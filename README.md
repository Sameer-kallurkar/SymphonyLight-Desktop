# SymphonyLight Controller (Windows)

A native Windows desktop controller for **Lenzetech SymphonyLight** Bluetooth LE LED lights. It reproduces the Android app's colour, effect, microphone and music controls in a single WinForms application, with exact last-colour memory and optional tray/startup integration.

Built with C# / .NET 10 (WinForms) and NAudio. No cloud service or account is required.

**Current version:** 2.0.0

---

## Features

### Connection
- Live Bluetooth LE advertisement scanning with RSSI, MAC and device-name display
- Connect from the scan list or enter a MAC address directly
- Auto-connect to the last light on launch and automatic reconnect after an unexpected drop
- Background single-instance behaviour and a tray icon

### Colour
- HSV colour wheel with live preview
- Two-way `#RRGGBB` and R/G/B (0–255) inputs
- Warm ↔ cool ring using the same colour mapping as the Android app
- Brightness slider (3–1000)
- Six built-in preset swatches plus named custom presets
- Power on/off button; power is session-scoped and never turns the light off at startup

### Effects
- 117 built-in effects in 7 groups with search
- Microphone reactive mode: use the light's built-in microphone or this PC's microphone, with four device effects and sensitivity control
- Music reactive mode: WASAPI system-audio loopback (Spotify, browser audio, etc.) or local audio-file playback
- Reactive colour sources: **Rainbow**, **Current colour** or a **Theme**
- Six built-in palettes plus a custom 2–3 colour theme editor
- On/off schedules with weekday masks and reply parsing

### State and startup
- Remembers the exact RGB/hex colour, brightness, mode, power state and settings in `%APPDATA%\SymphonyLight\state.json`
- Every launch starts cleanly in **static Colour mode** and restores the saved `LastHex` colour and brightness
- Dynamic modes, microphone and music reactivity are deliberately **not** resumed on startup
- `--minimized` / `--tray` starts directly in the tray
- Optional "Start with Windows" entry (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`)
- Keyboard shortcuts: `Ctrl+1` … `Ctrl+6` switch panels, `Ctrl+Tab` cycles panels

---

## Supported lights

The app targets the SymphonyLight BLE protocol used by the **Lenzetech SymphonyLight** Android app.

| Item | Value |
|------|-------|
| Advertised names | `GATT--DEMO`, `SymphonyLight` |
| Primary service | `0000FFF0-0000-1000-8000-00805F9B34FB` |
| Write characteristic | `0000FFF3-0000-1000-8000-00805F9B34FB` |
| Notify characteristic | `0000FFF4-0000-1000-8000-00805F9B34FB` |

Tested against a light at `FF:FF:10:F7:49:75` advertising as `GATT--DEMO`.

If your light uses a different advertised name, connect by MAC address from the **Connect** page. The app saves the address and reuses it for auto-connect.

---

## Requirements

**To run the release build**
- Windows 10 version 2004 (build 19041) or later, x64
- A Bluetooth LE adapter
- No .NET runtime installation required — the release executable is self-contained

**To build from source**
- Windows 10/11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- Visual Studio 2022 or later is optional (the solution is `SymphonyLightWindows.slnx`)

---

## Run

1. Turn on Bluetooth and power on the light.
2. Run `release/SymphonyLight.App.exe`.
3. Open **Connect**, scan, and select the light — or enter its MAC address.
4. Once connected, the saved colour and brightness are restored automatically.

To start hidden in the notification area:

```powershell
.\release\SymphonyLight.App.exe --minimized
```

Closing the window hides it to the tray. Use the tray menu **Exit** to quit.

### Local data

| Path | Purpose |
|------|---------|
| `%APPDATA%\SymphonyLight\state.json` | Saved colour, brightness, device, schedules, presets, themes and window layout |
| `%APPDATA%\SymphonyLight\error.log` | Written only if the app hits an unhandled startup exception |

---

## Build

### Standalone single-file executable

From the repository root:

```powershell
dotnet publish SymphonyLight.App\SymphonyLight.App.csproj -c Release -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true
```

The output is a single self-contained `SymphonyLight.App.exe` (approximately 56 MB) in:

```
SymphonyLight.App\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\
```

Copy that file to `release\SymphonyLight.App.exe` to publish a new version. It runs with no additional DLLs and does not need the .NET runtime installed.

### Development build

```powershell
dotnet build SymphonyLight.App\SymphonyLight.App.csproj -c Release
```

For a smaller framework-dependent build (requires the .NET 10 Desktop Runtime):

```powershell
dotnet publish SymphonyLight.App\SymphonyLight.App.csproj -c Release -r win-x64 `
  --self-contained false -p:PublishSingleFile=true
```

---

## Project layout

```
SymphonyLightWindows.slnx
.gitignore
README.md
PROGRESS.md                        protocol notes, history and verification results
release/
  SymphonyLight.App.exe            standalone self-contained build
SymphonyLight.App/
  Program.cs                       entry point, --minimized/--tray, single instance, error log
  MainForm.cs                      sidebar shell, tray, connect/reconnect, startup restore
  BleService.cs                    BLE scan/connect, FFF0/FFF3/FFF4, protocol frames
  StateService.cs                  atomic state.json persistence
  PowerState.cs                    single authority for power state and the 0x01 frame
  ColorPanel.cs                    wheel, hex/RGB, presets, warm/cool ring, brightness, power
  ModePanel.cs                     117 effects in 7 groups
  MicPanel.cs                      device/PC microphone reactivity
  MusicPanel.cs                    system audio and file playback reactivity
  ReactiveController.cs            throttled reactive colour streaming
  ReactiveThemes.cs                built-in and saved palettes
  ThemeSelector.cs                 reactive colour/theme picker
  ThemeEditorDialog.cs             custom palette editor
  TextPromptDialog.cs              preset naming dialog
  TimerPanel.cs / TimerReply.cs    schedules and 0x0D reply parsing
  DevicePanel.cs                   scan, radio check, direct MAC, auto-start, BLE log
  Audio/                           FFT and WASAPI capture engine
  app.ico / app.manifest           icon and DPI/OS manifest
```

---

## Troubleshooting

**The light does not appear in the scan list**
- Confirm it is powered on and not connected to a phone.
- Run **Radio check** on the Connect page; Bluetooth must be on and support the LE Central role.
- Try a direct MAC-address connection instead of scanning.

**Auto-connect fails after a cold boot**
- Windows may not have a cached BLE record yet. The app listens for the saved MAC for up to 8 seconds; keep the light powered on and nearby.

**The light does not change colour**
- Check the Bluetooth log on the Connect page for `TX:` lines.
- Make sure no phone is holding the BLE connection.

**The app exits immediately or misbehaves at startup**
- Check `%APPDATA%\SymphonyLight\error.log`.
- Delete or rename `state.json` to reset the saved state (device address, colour, schedules and window layout will be reset).

---

## Notes and limitations

- The BLE protocol was reconstructed from the Android app; a few visual effects are sent but not individually verified on hardware.
- App-side state is authoritative. The app cannot program a power-on default into the light's firmware.
- Startup intentionally restores only the static colour and brightness; dynamic modes and mic/music reactivity must be started from their pages.
- `PROGRESS.md` contains the full protocol reference, command table and verification history.
