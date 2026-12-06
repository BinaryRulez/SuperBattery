import Foundation

/// Identity of the app and where it lives once installed.
enum AppInfo {
    static let name = "SuperBattery"
    static let defaultBundleID = "com.binaryrulez.superbattery"
    static let defaultRepository = "BinaryRulez/SuperBattery"

    static var bundleID: String { Bundle.main.bundleIdentifier ?? defaultBundleID }

    /// Version from Info.plist (written by scripts/build-app.sh from the VERSION file).
    static var version: String {
        Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0.0.0"
    }

    /// GitHub repository the updates come from ("owner/name"), set at build time.
    static var repository: String {
        let v = Bundle.main.infoDictionary?["SBRepository"] as? String ?? ""
        return v.contains("/") ? v : defaultRepository
    }

    /// True when running from a real .app bundle (false for `swift run`).
    static var isBundled: Bool {
        Bundle.main.bundleIdentifier != nil && Bundle.main.bundleURL.pathExtension == "app"
    }

    /// ~/Applications/SuperBattery.app: no administrator rights needed.
    static var installURL: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Applications", isDirectory: true)
            .appendingPathComponent("\(name).app", isDirectory: true)
    }

    /// Earlier names of the app, replaced on install (settings are imported, newest first):
    /// "BatteryTime" 1.0, then the single-file script "TempsBatterie".
    static let legacyApps: [(name: String, bundleID: String)] = [
        ("BatteryTime", "com.binaryrulez.batterytime"),
        ("TempsBatterie", "com.herman.tempsbatterie"),
    ]
    static var legacyBundleIDs: [String] { legacyApps.map { $0.bundleID } }
    static func legacyInstallURL(_ name: String) -> URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Applications/\(name).app", isDirectory: true)
    }
}
