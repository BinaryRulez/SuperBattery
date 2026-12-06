import Foundation

/// Identity of the app and where it lives once installed.
enum AppInfo {
    static let name = "BatteryTime"
    static let defaultBundleID = "com.binaryrulez.batterytime"
    static let defaultRepository = "BinaryRulez/BatteryTime"

    static var bundleID: String { Bundle.main.bundleIdentifier ?? defaultBundleID }

    /// Version from Info.plist (written by scripts/build-app.sh from the VERSION file).
    static var version: String {
        Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0.0.0"
    }

    /// GitHub repository the updates come from ("owner/name"), set at build time.
    static var repository: String {
        let v = Bundle.main.infoDictionary?["BTRepository"] as? String ?? ""
        return v.contains("/") ? v : defaultRepository
    }

    /// True when running from a real .app bundle (false for `swift run`).
    static var isBundled: Bool {
        Bundle.main.bundleIdentifier != nil && Bundle.main.bundleURL.pathExtension == "app"
    }

    /// ~/Applications/BatteryTime.app : no administrator rights needed.
    static var installURL: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Applications", isDirectory: true)
            .appendingPathComponent("\(name).app", isDirectory: true)
    }

    // Previous name of the app (single-file script "TempsBatterie"): replaced on install.
    static let legacyBundleID = "com.herman.tempsbatterie"
    static var legacyInstallURL: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Applications/TempsBatterie.app", isDirectory: true)
    }
}
