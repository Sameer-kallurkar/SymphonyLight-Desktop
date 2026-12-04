# SymphonyLight Windows Port — Progress Summary

**Project:** SymphonyLight (XAPK: `com.lenzetech.symphonylight_1.1.7.xapk`)  
**Goal:** Build a native Windows desktop app (C#/.NET 10 WinForms) that controls the SymphonyLight BLE LED lights with full feature parity + "last colour memory" on power-cycle.

---

## 1. Toolchain & Environment Setup

### Installed & Verified
| Tool | Version | Location |
|------|---------|----------|
| Node.js | 26.13.1 | `C:\Program Files\nodejs\` |
| .NET SDK | 10.0.404 | `C:\Program Files\dotnet\sdk\10.0.404\` |
| .NET Desktop Runtimes | 9.0.18, 10.0.15 | `C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App\` |
| Temurin JDK 21 | 21.0.13.102 | `C:\Program Files\Eclipse Adoptium\jdk-21.0.13.10002-hotspot\` |
| REA MCP (global) | 6.10.1 | `C:\Users\Sameer\AppData\Roaming\npm\node_modules\rea-agents\` |
| JADX Headless MCP | 0.7.1 | `C:\Users\Sameer\.rea\jadx-headless-mcp-0.7.1-all.jar` (SHA-256 verified) |
| apktool | 3.0.3 | `C:\Users\Sameer\.rea\apktool_3.0.3.jar` + wrapper `apktool.bat` |
| Windows 10 SDK | 10.0.19041.0 | `C:\Program Files (x86)\Windows Kits\10\` |

### Environment Variables (User scope)
```powershell
JAVA_HOME=C:\Program Files\Eclipse Adoptium\jdk-21.0.13.10002-hotspot
PATH+=;%JAVA_HOME%\bin
```

### REA MCP Config (`C:\Users\Sameer\.config\opencode\opencode.json`)
Configured with JADX MCP JAR and apktool paths. REA MCP connected (263 tools).

---

## 2. APK Structure & Key Classes

### XAPK Contents (4.65 MB)
- **Base APK** — `com.lenzetech.symphonylight.apk` (4.05 MB) — contains all code & resources
- **18 split APKs** — locale + density
- **manifest.json** — package `com.lenzetech.symphonylight`, versionCode 117, minSdk 21, targetSdk 34
- **No OBB, no native `.so` libraries** — pure Kotlin/Java
- **No INTERNET permission** — fully local

### Internal Package Structure
- **BLE / App singleton:** `com.lenzetech.colorful.application.MyApplication`
- **UI Fragments:** `colorful_ui.color`, `colorful_ui.mode`, `colorful_ui.mic`, `colorful_ui.music`, `colorful_ui.timer`, `colorful_ui.instruct`
- **Custom Views:** `ColorView01` (HSV wheel), `ColorView02` (warm/cold ring), `ColorView03` (B&W), `ColorBtn` (preset swatch), `WeekBtn`
- **Utils:** `RgbToHsv`, `ColorUtils`, `Calculator`, `VoiceDBModule`, `ShareData`, `TimerUtils`

---

## 3. Recovered Protocol & Command Paths

### BLE Transport
| UUID | Value | Role |
|------|-------|------|
| **Service** | `0000FFF0-0000-1000-8000-00805F9B34FB` | Primary service |
| **Write char** | `0000FFF3-0000-1000-8000-00805F9B34FB` | Commands (write with response) |
| **Notify char** | `0000FFF4-0000-1000-8000-00805F9B34FB` | Async notifications |
| **CCCD** | `00002902-0000-1000-8000-00805F9B34FB` | Enable notifications |

### Frame Format
```
Byte 0:  0xBC (-68)  — start marker
Byte 1:  Command ID
Byte 2:  Sub-command / length
Bytes 3..N-1: Payload
Byte N:  0x55 (85)   — end marker
```

### Command Table (13 commands)
| Cmd | Sub | Name | Payload |
|-----|-----|------|---------|
| 0x01 | 1 | Power ON/OFF | `[state]` (0=on, 1=off) |
| 0x04 | 6 | HSV Colour | `hue_hi, hue_lo, sat_hi, sat_lo, 0, 0` (hue 0-360, sat 0-1000) |
| 0x05 | 6 | Brightness | `bri_hi, bri_lo, 0, 0, 0, 0` (3-1000) |
| 0x06 | 2 | Mode Index | `idx_hi, idx_lo` (0-116) |
| 0x09 | 6 | Mic-reactive colour | `hue_hi, hue_lo, sat_hi, sat_lo, 0, 0` (streamed by the stock app while its own mic reacts) |
| 0x0C | 1 | Query Timer | `[1]` |
| 0x0D | 6 | Set Timer | `[1, onOff, enable, weekMask, hour, min]` |
| 0x0D | 6 | Timer reply (from light) | `[1, onOff, enable, weekMask, hour, min]` — sent twice after a query |
| 0x0F | 1 | Mic Source | `[src]` (**1 = light's mic, 0 = app/phone mic**) |
| 0x10 | 1 | Mic On/Off | `[mode]` (0=off, 1=on) |
| 0x11 | 1 | Mic Mode | `[mode]` (1=Energy, 2=Rhythm, 3=Spectrum, 4=Scroll) |
| 0x12 | 1 | Mic Sensitivity | `[value]` (0-100) |
| 0x12 | 6 | Warm/Cold colour | `hue_hi, hue_lo, sat_hi, sat_lo, 0xFF, 0xFF` |
| 0x13 | 2 | Warm/Cold Ring | `theta_hi, theta_lo` (0-360, 0 = bottom, clockwise) |
| 0x50 | 1 | Post-Connect Init | `[1]` |

> **Music vs mic colour:** the stock app streams phone-microphone colours with `0x09` and local-music colours with the plain HSV frame `0x04`. The Windows port follows that split: PC mic → `0x09`, system audio / file playback → `0x04`.
>
> **Timer reply:** the light answers a `0x0C` query with one `0x0D` frame per schedule. `onOff` 1 = turn-on, 0 = turn-off; `weekMask` bit0 = Monday. The stock app re-sends the query when the reply is malformed, which is why the port validates the whole frame before touching the UI.

### Colour Encoding
```java
float[] hsv = RgbToHsv.rgbToHsv(r, g, b);  // Android Color.RGBToHSV
int hue = (int) hsv[0];                      // 0-360
int sat = (int) (hsv[1] * 1000.0f);          // 0-1000
```

### Timer Week Mask
`bit0=Mon, bit1=Tue, ..., bit6=Sun`

### Mic Reactive Pipeline
MediaRecorder → getMaxAmplitude() → dB smoothing (α=0.2) → COLOR_LIST_140[vol%140] → cmd 0x09

### Music Reactive Pipeline
Visualizer FFT → dominant freq → COLOR_LIST_140[freq%140] + waveform RMS → cmd 0x04 (plain HSV)

### Warm/Cold Ring
`ColorView02` sweep ring (white → #37B9FE → white → #FEC463 → white). On touch it writes the
angle with `0x13` and then `0x12` (sub 6) with HSV derived from `rgbToHsv(100-i, i, 255)`,
where `i = ringBlue * 100 / 255`.

---

## 4. Decoded Resources & UI Strings

### Decoded to Disk
```
C:\Users\Sameer\Documents\Projects\Light browser\_analysis\apktool\
  ├── res\values\strings.xml  (302 strings)
  ├── res\layout\*.xml
  └── AndroidManifest.xml
```

### Key Strings
- **Tabs:** Adjust, Mode, Mic, Music, Schedule
- **Mode groups:** Basic (1-34), Opening & closing (35-44), Transition (45-54), Running water (55-63), Flow (64-75), Tailing (76-83), Running (84-117)
- **117 mode names** in `cmode1`..`cmode117`
- **Mic modes:** Energy, Rhythm, Spectrum, Scroll
- **Week labels:** M, T, W, TH, F, SA, SU
- **Timer:** Turn On, Turn Off, Schedule On, Schedule Off

### Preset Defaults (6)
1. Green (0,255,0), 2. Red (255,0,0), 3. Cyan (0,255,255), 4. Magenta (255,0,255), 5. Yellow (255,255,0), 6. White (255,255,255)

---

## 5. Windows App — Architecture & Status

### Project Structure
```
SymphonyLightWindows.slnx
└── SymphonyLight.App/                 (WinForms, .NET 10, self-contained single-file release, 27 source files)
    ├── Program.cs                     — entry point, --minimized/--tray, single-instance guard, error log, --dump-ui
    ├── MainForm.cs                    — sidebar shell, status strip, tray, connect/replay/reconnect, hidden first show
    ├── BleService.cs                  — live advertisement scan / radio check / direct-address connect, all 13 frames, serialized writes, LinkLost
    ├── StateService.cs                — atomic JSON persistence (%APPDATA%\SymphonyLight\state.json)
    ├── ReactiveController.cs          — throttled colour streaming (0x09 mic / 0x04 music), rainbow/current/theme
    ├── ReactiveThemes.cs              — built-in palettes, saved-theme model, palette→HSV mapping
    ├── ThemeSelector.cs               — shared reactive-colour picker (Rainbow / Current colour / Theme)
    ├── ThemeEditorDialog.cs           — 2–3 colour palette editor
    ├── TextPromptDialog.cs            — dark-theme name prompt for saved colours
    ├── PowerState.cs                  — single authority for PowerOn + 0x01 frame + button event
    ├── DevicePanel.cs                 — live scan / radio check / direct MAC / connect / disconnect, auto-connect, auto-start, start-minimized, BLE log
    ├── ColorPanel.cs                  — HSV wheel, warm/cool ring, brightness, 6 presets, hex/RGB, saved presets, power
    ├── ModePanel.cs                   — 7 groups + search across 117 modes
    ├── MicPanel.cs                    — device vs PC microphone, 4 effects, local capture, reactive colours
    ├── MusicPanel.cs                  — system-audio loopback + audio-file playback, reactive colours
    ├── TimerPanel.cs                  — on/off schedules, weekday mask, query + reply parsing
    ├── TimerReply.cs                  — validated 0x0D reply parser (unit-tested)
    ├── Audio/
    │   ├── Fft.cs                     — radix-2 Cooley–Tukey FFT (no extra dependency)
    │   └── ReactiveEngine.cs          — WASAPI loopback / WaveIn capture → FFT → colour
    ├── LevelMeter.cs                  — custom audio level bar
    ├── DarkSlider.cs                  — hand-drawn slider that matches the dark theme
    ├── WarmColdRing.cs                — owner-drawn warm/cool donut (cmd 0x13)
    ├── NavButton.cs                   — owner-drawn sidebar item
    ├── DarkListView.cs                — dark header/rows for the device list
    ├── AutoStart.cs                   — HKCU Run key helper (`--minimized` when enabled)
    ├── ColorUtil.cs                   — RGB↔HSV matching Android, hex parsing/formatting
    └── ModeNames.cs                   — 117 mode names + 7 group ranges
```

### NuGet Packages
- `NAudio` 2.2.1 — `WasapiLoopbackCapture`, `WaveInEvent`, `AudioFileReader`, `MediaFoundationReader`, `WaveOutEvent`
- No JSON package: `System.Text.Json` is in the shared framework (Newtonsoft removed)

### Architecture Notes
- **One reactive engine** is owned by `MainForm` (`ReactiveController`) and shared by the Mic/Music panels, so only one capture device is ever open.
- **Threading:** BLE events arrive on pool threads and are marshalled with `BeginInvoke`; all writes are serialized by a `SemaphoreSlim`. `TrySend` drops a frame when a write is in flight instead of queueing a backlog.
- **Colour streaming:** ~30 analysed frames/s, BLE writes throttled to 25/s and only when hue moves ≥2° or saturation ≥25.
- **Audio mapping:** 1024-point FFT with a Hann window; peak search 40 Hz–4 kHz; log-frequency → hue 0–359°; exponential loudness curve with fast attack / slow release; saturation = 200 + 800 × level.
- **Sample formats:** 16/24/32-bit PCM and 32-bit IEEE float, including `WaveFormatExtensible` (WASAPI loopback reports float as extensible).
- **Scan:** a true `BluetoothLEAdvertisementWatcher` (Active mode, `AllowExtendedAdvertisements`, no service-UUID filter) reports only radios that are advertising right now. Each first sighting logs its raw MAC, RSSI, advertisement type and connectability; a scan response that supplies a name updates the row. A generation counter discards callbacks from a stopped watcher. `DeviceInformation` enumeration was removed because it only returned Windows' cached/paired devices (including a phone that was switched off).
- **Radio check:** `BluetoothAdapter.GetDefaultAsync()` reports adapter presence, radio state and `IsLowEnergySupported` / `IsCentralRoleSupported` / `IsPeripheralRoleSupported`. It runs automatically before every scan and from the **Check radio** button, so a dead radio is obvious in the log.
- **Direct address:** the Connect panel accepts `FF:FF:10:F7:49:75`, `FF-FF-…`, `FFFF10F74975` or dotted forms, normalises to a 48-bit value and calls `BluetoothLEDevice.FromBluetoothAddressAsync`. On a cold launch Windows may have no cached record and return null, so the service listens for that specific MAC for up to 8 s and retries before failing. The normalised address is saved as `DeviceAddress`; auto-connect/reconnect prefer it and fall back to `DeviceId`.
- **Link loss:** `LinkLost` fires only for an unexpected drop (not a requested disconnect); `MainForm` retries 3× at 2 s / 4 s / 6 s when auto-connect is enabled.
- **Theming:** stock `TrackBar` renders light and ignores `BackColor`, so brightness/sensitivity use `DarkSlider`. The device list and mode list use owner-drawn controls for the same reason.
- **Warm/cool ring:** mirrors `ColorView02` — the ring angle uses the stock formula `atan2(dx, -dy)·180/π + 180`, and the port sends the angle (`0x13`) plus the derived HSV frame (`0x12`, sub 6, `FF FF`) exactly like the Android app.
- **Exact colour state:** `AppState` now stores `LastR` / `LastG` / `LastB` / `LastHex` alongside `Hue` / `Saturation`, so the Colour page reopens with the exact colour the user picked. Older state files without those fields are migrated from HSV on first run. The BLE link still sends the protocol's HSV frame, which is the exact device representation.
- **Static-colour startup restore:** every successful GATT connect (including reconnects) forces `ModeActive = false` and `ColorMode = 0`, then replays **exactly the saved `LastHex` colour → Brightness**, plus the saved schedules. The colour goes through `ColorPanel.ApplySavedHex` — the same UI path as typing into the Hex box (`CommitHex` → `ApplyExactRgb` → `ApplyColor` → `0x04`) — so the wheel, preview, hex box, `state.json` and BLE frame all match a manual entry. The replay waits **250 ms** after discovery/init and **120 ms** between colour and brightness. It sends **no Power, Mode, Mic or Music frame**. Legacy state files without `LastHex` fall back to the saved RGB/HSV.
- **Power state:** `PowerState` is the single authority for `0x01`. The Colour button, `state.json` `PowerOn` and the frame change together. At every launch `MainForm` corrects the state before building the UI: `PowerOn = true`, `ModeActive = false`, `ColorMode = 0` and `LastPanel = "color"`, so the app always opens on the Colour page as **Power: On**. Only an explicit Power-button click sends `BC 01 01 01 55` (off) and saves `PowerOn = false`; the next launch resets it to true. Picking a colour/brightness, selecting a mode, enabling the device mic or starting mic/music capture calls `EnsureOn`, which restores the flag and sends a power-on frame only if the light had been explicitly turned off in that session. The Colour page subscribes to `PowerState.Changed`, so its label stays correct when another page turns the light on.
- **Restore default:** no Power frame is part of the startup replay at all, so a stale `PowerOn = false` cannot switch the light off on launch. Dynamic Modes, Mic and Music reactive state are never replayed on connect; the static Colour mode from `LastHex` wins.
- **Reactive colour sources:** both reactive pages offer **Rainbow**, **Current colour** (the static colour or warm/cool tone on the Colour page) and **Theme**. Themes are 2–3 stop palettes; loudness moves through the stops while saturation rises with level (the HSV frame has no value byte). Six built-in palettes ship with the app; user palettes are saved in `state.json` and can be deleted. The shared `ReactiveController` is configured per page when capture starts, so mic and music can use different palettes.
- **Headless startup:** `--minimized` / `--tray` suppress the first `Show()` through `SetVisibleCore`, so the process starts with only the tray icon. The window handle is created eagerly in that mode so tray and single-instance callbacks can still marshal to the UI thread. Tray double-click, the tray **Open** item and an ordinary second launch all restore the window. **Start with Windows** writes the Run value with `--minimized` when **Start minimized to tray** is checked.

### Features Implemented
- [x] Live BLE advertisement scan (Active + extended, no filter) with RSSI/MAC/type logging, connect/disconnect, device-name filter, Bluetooth log
- [x] Bluetooth radio check: adapter/radio state and LowEnergy + Central role support, on demand and before every scan
- [x] Connect straight from the scan list by advertised MAC; the scan stops automatically when connecting
- [x] Direct MAC-address connect (`FromBluetoothAddressAsync`) with no manual scan, plus a targeted 8 s listen when Windows has no cached record; the address is saved for reconnect
- [x] Auto-connect to the saved light on launch; automatic reconnect after an unexpected drop
- [x] HSV colour wheel (cached LockBits bitmap), hue/sat marker, hex readout
- [x] Two-way `#RRGGBB` and R/G/B (0–255) inputs kept in sync with the wheel and warm/cool ring
- [x] Warm ↔ cool ring (0x13) with the same colour mapping as the stock app
- [x] Dark-theme sliders with mouse drag, wheel and keyboard control
- [x] Brightness slider (3–1000) with 120 ms debounce
- [x] 6 built-in preset swatches (Green, Red, Cyan, Magenta, Yellow, White)
- [x] Custom colour presets: “+ Save preset” with an optional name, clickable swatches and right-click delete, persisted in `state.json`
- [x] Power on/off toggle: explicit off only; power resets to on every launch and is never toggled off by startup replay
- [x] 117-mode picker across 7 groups + search, "back to static colour"
- [x] Microphone reactive: device mic vs PC mic, 4 device effects, sensitivity, live meter + Hz readout
- [x] Music reactive: WASAPI system-audio loopback (Spotify/YouTube/etc.) and local file playback
- [x] Reactive colour choice on both Mic and Music: Rainbow, Current colour, or a 2–3 colour theme
- [x] Six built-in palettes plus a custom palette editor and delete; selected palette is saved per page in `state.json`
- [x] Selected reactive theme is applied whenever capture starts and whenever the picker changes
- [x] Schedule: on/off times, 7-day mask, apply, query device, parse the light's reply
- [x] Single instance: a second launch brings the running window forward
- [x] System tray (open / reconnect / exit), minimize-to-tray, disconnect balloon
- [x] Start with Windows (HKCU Run), with `--minimized` when starting headless
- [x] Headless launch via `--minimized`/`--tray`; the window stays hidden until the tray icon, tray **Open** or a normal second launch
- [x] “Start minimized to tray” toggle in the Connect page, persisted in `state.json`
- [x] Remembers window position/size and the last open panel
- [x] Keyboard shortcuts: Ctrl+1…6 jump to a panel, Ctrl+Tab cycles
- [x] Custom colour-wheel app and tray icon
- [x] Last-state memory: exact RGB/hex + HSV colour, brightness, mode, power, mic settings, both schedules
- [x] Startup restore always forces static Colour mode: `LastHex` through the Hex-box path, then brightness; no Mode/Mic/Music or Power frames
- [x] Colour, brightness, mode and mic/music actions automatically persist `PowerOn = true` and send power-on when it was explicitly turned off
- [x] Global error log at `%APPDATA%\SymphonyLight\error.log`

### State File
`%APPDATA%\SymphonyLight\state.json` — written atomically (temp file + replace) under a lock:
```json
{
  "Hue": 15, "Saturation": 997,
  "LastR": 255, "LastG": 64, "LastB": 0, "LastHex": "#FF4000",
  "Brightness": 723, "ModeIndex": 57, "ModeActive": false,
  "ColorMode": 0, "WarmColdAngle": 188, "PowerOn": false,
  "StartMinimized": true,
  "DeviceId": "...", "DeviceName": "GATT--DEMO", "DeviceAddress": "FF:FF:10:F7:49:75", "AutoConnect": true,
  "MicSource": 0, "MicMode": 1, "MicSensitivity": 100, "MusicSensitivity": 69,
  "MicThemeMode": 0, "MicThemeName": null, "MusicThemeMode": 0, "MusicThemeName": null,
  "CustomPresets": [ { "Name": "Warm white", "Hex": "#FFD8A8" } ],
  "CustomThemes": [ { "Name": "Neon", "Colors": [ "#FF2D95", "#AF52DE", "#64D2FF" ] } ],
  "TimerOnEnabled": false, "TimerOnHour": 18, "TimerOnMinute": 0, "TimerOnDays": 127,
  "TimerOffEnabled": false, "TimerOffHour": 23, "TimerOffMinute": 0, "TimerOffDays": 127,
  "WindowX": 1220, "WindowY": 360, "WindowWidth": 1000, "WindowHeight": 720,
  "WindowMaximized": false, "LastPanel": "color",
  "LastSaved": "2026-12-01T..."
}
```

`Last*` fields are optional for backward compatibility: a v1.5 state file has only `Hue`/`Saturation`, and the Colour page derives and persists the exact hex on first launch. `MicThemeMode` / `MusicThemeMode`: `0` = rainbow, `1` = current static colour, `2` = theme palette.

### Build & Publish
```powershell
cd "C:\Users\Sameer\Documents\Projects\Light browser"
dotnet build   SymphonyLight.App\SymphonyLight.App.csproj -c Release
dotnet publish SymphonyLight.App\SymphonyLight.App.csproj -c Release -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true

Copy-Item "SymphonyLight.App\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SymphonyLight.App.exe" `
          "release\SymphonyLight.App.exe" -Force
```

**Release:** `release\SymphonyLight.App.exe` — **55.81 MB** (58,517,332 bytes), version 2.0.0. This is a true standalone single file: no DLLs, no .NET runtime and no publish folder are needed to run or share it. Only the `.exe` is copied to `release/`; the PDB stays in `bin/` and is not shipped.

**Dev output:** `SymphonyLight.App\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SymphonyLight.App.exe` (plus `SymphonyLight.App.pdb`).

**Runtime requirement:** none beyond Windows itself. Windows 10 2004+ (build 19041) / Windows 11 x64 with a Bluetooth LE adapter — `AllowExtendedAdvertisements` and `IsConnectable` require 19041.

**Run:** double-click `release\SymphonyLight.App.exe`, or launch it with `--minimized` / `--tray` to start directly in the tray. Close hides to the tray; use the tray menu to exit. The Windows startup entry is written with `--minimized` when **Start minimized to tray** is enabled and now points at `release\SymphonyLight.App.exe`.

### Verified (2026-12-04)
| Check | Result |
|-------|--------|
| Release build | 0 warnings, 0 errors |
| Standalone release | `release\SymphonyLight.App.exe`, self-contained single file, 55.81 MB, runs with no DLLs and no .NET runtime installed |
| Published exe launch | stays running, `v2.0` in the sidebar, 55.81 MB, no `error.log` |
| Headless launch | `--minimized` runs with `MainWindowHandle = 0`; a normal second launch raises the hidden window; tray icon stays available |
| Startup registry | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\SymphonyLight` = `"…\release\SymphonyLight.App.exe" --minimized` |
| Hex / RGB inputs | entered `#3366FF` → Hue 225 / Sat 800 / RGB 51,102,255; setting R = 200 produced `#C866FF` and updated the spinner and preview |
| Custom colour preset | “+ Save preset” dialog stored the current colour; a blank name falls back to the hex value; swatch rendered in “My presets” |
| Reactive palette UI | selecting Current / Theme / Ocean persisted `MicThemeMode` 1 / 2 and `MicThemeName` `Ocean` |
| Exact-state migration | v1.5 state without `LastHex` migrated to `#FF4000` from Hue 15 / Sat 997 and then replayed exactly |
| Headless reconnect + replay | real `GATT--DEMO`: `BC 50 01 01 55` init, colour `BC 04 06 00 0B 03 E8 …` (`#FF3000`), brightness `BC 05 06 02 D3 …` (723), then both schedules — **no Power/Mode/Mic frames** |
| Restore vs manual colour | saved `#FF4000` (with deliberately stale `Saturation=997`) restored as `BC 04 06 00 0F 03 E8 00 00 55`; a manual `#FF4000` hex send produced exactly the same frame |
| Dirty startup state | state with `PowerOn=false`, `ModeActive=true`, `ModeIndex=5`, `ColorMode=1`, `LastPanel=mode` launched as `PowerOn=true`, `ModeActive=false`, `ColorMode=0`, `LastPanel=color`; log held only `0x04` colour + brightness + schedules |
| Startup power default | state file with `PowerOn=false` launched as `PowerOn=true`, button **Power: On**, and the startup log contained no `0x01` |
| Relaunch reset | explicit off left `PowerOn=false`; the next launch set `PowerOn=true`, showed **Power: On**, and again sent no Power frame |
| Power button sync | click sent `BC 01 01 01 55`, set `PowerOn=false`, label **Power: Off**; picking `#00FF00` then sent `BC 01 01 00 55`, set `PowerOn=true`, label **Power: On**, followed by `BC 04 06 00 78 03 E8…` |
| Mode activation sync | with power off, selecting mode 2 sent `BC 01 01 00 55` then `BC 06 02 00 01 55`; `PowerOn=true`, `ModeActive=true`, button **Power: On** |
| Live advertisement scan | 12+ live devices in ~7 s, including the light at `FF:FF:10:F7:49:75` (`GATT--DEMO`); no stale cached/paired entries |
| Radio check | `Radio check: 'Bluetooth' — state On, LowEnergy=True, Central=True, Peripheral=True.` |
| Real GATT connect | scan list → `FF:FF:10:F7:49:75`; `FFF0`/`FFF3`/`FFF4` found, notifications enabled, post-connect init sent |
| Command write | power toggle sent `BC 01 01 01 55` (off) and `BC 01 01 00 55` (on); no `error.log` |
| Cold auto-connect | saved `DeviceAddress` with empty `DeviceId` reconnects at launch; panel shows Connected and the full log |
| Connect while scanning | Connect is enabled during a live scan and stops the scan before the GATT setup |
| Connect panel sync | opened after auto-connect, it shows "Connected to GATT--DEMO." and the buffered log history |
| FFT accuracy (80/440/1000/3500 Hz tones) | within ~12 Hz (43 Hz bin) |
| Live WASAPI loopback (440 Hz WAV) | detected 422 Hz, hue 184°, level 64% |
| Audio-file playback → loopback | `tone440.wav` plays, shows "Stop file", detected 422 Hz |
| All six panels rendered | sidebar layout correct; dark theme confirmed by pixel sampling |
| Layout audit | fixed clipped hints, device columns, off-schedule overflow, slider/ring spacing |
| Dark slider | clicking at 75 % wrote brightness 752 (expected ~751) to `state.json` |
| Warm/cool ring | bottom click → angle 360 / hue 217; drag to right → angle 270 / hue 216 |
| Mode selection | "12. Alternate red-purple gradient" → ModeIndex 11, ModeActive true; status wraps over two lines |
| Back to static colour | replays the saved warm/cool ring (angle 270) instead of a stale HSV colour; status label fits |
| Version label | sidebar reads `v2.0` from the assembly version |
| Direct-address parser | 18 unit tests: colon/dash/plain/dotted/whitespace forms, bad lengths, bad hex, null/empty, format round-trips |
| Direct-address UI | invalid input shows an inline error; `ffff10f74975` normalises to `FF:FF:10:F7:49:75` via both the button and Enter |
| Direct-address WinRT path | `FromBluetoothAddressAsync` logs the attempt; when no record exists it listens for that MAC for 8 s and fails cleanly if it is not heard |
| app.manifest / capabilities | unpackaged Win32 exe — MSIX capability declarations do not apply; Windows grants BLE at runtime, confirmed by the real connect |
| Saved-address auto-connect | with `DeviceAddress` set and `DeviceId` empty, launch reconnects by address and prefills the box |
| Forget light | clears `DeviceAddress`, `DeviceId` and the address text box |
| Timer reply parser | 11 unit tests: both schedules, short/null/wrong-marker/bad-field frames, trailing bytes |
| Window / panel memory | Ctrl+5 → Music, Alt+F4 to tray, relaunch reopened Music at the saved rectangle |
| Single instance | second launch exits and raises the hidden first window |
| App icon | colour-wheel icon embedded in the exe and used by the form + tray |
| State persistence | all fields written to `state.json` on exit |

The `--dump-ui` switch writes the live control tree to `%TEMP%\symphony-ui.txt` for layout diagnostics.

### Remaining Work
- [x] **Physical hardware validation (partial)** — connected to the real light at `FF:FF:10:F7:49:75` (`GATT--DEMO`): service `FFF0`, write `FFF3` and notify `FFF4` all resolved, notifications were enabled, the post-connect init and the state replay were written, and a power toggle produced the expected `BC 01 01 01 55` / `BC 01 01 00 55` frames.
- [ ] **Remaining hardware checks:**
  - timer reply parsing (`0x0D`) — parser is unit-tested, but the light's actual reply frame has not been observed
  - `0x0F` polarity (1 = light's mic, 0 = app mic) and whether `0x10` is needed at all
  - `0x12` sub 6 warm/cool colour and `0x13` ring angle — frames are sent, visual effect not yet confirmed
  - mode index base (0 vs 1) and brightness range (3–1000) on the physical light
  - whether the light acknowledges writes with a `FFF4` notification
- [ ] **Colour-list mapping** — `COLOR_LIST_140` was not recoverable; log-frequency → hue is an approximation
- [ ] Optional: edit an existing saved palette in place (v2 can create/delete), per-device profiles, tray colour indicator, `0x10` verification
- [ ] Size experiments: trimming / NativeAOT for the WinRT projection (currently 25 MB)

---

**Last updated:** 2026-12-02  
**Session state:** App builds clean and ships as a **55.81 MB self-contained single-file exe** (`release\SymphonyLight.App.exe`, **v2.0.0**) with no .NET runtime or side-by-side DLLs. Full sidebar UI (Connect / Colour / Modes / Microphone / Music / Schedule), live BLE advertisement scanning, radio-capability check, scan-list and direct MAC-address connect, auto-reconnect, live mic + system-audio reactive via FFT, local file playback, warm/cool ring, persistent schedules with reply parsing, single instance, tray and auto-start are all implemented. v2 adds exact RGB/hex state with hex/RGB inputs, named custom colour presets, six built-in plus user-saved reactive palettes for mic/music, and headless `--minimized`/`--tray` startup. Every connect starts in clean static Colour mode: `ModeActive`/`ColorMode` are cleared and `LastHex` is replayed through the Hex-box path, followed by brightness; no Power, Mode, Mic or Music frames are sent at startup. The repository has been cleaned for GitHub (`bin/`, `obj/`, `_analysis/` and the `.user` file removed; `.gitignore` and `README.md` added). The release build has connected to the real light (`GATT--DEMO`) and restored `#FF3000` exactly; remaining work is visual/protocol confirmation of the individual hardware effects.
