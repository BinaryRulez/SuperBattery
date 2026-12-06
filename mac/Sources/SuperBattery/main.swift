import AppKit
import BatteryCore

// Command line:
//   --uninstall   removes SuperBattery (startup entry, settings, app) and exits
//   --portable    runs without installing (development)
//   --installed   (internal) first launch after installation
let arguments = CommandLine.arguments

if arguments.contains("--uninstall") {
    Installer.uninstall()
    exit(0)
}

let app = NSApplication.shared
let portable = arguments.contains("--portable") || !AppInfo.isBundled

if !portable && !Installer.isInstalledCopy {
    // Double-clicked from Downloads (or anywhere else): install into ~/Applications,
    // start the installed copy, and stop here.
    do {
        try Installer.installSelf()
        Installer.launchInstalledCopy(firstRun: true)
        exit(0)
    } catch {
        let s = Strings(Settings().languageChoice.resolved)
        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        alert.messageText = s.installFailed
        alert.informativeText = error.localizedDescription
        alert.runModal()
        exit(1)
    }
}

if !portable && Installer.anotherInstanceIsRunning {
    exit(0)   // already in the menu bar
}

let delegate = AppDelegate()
delegate.justInstalled = arguments.contains("--installed")
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
