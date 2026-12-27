# Peripheral Battery

[简体中文](README.md) | English

A lightweight Windows 10 / 11 taskbar widget that stays docked on the taskbar and shows battery levels for external mice, keyboards and headsets (transparent, no background). Click the widget to open a compact device list with percentages.

## Preview

| Preview | Light theme | Dark theme |
| :--- | :---: | :---: |
| **Taskbar widget** | <img src="docs/preview/widget-light.png" width="320" alt="Taskbar widget on light theme"> | <img src="docs/preview/widget-dark.png" width="320" alt="Taskbar widget on dark theme"> |
| **Device list** | <img src="docs/preview/popup-light.png" width="320" alt="Device list on light theme"> | <img src="docs/preview/popup-dark.png" width="320" alt="Device list on dark theme"> |

> Above: mouse 65%, headset 90% and keyboard 100%, each shown as a device-type icon plus a battery icon side by side. The taskbar widget does not show percentage text; percentages appear only in the popup list. Previews are rendered off-screen; actual display follows DPI scaling.

## Features

- **Taskbar widget**: each online device is drawn as a device-type icon plus a battery icon, ordered from lowest to highest battery, up to 3 devices at once. **No percentage text** — the battery colour shows the level (green normal / amber low / red critical; blue with a lightning bolt while charging). Hover for the device name, percentage and charging state; when no reading is available an empty battery icon is shown.
- **Transparent layered window**: uses `UpdateLayeredWindow` for per-pixel transparency; it is not a tray icon, so it takes no space in the system tray and never appears under "hidden icons".
- **Adapts to the taskbar layout**: every 1.5 seconds it reads the positions of `Shell_TrayWnd`, the Start button, the application button group and the system tray, then picks a docking spot: on a centred taskbar it sits directly to the left of the centred button group (Start button); on a left-aligned taskbar it uses the gap between the application buttons and the system tray, close to the tray; if neither fits, it falls back to the far left. Width follows the number of devices shown; handles DPI scaling, taskbar width changes and Explorer restarts.
- **Auto-hide when fullscreen**: hides when a fullscreen foreground window (game, video player) is active or the taskbar is set to auto-hide; comes back when the desktop returns.
- **Device list**: left-click the widget to open a compact card where **percentages are shown**: only online devices are listed (type icon, name, percentage; charging devices show a lightning bolt in blue); up to 6 rows, scroll with the mouse wheel when longer; `Esc` or losing focus closes it.
- **Context menu**: Refresh now / Start with Windows (writes `HKCU\...\Run`) / Exit.
- **Single instance, low overhead**: WinForms with zero third-party dependencies; polls every 10 seconds with independent timeouts per protocol source; offline devices are kept for 5 minutes then removed, and restored automatically when back online.

## Supported devices

All queries are read-only and never change device settings. Protocols come from public community reverse-engineering sources; models or firmware of the same brand may use different protocols. Only implemented protocol families with matching device identification are listed.

| Brand / protocol family | Coverage |
| --- | --- |
| Bluetooth generic | Windows Bluetooth device battery property (`CfgMgr32`); BLE GATT Battery Service (0x180F / 0x2A19). Works for Bluetooth headsets, keyboards and mice whose batteries Windows itself reports. |
| MCHOSE | Keyboard `13 4A` frame (K87, G98 Pro, Z75S, etc.); keyboard V2 `0x0900` (K87/G87 V3, K7 V2 Ultra+, V7 Pro, K99 V3, etc.); `0x06` inverted feature (A7 V2 series, L7 Pro+, Realtek 5253 receiver); A5 series (A5 Pro Max, etc.); V9 / V9 Turbo / X9 / R9 headsets (`55 65` and AA audio frames). |
| AULA | Sonix HFD 2.4G receiver (`0C45:FEFE`, etc., FF60:0061, `AA 10` frame); A7 Pro headset; F108 Pro keyboard; V9 Max+ mouse; SC580 SE mouse. |
| XIBERIA | `legacy-55` protocol (FF90:0001, `55 10 01` status query, K03S V2 PRO, etc.); legacy `55 65` protocol (K03S / T7). |
| Logitech | HID++ 2.0 battery features (0x1004 / 0x1000 / 0x1001 / 0x1F20), both receiver and direct connections, queried by receiver pairing slot. |
| Razer | Razer HID battery query. |
| CompX / ATK / LEOBOG, etc. | 17-byte CompX frame (`3554:FA09` with a 17-byte output report, etc.). |

Notes:

- Some models only answer queries while the keyboard/mouse itself is receiving input and not asleep (e.g. some 2.4G keyboards, K99 V3); while asleep the last reading is shown or greyed out.
- For models that are "charging but the percentage is unreliable", only the charging state is shown — no invented percentage.
- For models not listed, try generic Bluetooth first; if Windows cannot read them either, they will not appear in the list.

## Installation

Requirements: Windows 10 / 11 x64. The recommended way is the installer from Releases; it bundles a self-contained single-file app, so **no .NET runtime needs to be installed beforehand**, and it does not require administrator privileges.

### Option 1: Installer (recommended)

1. Open the [Releases](https://github.com/Huaixiangxxxhc/PeripheralBattery/releases/latest) page and download `PeripheralBattery-Setup-1.0.0.exe`.
2. Run the installer and choose **English** or **简体中文** in the language selection dialog. On the "Additional tasks" page you can tick:
   - **Start automatically when I sign in** (ticked by default; starts with the current Windows user, writes to `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`);
   - **Create a desktop shortcut** (optional).
3. Click "Install", then "Finish" and keep "Launch Peripheral Battery" ticked (ticked by default).
4. By default it installs to `PeripheralBattery` on the **first available non-system fixed drive** (e.g. `D:\PeripheralBattery\`); if there is no other local fixed drive it falls back to `%LOCALAPPDATA%\Programs\PeripheralBattery\` under the current user. You can change the folder on the "Select Destination Location" page. No administrator privileges are required. A Start menu shortcut is created and the app is registered as "Peripheral Battery" (or "外设电量" when installed in Chinese) in "Settings → Apps → Installed apps".
5. Upgrade: just run the newer installer; it closes the old process and overwrites the installed files, and the autostart entry points to the new folder.

Silent install (batch deployment; drop `autostart` if not wanted; use `/LANG=en` or `/LANG=zh` to pick the installer UI language):

```powershell
PeripheralBattery-Setup-1.0.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS="autostart" /LANG=en
```

> The installer embeds a self-contained single-file app (~48 MB); the first launch extracts runtime files, which takes a few extra seconds.

### Option 2: Build from source

.NET 10 SDK is required (<https://dotnet.microsoft.com/download/dotnet/10.0>, or `winget install Microsoft.DotNet.SDK.10`; verify with `dotnet --version`).

```powershell
git clone https://github.com/Huaixiangxxxhc/PeripheralBattery.git
cd PeripheralBattery
dotnet build PeripheralBattery.csproj -c Release
Start-Process .\bin\Release\net10.0-windows10.0.19041.0\PeripheralBattery.exe
```

- This produces a framework-dependent build (6 files, ~25 MB) that needs the .NET 10 Desktop Runtime installed; copy the whole output folder to any standalone directory (e.g. `D:\PeripheralBattery`) and run it there.
- The repository includes `NuGet.config`: it uses only nuget.org and clears fallback folders to avoid `NU1301` from offline or invalid sources.
- After launch the widget docks on the taskbar (while a game or video is fullscreen it appears after returning to the desktop); the app is single-instance, so launching it again never creates a second widget.

### Build the installer yourself

Requires .NET 10 SDK and Inno Setup 6 (`winget install JRSoftware.InnoSetup`). From the repository root:

```powershell
powershell -ExecutionPolicy Bypass -File installer\build.ps1
```

The script publishes the app as a self-contained single file (`dist\app\PeripheralBattery.exe`) and then compiles `installer\PeripheralBattery.iss`, producing `dist\PeripheralBattery-Setup-1.0.0.exe`.

### Uninstall

- **Installer version**: "Settings → Apps → Installed apps" → "Peripheral Battery" (or "外设电量") → Uninstall; or run `unins000.exe` in the install folder (by default e.g. `D:\PeripheralBattery\unins000.exe`; fallback `%LOCALAPPDATA%\Programs\PeripheralBattery\unins000.exe`). Uninstall closes the running process automatically, removes the program folder, and removes the autostart entry and shortcuts written by the installer (if you added other autostart entries manually, remove them yourself).
- **Source / portable version**: right-click the taskbar widget → untick "Start with Windows" (Chinese UI: 「开机自启」) → click "Exit" (「退出」), then delete the program folder.

## Command-line options

| Option | Purpose |
| --- | --- |
| `--diagnostics [output path]` | One-shot diagnostics: dumps local HID collections, readings from every protocol source and Bluetooth enumeration results to the given file (default `%TEMP%\PeripheralBattery-diag.txt`). If some model is not detected, send this file for diagnosis. |
| `--show` | Open the device list immediately after launch (when the taskbar widget has docked). |

## Usage

- See battery levels: each online device is shown at the docking spot on the taskbar as its own "type icon + battery icon", without percentage text; hover to see the name and battery level.
- See all devices: left-click the widget; click again or press `Esc` to close.
- Refresh / autostart / exit: right-click the widget.

## Start with Windows

The app can start automatically when the current user signs in by writing `PeripheralBattery` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`; no administrator privileges needed.

When installed with the installer, "Start automatically when I sign in" on the "Additional tasks" page is ticked by default and takes effect after installation. If it was not ticked, add it with any one of the methods below.

### Method 1: Context menu (recommended)

1. Find the battery widget on the taskbar (mouse / keyboard / headset icon + battery).
2. Right-click the widget → tick "Start with Windows" (Chinese UI: 「开机自启」).
3. Each Windows sign-in will then start the widget automatically; untick it to turn this off.

The tick state in the menu reads the registry directly, so it matches whether autostart is actually configured. The menu writes the path of the **currently running executable**.

### Method 2: Write the registry from the command line

When right-clicking is inconvenient (e.g. scripted deployment), write the same registry value manually:

```powershell
# Use your actual install folder: the installer defaults to PeripheralBattery on the first non-system fixed drive (usually D:\PeripheralBattery);
# if there is no such drive it falls back to "$env:LOCALAPPDATA\Programs\PeripheralBattery\PeripheralBattery.exe"
$exe = "D:\PeripheralBattery\PeripheralBattery.exe"
Set-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "PeripheralBattery" -Value "`"$exe`""
```

Disable autostart:

```powershell
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "PeripheralBattery"
```

Verify:

```powershell
(Get-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "PeripheralBattery").PeripheralBattery
# Example output: "D:\PeripheralBattery\PeripheralBattery.exe"
```

### Method 3: Startup folder shortcut

Without touching the registry, put a shortcut in the current user's Startup folder:

```powershell
# Use your actual install folder (installer default: PeripheralBattery on the first non-system fixed drive)
$exe = "D:\PeripheralBattery\PeripheralBattery.exe"
$ws = New-Object -ComObject WScript.Shell
$lnk = $ws.CreateShortcut("$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Startup\PeripheralBattery.lnk")
$lnk.TargetPath = $exe
$lnk.WorkingDirectory = Split-Path -Parent $exe
$lnk.Save()
```

> Tips:
> - Configure only one method. Setting Methods 1/2 and Method 3 together will not create two widgets thanks to the single-instance mechanism, but it is duplicate configuration. The context-menu tick only reflects the `PeripheralBattery` registry value that it writes itself.
> - The autostart entry stores the absolute path of the exe: **after moving or renaming the install folder, tick "Start with Windows" again** (or re-run the corresponding command with the new path).
> - Autostart is per current user and triggers at sign-in; it will not start if disabled on the "Startup" tab in Task Manager or when you sign in with another Windows account.
> - If you stay in a fullscreen game for a long time after boot, the widget hides automatically and returns when you go back to the desktop.

## Project structure

```
PeripheralBattery.csproj   Entry point, net10.0-windows10.0.19041.0, WinForms, PerMonitorV2
Models.cs                  BatteryReading / DeviceState / DeviceKind / kind heuristics
DeviceService.cs           Periodic polling, concurrent timeouts, device merging and offline cleanup
Native/Hid.cs              SetupAPI + hid.dll enumeration and 64-byte I/O (feature / input reports included)
Native/BluetoothNative.cs  CfgMgr32 Bluetooth device nodes and battery properties
Providers/                 Brand protocol implementations
  BluetoothProvider.cs     System Bluetooth battery property + BLE GATT Battery Service
  LogitechProvider.cs      HID++ 2.0
  RazerProvider.cs         Razer HID
  MchoseProvider.cs        MCHOSE series
  AulaProvider.cs          AULA: Sonix HFD, A7 Pro, F108 Pro, V9 Max+, SC580 SE
  XiberiaProvider.cs       XIBERIA: legacy-55 and 55 65
  CompxProvider.cs         CompX 17-byte frame
UI/UiDrawing.cs            Theme colours and vector icons (battery, mouse, keyboard, headset, lightning)
UI/WidgetForm.cs           Transparent taskbar widget (UpdateLayeredWindow, multiple icons, no percentage text)
UI/PopupForm.cs            Compact device list
TrayApplicationContext.cs  Widget, list, context menu and lifecycle
Diagnostics.cs             --diagnostics implementation
app.manifest               PerMonitorV2 DPI awareness
NuGet.config               nuget.org source only
README.en.md               English documentation
installer/
  PeripheralBattery.iss    Inno Setup 6 installer script (Simplified Chinese / English UI, non-system drive default, optional autostart and desktop shortcut)
  build.ps1                Publishes the self-contained single file and compiles the installer
  ChineseSimplified.isl    Simplified Chinese installer language file (from the official Inno Setup repository; English uses the built-in Default.isl)
```

## Known limitations

- The widget only docks on the **primary display's** system taskbar; secondary taskbars do not show it.
- If the taskbar is set to "Automatically hide" or replaced by a third-party taskbar tool, the widget stays hidden.
- On a centred layout the widget sits immediately left of the centred buttons; on a left-aligned layout it docks between the application buttons and the tray; when there are too many taskbar buttons and neither side has room, it falls back to the far left and may cover the Start button.
- The widget and list hide automatically while a fullscreen window is in the foreground; this is intentional.
- The app's own UI (popup, context menu and tooltip text) is currently Simplified Chinese only; the installer and documentation are available in English.
