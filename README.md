# SuperBattery

A small app for **Windows** and **Mac** laptops that shows **how much battery time you have left**, computed live from your computer's current power draw, and which apps drain the battery.

- **Windows 10 and 11:** the time left sits in the notification area, near the clock.
- **macOS 12 Monterey or later** (Apple Silicon and Intel): the time left sits in the menu bar, in hours and minutes.

Click it to see the details, refreshed live while the menu is open:

- battery level, live estimate and system estimate, current draw or charging power;
- **battery health**: current capacity compared with the original capacity, charge cycles, and **battery age** (manufacture date);
- the **apps using the most power**, with the battery time you would gain by closing each one (click an app to close it). SuperBattery can also notify you when an app drains the battery.

No administrator rights needed: everything is installed in your user folder. The interface is available in **English** and **French**. It follows the system language by default, and you can change it from the menu (**Language**).

SuperBattery was called *BatteryTime* (Mac, version 1.0) and, before that, *TempsBatterie*. Installing SuperBattery replaces them and keeps their settings.

## Install

### Windows

**One command** (PowerShell). The same command also updates an existing install:

```powershell
irm https://raw.githubusercontent.com/BinaryRulez/SuperBattery/main/install.ps1 | iex
```

**Or by hand:** download `SuperBattery.exe` from the [latest release](https://github.com/BinaryRulez/SuperBattery/releases/latest) and double-click it. It installs itself into `%LOCALAPPDATA%\Programs\SuperBattery`, starts with Windows and appears in **Settings → Apps → Installed apps**.

> The exe is not code-signed, so Windows SmartScreen may say it "protected your PC" the first time: click **More info → Run anyway**. The PowerShell command above avoids this step.

> Windows may hide new notification-area icons in the overflow (the `^` arrow). Drag the SuperBattery icon next to the clock, or turn it on in **Settings → Personalization → Taskbar → Other system tray icons**.

### Mac

**One command** (Terminal). The same command also updates an existing install:

```bash
curl -fsSL https://raw.githubusercontent.com/BinaryRulez/SuperBattery/main/install.sh | bash
```

**Or by hand:** download `SuperBattery.zip` from the [latest release](https://github.com/BinaryRulez/SuperBattery/releases/latest), unzip it and double-click `SuperBattery.app`. It installs itself into `~/Applications` and its icon shows up at the top right of the screen.

> The app is not notarized by Apple (it is open source and signed ad hoc), so the first time you open a downloaded copy macOS says it "cannot verify" it. Click **Done**, then open **System Settings → Privacy & Security** and click **Open Anyway** next to SuperBattery. The Terminal command above avoids this step.

Once installed, SuperBattery starts automatically with your session. It appears in Launchpad, Spotlight and **System Settings → General → Login Items**.

## Usage

Click the battery time (on Windows, left or right click):

| Menu entry | What it does |
|---|---|
| Live estimate / Windows or macOS estimate | Which estimate is shown. The live one reacts within seconds; the system one is steadier. |
| Also show percentage (Mac) / Show the percentage in the icon (Windows) | On the Mac, adds the battery level next to the time. On Windows, the icon shows the level instead of the time (the tooltip always shows both). |
| Alert me when an app drains the battery | Notifies you when an app keeps using more than 60 % of a processor core while on battery (at most once every 30 minutes per app). |
| Refresh | How often the time left **and the open menu** are refreshed (1 s to 1 min). |
| Start at login / Start with Windows | Starts SuperBattery with your session (on by default). |
| Language | Follow the system language, or force English or French. |
| Updates | Check for a new version now, or automatically once a day. When one is available, click the notification, or later **Install update x.y.z** in the menu. |
| Uninstall… | Removes SuperBattery completely. |
| Quit | Exits **and** removes SuperBattery from startup. To start it again, open it from the Start menu, Launchpad or `~/Applications`: it will start with your session again. |

On Windows the notification-area icon is small, so it shows the hours (`3h`) or, below one hour, the minutes (`45`); hover over it or click it for the exact time. A thin bar at the bottom shows the battery level (blue when plugged in), and an orange dot means an app is draining the battery.

## Uninstall

**Windows**, any of these: SuperBattery menu → **Uninstall…**; **Settings → Apps → Installed apps → SuperBattery → Uninstall**.

**Mac**, any of these: SuperBattery menu → **Uninstall…**; in Terminal:

```bash
curl -fsSL https://raw.githubusercontent.com/BinaryRulez/SuperBattery/main/install.sh | bash -s -- --uninstall
```

All of them remove the app, its startup entry and its settings.

## How it works

- **Time left.** SuperBattery reads the battery's instantaneous current or power and its remaining charge, smooths the power draw over about 15 seconds, and divides. On the Mac the values come from the `AppleSmartBattery` driver (mA, mAh) and the macOS estimate from `IOPowerSources`. On Windows they come from the battery driver (`IOCTL_BATTERY_QUERY_STATUS`, mW and mWh) and the Windows estimate from `GetSystemPowerStatus`.
- **Health.** On the Mac, capacity is `AppleRawMaxCapacity / DesignCapacity`, the same figure coconutBattery shows. On Windows, it is the full-charge capacity divided by the designed capacity, as in `powercfg /batteryreport`. The system's own figure may differ by a few points.
- **Age.** On the Mac, the manufacture date is stored as six ASCII digits in reverse byte order (YY MM DD, years counted from 1992), or as a 16-bit "Smart Battery" field on older Intel Macs; the battery's internal operating-hours counter confirms it or, alone, gives an approximate age. See [`mac/Sources/BatteryCore/ManufactureDate.swift`](mac/Sources/BatteryCore/ManufactureDate.swift) and its tests. On Windows, the date is read from the battery driver when the battery reports one (many don't, and the line is then omitted). Windows does not report the charge cycle count for every battery either.
- **Power-hungry apps.** Every 5 seconds, SuperBattery measures the CPU time of every process, groups the processes of an app together, and estimates the time gained by closing an app from its share of the power draw. Clicking an app asks it to quit (Mac) or asks its windows to close (Windows), as if you did it yourself: nothing is killed.
- **Install and updates.** When run from anywhere other than its install folder, the app copies itself there, starts the copy and registers it to start with your session. Updates download the new version from the latest GitHub release, check its SHA-256 against `SHA256SUMS.txt`, and swap the app once it has quit.

## Development

| Path | Purpose |
|---|---|
| `VERSION` | Version number, shared by both systems |
| `mac/` | Swift package: `Sources/BatteryCore` (logic without UI, covered by tests: translations, estimates, manufacture date, versions) and `Sources/SuperBattery` (the menu bar app) |
| `mac/scripts/build-app.sh` | Builds and packages the Mac app into `dist/` |
| `windows/src/SuperBattery/` | C# / .NET Framework 4.8 (built into Windows 10 and 11, nothing to install): `Power/` reads the battery and the processes, `Tray/` is the notification-area app, `Setup/` installs and updates, `Localization.cs` holds the texts |
| `windows/tests/smoke.ps1` | Windows end-to-end tests: self-test, install, update, uninstall |
| `install.sh`, `install.ps1` | Install / update from Terminal or PowerShell |
| `assets/make_icon.py` | Draws the app icon for both systems |

**Mac** (macOS with Xcode or the Command Line Tools, Swift 5.9 or later):

```bash
cd mac
swift test                           # unit tests (BatteryCore)
swift run SuperBattery --portable    # run without installing
scripts/build-app.sh                 # ../dist/SuperBattery.app + .zip (universal)
```

**Windows** (.NET SDK 8 or later; the exe targets .NET Framework 4.8 and also builds on Linux or macOS):

```powershell
dotnet build windows/src/SuperBattery/SuperBattery.csproj -c Release -o out
out/SuperBattery.exe --selftest     # internal checks
out/SuperBattery.exe --portable     # run without installing
```

To add a language: on the Mac, add a case to `Language` and a translation to every entry of `Strings` (the compiler lists what is missing); on Windows, add a table to `Localization.cs` (`--selftest` checks that every table has the same keys).

### Releasing

GitHub Actions builds and tests both versions on every push (**CI** workflow: macOS and Windows jobs). To publish a version, change the number in `VERSION`, describe it in `CHANGELOG.md`, and push to `main`: the workflow tags `vX.Y.Z` and publishes the release with `SuperBattery.zip`, `SuperBattery.exe`, `SHA256SUMS.txt`, `install.sh` and `install.ps1`. Installed copies then offer the update.

## License

[MIT](LICENSE)
