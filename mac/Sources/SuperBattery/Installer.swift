import AppKit
import Foundation
import ServiceManagement

/// Self-install, start at login and uninstall. No administrator rights needed:
/// everything lives in the user's home folder.
enum Installer {
    private static let fm = FileManager.default

    // MARK: - Install

    /// True when this process runs from ~/Applications/SuperBattery.app.
    static var isInstalledCopy: Bool {
        Bundle.main.bundleURL.resolvingSymlinksInPath().standardizedFileURL.path
            == AppInfo.installURL.resolvingSymlinksInPath().standardizedFileURL.path
    }

    /// Copies the running app to ~/Applications (replacing any previous version and the former
    /// "BatteryTime" and "TempsBatterie" apps), then makes the copy launchable without a Gatekeeper prompt.
    static func installSelf() throws {
        terminateOtherInstances()
        let dest = AppInfo.installURL
        let parent = dest.deletingLastPathComponent()
        try fm.createDirectory(at: parent, withIntermediateDirectories: true)

        // Copy next to the destination first, so a failed copy never leaves the user without an app
        let staging = parent.appendingPathComponent(".\(AppInfo.name).app.installing", isDirectory: true)
        try? fm.removeItem(at: staging)
        try fm.copyItem(at: Bundle.main.bundleURL, to: staging)
        removeQuarantine(staging)
        if fm.fileExists(atPath: dest.path) { try fm.removeItem(at: dest) }
        try fm.moveItem(at: staging, to: dest)

        removeLegacyApps()
    }

    /// Replaces the earlier versions of the app ("BatteryTime", "TempsBatterie"): their settings are
    /// imported first, then each one uninstalls itself (startup entry, settings) and is deleted.
    static func removeLegacyApps() {
        _ = Settings()   // imports the legacy settings (once) before they are deleted
        for app in AppInfo.legacyApps {
            let url = AppInfo.legacyInstallURL(app.name)
            let exe = url.appendingPathComponent("Contents/MacOS/\(app.name)")
            if app.name == "BatteryTime" && fm.isExecutableFile(atPath: exe.path) {
                // Only the app itself can remove its own login item (SMAppService.mainApp).
                run(exe.path, ["--uninstall"], timeout: 15)
            }
            try? fm.removeItem(at: url)
        }
    }

    /// Starts the installed copy. `firstRun` makes it show the "installed" notification.
    static func launchInstalledCopy(firstRun: Bool) {
        var args = ["-n", AppInfo.installURL.path]
        if firstRun { args += ["--args", "--installed"] }
        run("/usr/bin/open", args)
    }

    /// Another SuperBattery is already running (a second launch then simply exits).
    static var anotherInstanceIsRunning: Bool {
        NSRunningApplication.runningApplications(withBundleIdentifier: AppInfo.bundleID)
            .contains { $0.processIdentifier != getpid() }
    }

    /// Quits the other running copies of SuperBattery and of its former versions.
    static func terminateOtherInstances() {
        let me = getpid()
        let others = ([AppInfo.bundleID] + AppInfo.legacyBundleIDs)
            .flatMap { NSRunningApplication.runningApplications(withBundleIdentifier: $0) }
            .filter { $0.processIdentifier != me }
        others.forEach { $0.terminate() }
        let deadline = Date().addingTimeInterval(5)
        while others.contains(where: { !$0.isTerminated }) && Date() < deadline {
            RunLoop.current.run(until: Date().addingTimeInterval(0.1))
        }
        others.filter { !$0.isTerminated }.forEach { $0.forceTerminate() }
    }

    /// Removes the "downloaded from the Internet" flag so macOS does not ask again.
    static func removeQuarantine(_ url: URL) {
        run("/usr/bin/xattr", ["-dr", "com.apple.quarantine", url.path])
    }

    // MARK: - Start at login

    /// Legacy mechanism for macOS 12 (SMAppService requires macOS 13).
    private static var launchAgentURL: URL {
        fm.homeDirectoryForCurrentUser.appendingPathComponent("Library/LaunchAgents/\(AppInfo.bundleID).plist")
    }

    static var startsAtLogin: Bool {
        if #available(macOS 13, *) {
            return SMAppService.mainApp.status == .enabled
        }
        return fm.fileExists(atPath: launchAgentURL.path)
    }

    static func setStartsAtLogin(_ on: Bool) {
        if #available(macOS 13, *) {
            do {
                let service = SMAppService.mainApp
                if on && service.status != .enabled {
                    try service.register()
                } else if !on && service.status == .enabled {
                    try service.unregister()
                }
            } catch {
                NSLog("SuperBattery: start at login could not be changed: \(error)")
            }
            return
        }
        if on {
            guard let exe = Bundle.main.executableURL?.path else { return }
            let plist: [String: Any] = [
                "Label": AppInfo.bundleID,
                "ProgramArguments": [exe],
                "RunAtLoad": true,
                "LimitLoadToSessionType": "Aqua",
            ]
            try? fm.createDirectory(at: launchAgentURL.deletingLastPathComponent(), withIntermediateDirectories: true)
            if let data = try? PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0) {
                try? data.write(to: launchAgentURL)
            }
        } else {
            try? fm.removeItem(at: launchAgentURL)
        }
    }

    // MARK: - Uninstall

    /// Removes the startup entry, the settings and the app. The running process keeps going
    /// until it quits (macOS allows deleting the bundle of a running app).
    static func uninstall() {
        terminateOtherInstances()
        setStartsAtLogin(false)
        try? fm.removeItem(at: launchAgentURL)
        Settings.removeAll()
        try? fm.removeItem(at: AppInfo.installURL)
        AppInfo.legacyApps.forEach { try? fm.removeItem(at: AppInfo.legacyInstallURL($0.name)) }
    }

    // MARK: - Helpers

    @discardableResult
    static func run(_ tool: String, _ args: [String], timeout: TimeInterval? = nil) -> Int32 {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: tool)
        p.arguments = args
        do {
            try p.run()
            if let timeout = timeout {
                let deadline = Date().addingTimeInterval(timeout)
                while p.isRunning && Date() < deadline { Thread.sleep(forTimeInterval: 0.1) }
                if p.isRunning { p.terminate(); return -1 }
            } else {
                p.waitUntilExit()
            }
            return p.terminationStatus
        } catch {
            return -1
        }
    }
}
