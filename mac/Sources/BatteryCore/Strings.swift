import Foundation

/// Every piece of text shown to the user, in every supported language.
/// Each entry lists its translations side by side, so a missing translation is a compile error.
public struct Strings {
    public let lang: Language

    public init(_ lang: Language) { self.lang = lang }

    private func t(_ en: String, _ fr: String) -> String {
        switch lang {
        case .english: return en
        case .french: return fr
        }
    }

    // MARK: - Numbers, durations, dates

    /// "80%" / "80 %"
    public func percent(_ value: Int) -> String { t("\(value)%", "\(value) %") }

    /// "7.2 W" / "7,2 W"
    public func watts(_ value: Double) -> String {
        let s = String(format: "%.1f", value)
        return (lang == .french ? s.replacingOccurrences(of: ".", with: ",") : s) + " W"
    }

    /// "4,957" / "4 957"
    public func integer(_ value: Double) -> String {
        let f = NumberFormatter()
        f.locale = lang.locale
        f.numberStyle = .decimal
        f.maximumFractionDigits = 0
        return f.string(from: NSNumber(value: value.rounded())) ?? "\(Int(value.rounded()))"
    }

    /// "3h05" (status bar and estimates)
    public func hoursMinutes(_ minutes: Int) -> String {
        "\(minutes / 60)h\(String(format: "%02d", minutes % 60))"
    }

    /// "12 min" below one hour, "1h05" above.
    public func duration(_ minutes: Int) -> String {
        minutes < 60 ? "\(minutes) min" : hoursMinutes(minutes)
    }

    /// "2 years and 3 months" / "2 ans et 3 mois"
    public func age(years: Int, months: Int) -> String {
        var parts: [String] = []
        if years > 0 { parts.append(years > 1 ? t("\(years) years", "\(years) ans") : t("1 year", "1 an")) }
        if months > 0 { parts.append(months > 1 ? t("\(months) months", "\(months) mois") : t("1 month", "1 mois")) }
        return parts.isEmpty ? t("less than a month", "moins d'un mois") : parts.joined(separator: t(" and ", " et "))
    }

    /// Age between two dates, in whole years and months.
    public func age(from start: Date, to end: Date = Date()) -> String {
        let c = Calendar(identifier: .gregorian).dateComponents([.year, .month], from: start, to: end)
        return age(years: max(c.year ?? 0, 0), months: max(c.month ?? 0, 0))
    }

    /// "October 23, 2023" / "23 octobre 2023"
    public func longDate(_ date: Date) -> String {
        let f = DateFormatter()
        f.locale = lang.locale
        f.dateStyle = .long
        f.timeStyle = .none
        return f.string(from: date)
    }

    // MARK: - Status bar

    public var noBattery: String { t("No battery", "Pas de batterie") }
    public var calculating: String { t("calculating…", "calcul…") }

    // MARK: - Menu: battery

    public var stateCharging: String { t("charging", "en charge") }
    public var statePluggedIn: String { t("plugged in", "branché") }
    public var stateOnBattery: String { t("on battery", "sur batterie") }

    public func battery(_ percent: Int, state: String) -> String {
        t("Battery: \(self.percent(percent)) — \(state)", "Batterie : \(self.percent(percent)) — \(state)")
    }
    public func liveEstimate(_ value: String) -> String { t("Live estimate: \(value)", "Estimation en direct : \(value)") }
    public func macEstimate(_ value: String) -> String { t("macOS estimate: \(value)", "Estimation macOS : \(value)") }
    public func fullIn(_ value: String) -> String { t("Fully charged in: \(value)", "Charge complète dans : \(value)") }
    public func currentDraw(_ w: Double) -> String { t("Current draw: \(watts(w))", "Consommation actuelle : \(watts(w))") }
    public func chargingPower(_ w: Double) -> String { t("Charging power: \(watts(w))", "Puissance de charge : \(watts(w))") }

    // MARK: - Menu: battery health

    public func capacity(percent pct: Int, fullMah: Double, designMah: Double) -> String {
        t("Capacity: \(percent(pct)) of original (\(integer(fullMah)) / \(integer(designMah)) mAh)",
          "Capacité : \(percent(pct)) de l'origine (\(integer(fullMah)) / \(integer(designMah)) mAh)")
    }
    public func cycles(_ n: Int) -> String { t("Charge cycles: \(n)", "Cycles de charge : \(n)") }
    public func ageMade(_ age: String, made: Date) -> String {
        t("Age: \(age) (made on \(longDate(made)))", "Âge : \(age) (fabriquée le \(longDate(made)))")
    }
    public func ageApprox(_ age: String) -> String { t("Age: about \(age)", "Âge : environ \(age)") }

    // MARK: - Menu: power-hungry apps

    public var hungryHeader: String { t("Apps using the most power — click to quit", "Apps qui consomment le plus — clic pour quitter") }
    public var safariWebPages: String { t("Safari (web pages)", "Pages web (Safari)") }
    public var nothingHungry: String { t("   Nothing power-hungry right now 👍", "   Rien de gourmand en ce moment 👍") }
    public func appCPU(_ name: String, cpu: Double) -> String {
        let value = cpu < 1 ? "< \(percent(1))" : percent(Int(cpu.rounded()))
        return "\(name) — \(value) CPU"
    }
    public func gainIfClosed(_ minutes: Int) -> String { t(" · ≈ +\(duration(minutes)) if closed", " · ≈ +\(duration(minutes)) si fermée") }

    // MARK: - Menu: settings

    public var useLiveEstimate: String { t("Live estimate (reacts fast)", "Estimation en direct (réagit vite)") }
    public var useMacEstimate: String { t("macOS estimate (more stable)", "Estimation macOS (plus stable)") }
    public var showPercent: String { t("Also show percentage", "Afficher aussi le pourcentage") }
    public var hogAlerts: String { t("Alert me when an app drains the battery", "M'alerter quand une app vide la batterie") }
    public func refreshEvery(_ seconds: Int) -> String {
        t("Refresh: every \(seconds) s", "Actualisation : toutes les \(seconds) s")
    }
    public func refreshChoice(_ seconds: Int) -> String {
        switch seconds {
        case 1: return t("Every second", "Chaque seconde")
        case 60: return t("Every minute", "Chaque minute")
        default: return t("Every \(seconds) seconds", "Toutes les \(seconds) secondes")
        }
    }
    public var startAtLogin: String { t("Start at login", "Lancer au démarrage") }
    public var language: String { t("Language", "Langue") }
    public func systemLanguage(_ current: Language) -> String {
        t("System (\(current.nativeName))", "Système (\(current.nativeName))")
    }

    // MARK: - Menu: updates, uninstall, quit

    public var checkNow: String { t("Check for updates", "Rechercher une mise à jour") }
    public var checkAutomatically: String { t("Check for updates automatically (once a day)", "Rechercher les mises à jour automatiquement (une fois par jour)") }
    public func installUpdate(_ version: String) -> String { t("Install update \(version)", "Installer la mise à jour \(version)") }
    public func version(_ v: String) -> String { t("SuperBattery — version \(v)", "SuperBattery — version \(v)") }
    public var uninstall: String { t("Uninstall…", "Désinstaller…") }
    public var quit: String { t("Quit", "Quitter") }

    // MARK: - Dialogs and notifications

    public func hogTitle(_ app: String) -> String { t("\(app) is draining your battery", "\(app) vide ta batterie") }
    public func hogBody(cpu: Int, gainMinutes: Int?) -> String {
        let base = t("It is using \(percent(cpu)) of the processor.", "Elle utilise \(percent(cpu)) du processeur.")
        guard let g = gainMinutes else { return base }
        return base + t(" Closing it would give you about \(duration(g)) more.", " En la fermant, tu gagnerais environ \(duration(g)).")
    }

    public var installedTitle: String { t("SuperBattery is installed", "SuperBattery est installé") }
    public var installedBody: String {
        t("Look at the top right of your screen. It will start automatically with your session.",
          "Regarde en haut à droite de ton écran. Il démarrera automatiquement avec ta session.")
    }
    public var installFailed: String { t("SuperBattery could not be installed", "SuperBattery n'a pas pu être installé") }

    public func updateAvailableTitle(_ version: String) -> String {
        t("SuperBattery \(version) is available", "SuperBattery \(version) est disponible")
    }
    public func updateAvailableBody(current: String) -> String {
        t("You have version \(current). Install it now? SuperBattery will restart.",
          "Tu as la version \(current). L'installer maintenant ? SuperBattery va redémarrer.")
    }
    public var updateNotificationBody: String { t("Click here to install it. For later: open the SuperBattery menu.",
                                                     "Cliquez ici pour l'installer. Pour plus tard : menu de SuperBattery.") }
    public func upToDate(_ version: String) -> String { t("SuperBattery is up to date (version \(version)).", "SuperBattery est à jour (version \(version)).") }
    public var updateCheckFailed: String { t("Could not check for updates", "Impossible de rechercher les mises à jour") }
    public func updateWithdrawn(_ version: String) -> String { t("Update \(version) no longer exists.", "La mise à jour \(version) n'existe plus.") }
    public var updateFailed: String { t("The update failed", "La mise à jour a échoué") }
    public var install: String { t("Install", "Installer") }
    public var later: String { t("Later", "Plus tard") }
    public var ok: String { "OK" }
    public var cancel: String { t("Cancel", "Annuler") }

    public var uninstallTitle: String { t("Uninstall SuperBattery?", "Désinstaller SuperBattery ?") }
    public var uninstallBody: String {
        t("The app, its settings and its startup entry will be removed.",
          "L'app, ses réglages et son lancement au démarrage seront supprimés.")
    }
    public var uninstallButton: String { t("Uninstall", "Désinstaller") }
}
