import Foundation
import BatteryCore

/// User settings, stored in the app's preferences (~/Library/Preferences/<bundle id>.plist).
final class Settings {
    private let d = UserDefaults.standard

    init() {
        d.register(defaults: [
            Key.huntAlerts: true,
            Key.refreshInterval: 1.0,
            Key.startAtLogin: true,
            Key.autoUpdateCheck: true,
        ])
        importLegacySettings()
    }

    private enum Key {
        static let useMacEstimate = "useMacEstimate"
        static let showPercent = "showPercent"
        static let huntAlerts = "huntAlerts"
        static let refreshInterval = "refreshInterval"
        static let startAtLogin = "startAtLogin"
        static let autoUpdateCheck = "autoUpdateCheck"
        static let language = "language"
        static let lastUpdateCheck = "lastUpdateCheck"
        static let notifiedVersion = "notifiedVersion"
        static let legacyImported = "legacyImported"
    }

    /// Battery life shown in the menu bar: macOS estimate instead of the live one.
    var useMacEstimate: Bool {
        get { d.bool(forKey: Key.useMacEstimate) }
        set { d.set(newValue, forKey: Key.useMacEstimate) }
    }
    var showPercent: Bool {
        get { d.bool(forKey: Key.showPercent) }
        set { d.set(newValue, forKey: Key.showPercent) }
    }
    /// Notify when an app drains the battery.
    var huntAlerts: Bool {
        get { d.bool(forKey: Key.huntAlerts) }
        set { d.set(newValue, forKey: Key.huntAlerts) }
    }
    /// Refresh interval of the menu bar and the open menu, in seconds.
    var refreshInterval: Double {
        get { let v = d.double(forKey: Key.refreshInterval); return v > 0 ? v : 1 }
        set { d.set(newValue, forKey: Key.refreshInterval) }
    }
    /// Wish to start at login. "Quit" removes the startup entry without changing this,
    /// so the next time the app is opened it registers itself again.
    var startAtLogin: Bool {
        get { d.bool(forKey: Key.startAtLogin) }
        set { d.set(newValue, forKey: Key.startAtLogin) }
    }
    var autoUpdateCheck: Bool {
        get { d.bool(forKey: Key.autoUpdateCheck) }
        set { d.set(newValue, forKey: Key.autoUpdateCheck) }
    }
    var languageChoice: LanguageChoice {
        get { LanguageChoice(storedValue: d.string(forKey: Key.language)) }
        set { d.set(newValue.storedValue, forKey: Key.language) }
    }
    var lastUpdateCheck: Date? {
        get { d.object(forKey: Key.lastUpdateCheck) as? Date }
        set { d.set(newValue, forKey: Key.lastUpdateCheck) }
    }
    /// Last version for which an "update available" notification was shown.
    var notifiedVersion: String? {
        get { d.string(forKey: Key.notifiedVersion) }
        set { d.set(newValue, forKey: Key.notifiedVersion) }
    }

    /// Imports, once, the settings of the former versions of the app ("BatteryTime", then
    /// "TempsBatterie"). When both exist, the most recent one wins.
    private func importLegacySettings() {
        guard !d.bool(forKey: Key.legacyImported) else { return }
        d.set(true, forKey: Key.legacyImported)
        let keys = [Key.useMacEstimate, Key.showPercent, Key.huntAlerts, Key.refreshInterval,
                    Key.startAtLogin, Key.autoUpdateCheck, Key.language]
        for bundleID in AppInfo.legacyBundleIDs.reversed() {   // oldest first, newest overwrites
            guard let old = UserDefaults(suiteName: bundleID) else { continue }
            for key in keys {
                if let value = old.object(forKey: key) { d.set(value, forKey: key) }
            }
        }
    }

    /// Deletes every setting (uninstall).
    static func removeAll() {
        UserDefaults.standard.removePersistentDomain(forName: AppInfo.bundleID)
        AppInfo.legacyBundleIDs.forEach { UserDefaults.standard.removePersistentDomain(forName: $0) }
    }
}
