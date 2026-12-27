# Changelog

## [2.1.0] - 2026-12-27

- Updates work the same way as in the other BinaryRulez apps. When one is found, click the notification to install it.
- Too late to click? *Install update x.y.z* stays in the right-click menu, next to *Check for updates*.
- If the update has been withdrawn in the meantime, a message says so and the menu entry goes away.
- *Check for updates* and the automatic check are now directly in the menu.
- Windows: fixed the very first right-click after a start, which did not open the menu.
- Mac: the same, with a click on the notification or *Install update x.y.z* in the menu.

## [2.0.1] - 2026-12-07

- Windows: larger, more legible numbers in the notification-area icon. The digits now fill the whole height of the icon (they were drawn with the font's line spacing, which left them small), with the narrow Bahnschrift font when available.
- Windows: below one hour the icon shows the minutes as plain digits (`45` instead of `45m`, which was hard to read at that size).

## [2.0.0] - 2026-12-06

BatteryTime is now **SuperBattery**, and it runs on **Windows** as well as on the Mac.

- New Windows version (Windows 10 and 11): battery time left in the notification area, with a live estimate or the Windows estimate; details menu refreshed live while open (battery level, draw or charging power, time to full, capacity compared with the original capacity, charge cycles, battery age when the battery reports it); power-hungry apps with the time gained by closing them (click to close), optional alerts; English and French.
- Windows install: a single `SuperBattery.exe` that installs itself per user when double-clicked (no admin rights), starts with Windows, appears in Installed apps and uninstalls cleanly. "Quit" removes the startup entry. One-command install and update with `irm … | iex`, updates from the menu with a daily automatic check.
- Mac: the app is renamed SuperBattery (`~/Applications/SuperBattery.app`). It replaces BatteryTime and TempsBatterie and keeps their settings.
- One repository, one version number and one release for both systems: `SuperBattery.zip` (Mac), `SuperBattery.exe` (Windows), `SHA256SUMS.txt`, `install.sh` and `install.ps1`.

## [1.0.0] - 2026-12-06

First release as a GitHub project (formerly the single-file script *TempsBatterie* 1.5).

- Battery time left in the menu bar: live estimate or macOS estimate, optional percentage.
- Details menu refreshed live while open, at the same pace as the menu bar.
- Battery health: capacity compared with the original capacity, charge cycles, battery age.
- Power-hungry apps: top consumers, time gained by closing them, click to quit, optional alerts.
- English and French interface, following the macOS language by default.
- Installs itself into `~/Applications` when double-clicked, starts at login, uninstalls cleanly. "Quit" removes the startup entry.
- Install and update with one Terminal command; updates from the menu, with a daily automatic check.
- Replaces the former TempsBatterie app and keeps its settings.
