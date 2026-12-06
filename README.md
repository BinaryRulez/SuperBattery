# BatteryTime

A small macOS menu bar app that shows **how much battery time you have left**, in hours and minutes, computed live from your Mac's current power draw.

Click it to see the details, refreshed live while the menu is open:

- battery level, live estimate and macOS estimate, current draw or charging power;
- **battery health**: current capacity compared with the original capacity, charge cycles, and **battery age** (manufacture date);
- the **apps using the most power**, with the battery time you would gain by closing each one (click an app to quit it). BatteryTime can also notify you when an app drains the battery.

No administrator rights needed: everything is installed in your user folder. Works on Apple Silicon and Intel Macs, macOS 12 Monterey or later.

The interface is available in **English** and **French**. It follows the macOS language by default, and you can change it from the menu (**Language**).

## Install

**One command** (Terminal). The same command also updates an existing install:

```bash
curl -fsSL https://raw.githubusercontent.com/BinaryRulez/BatteryTime/main/install.sh | bash
```

**Or by hand:** download `BatteryTime.zip` from the [latest release](https://github.com/BinaryRulez/BatteryTime/releases/latest), unzip it and double-click `BatteryTime.app`. It installs itself into `~/Applications` and its icon shows up at the top right of the screen.

> The app is not notarized by Apple (it is open source and signed ad hoc), so the first time you open a downloaded copy macOS says it "cannot verify" it. Click **Done**, then open **System Settings → Privacy & Security** and click **Open Anyway** next to BatteryTime. The Terminal command above avoids this step.

Once installed, BatteryTime starts automatically with your session. It appears in Launchpad, Spotlight and **System Settings → General → Login Items**.

## Usage

Click the battery time in the menu bar:

| Menu entry | What it does |
|---|---|
| Live estimate / macOS estimate | Which estimate the menu bar shows. The live one reacts within seconds; the macOS one is steadier. |
| Also show percentage | Adds the battery level next to the time. |
| Alert me when an app drains the battery | Notifies you when an app keeps using more than 60 % of a processor core while on battery (at most once every 30 minutes per app). |
| Refresh | How often the menu bar **and the open menu** are refreshed (1 s to 1 min). |
| Start at login | Starts BatteryTime with your session (on by default). |
| Language | Follow the macOS language, or force English or French. |
| Updates | Check for a new version now, or automatically once a day. When one is available, an **Install version…** entry appears in the menu. |
| Uninstall… | Removes BatteryTime completely. |
| Quit | Exits **and** removes BatteryTime from startup. To start it again, open it from Launchpad or `~/Applications`: it will start with your session again. |

## Uninstall

Any of these:

- BatteryTime menu → **Uninstall…**;
- in Terminal:

  ```bash
  curl -fsSL https://raw.githubusercontent.com/BinaryRulez/BatteryTime/main/install.sh | bash -s -- --uninstall
  ```

Both remove the app, its startup entry and its settings.

## How it works

- **Time left.** BatteryTime reads the battery's instantaneous current and remaining charge (mAh) from the `AppleSmartBattery` driver, smooths the power draw over about 15 seconds, and divides. The macOS estimate comes from `IOPowerSources`.
- **Health.** Capacity is `AppleRawMaxCapacity / DesignCapacity`, the same figure coconutBattery shows. *System Settings → Battery → Battery Health* may differ by a few points, because macOS applies its own calculation.
- **Age.** The manufacture date is stored by macOS as six ASCII digits in reverse byte order (YY MM DD, years counted from 1992), or as a 16-bit "Smart Battery" field on older Intel Macs. When the battery's internal operating-hours counter is available, it is used to confirm the date; otherwise, the counter alone gives an approximate age. See [`Sources/BatteryCore/ManufactureDate.swift`](Sources/BatteryCore/ManufactureDate.swift) and its tests.
- **Power-hungry apps.** Every 5 seconds, BatteryTime measures the CPU time of every process, groups helper processes under their app, and estimates the time gained by closing an app from its share of the power draw.
- **Install and updates.** When run from anywhere other than `~/Applications/BatteryTime.app`, the app copies itself there, starts the copy and registers it as a login item. Updates download `BatteryTime.zip` from the latest GitHub release, check its SHA-256, and swap the app once it has quit.

If you used the earlier single-file script *TempsBatterie*, installing BatteryTime replaces it and keeps its settings.

## Development

Requires macOS with Xcode or the Command Line Tools (Swift 5.9 or later).

```bash
swift test                          # unit tests (BatteryCore)
swift run BatteryTime --portable    # run without installing
scripts/build-app.sh                # dist/BatteryTime.app + .zip (universal)
```

| Path | Purpose |
|---|---|
| `Sources/BatteryCore/` | Logic without UI, covered by tests: translations (`Strings.swift`), estimates, manufacture date, version numbers |
| `Sources/BatteryTime/Battery.swift` | Reads the battery (IOKit) |
| `Sources/BatteryTime/EnergyHunter.swift` | Measures CPU use per app |
| `Sources/BatteryTime/AppDelegate.swift` | Menu bar item, timers, notifications |
| `Sources/BatteryTime/Menu.swift` | The menu and its actions |
| `Sources/BatteryTime/Installer.swift` | Self-install, start at login, uninstall |
| `Sources/BatteryTime/Updater.swift` | Updates from GitHub releases |
| `Sources/BatteryTime/Settings.swift` | Settings |
| `install.sh` | Install / update / uninstall from Terminal |
| `scripts/build-app.sh` | Builds and packages the app |

To add a language, add a case to `Language` and a translation to every entry of `Strings` (the compiler lists what is missing).

### Releasing

GitHub Actions builds the app on every push (**Build** workflow, artifact `BatteryTime-dev`). To publish a version, change the number in `VERSION`, describe it in `CHANGELOG.md`, and push to `main`: the **Release** workflow tests, builds, tags `vX.Y.Z` and publishes the release with `BatteryTime.zip`, `SHA256SUMS.txt` and `install.sh`. Installed copies then offer the update.

## License

[MIT](LICENSE)
