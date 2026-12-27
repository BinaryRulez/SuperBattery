import AppKit
import IOKit.ps
import UserNotifications
import BatteryCore

/// Sustained CPU (% of one core) above which an app is considered power-hungry.
let hogThreshold = 60.0

private let batteryChanged = Notification.Name("SuperBatteryBatteryChanged")

/// Menu bar item, timers and battery-life computation. The menu itself is in Menu.swift.
final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate, UNUserNotificationCenterDelegate {
    let settings = Settings()
    let hunter = EnergyHunter()
    let updater = Updater()
    var installingUpdate = false
    private var announcedVersion: String?

    /// Set by main.swift when the app was just installed (shows a notification).
    var justInstalled = false

    var item: NSStatusItem!
    let menu = NSMenu()

    // Battery state
    var last: Battery?
    var smoothedDraw: Double?    // smoothed power draw, mA
    var lastDrawSample: Date?
    var lastOnAC: Bool?

    // Timers
    var refreshTimer: Timer?
    var hunterTimer: Timer?
    var updateTimer: Timer?
    var lastAlert: [String: Date] = [:]

    // Open menu: its first rows are updated in place at each refresh (see Menu.swift)
    var menuOpen = false
    var liveItems: [NSMenuItem] = []
    var shownApps: [AppUsage] = []

    /// Texts in the current language.
    var s: Strings { Strings(settings.languageChoice.resolved) }

    // MARK: - Launch

    func applicationDidFinishLaunching(_ notification: Notification) {
        item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        item.button?.imagePosition = .imageLeading
        item.button?.font = NSFont.monospacedDigitSystemFont(ofSize: NSFont.systemFontSize, weight: .regular)
        menu.delegate = self
        item.menu = menu

        // React immediately when the charger is plugged in or out, menu open or not
        NotificationCenter.default.addObserver(self, selector: #selector(refresh), name: batteryChanged, object: nil)
        if let src = IOPSNotificationCreateRunLoopSource({ _ in
            NotificationCenter.default.post(name: Notification.Name("SuperBatteryBatteryChanged"), object: nil)
        }, nil)?.takeRetainedValue() {
            CFRunLoopAddSource(CFRunLoopGetMain(), src, .commonModes)
        }

        askNotificationPermission()
        hunter.sample()
        hunterTimer = repeatingTimer(5, #selector(huntTick))
        startRefreshTimer()
        refresh()

        if AppInfo.isBundled && Installer.isInstalledCopy {
            // Installed by install.sh rather than by a double-click: replace the former versions here.
            Installer.removeLegacyApps()
            if settings.startAtLogin { Installer.setStartsAtLogin(true) }
        }
        if justInstalled {
            notify(title: s.installedTitle, body: s.installedBody)
        }
        startUpdateChecks()
    }

    func repeatingTimer(_ seconds: Double, _ selector: Selector) -> Timer {
        let t = Timer(timeInterval: seconds, target: self, selector: selector, userInfo: nil, repeats: true)
        RunLoop.main.add(t, forMode: .common)   // also fires while the menu is open
        return t
    }

    func startRefreshTimer() {
        refreshTimer?.invalidate()
        refreshTimer = repeatingTimer(settings.refreshInterval, #selector(refresh))
    }

    // MARK: - Notifications

    /// Notifications need a real .app bundle (not available with `swift run`).
    private var canNotify: Bool { AppInfo.isBundled }

    func askNotificationPermission() {
        guard canNotify else { return }
        UNUserNotificationCenter.current().delegate = self
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { _, _ in }
    }

    func notify(title: String, body: String, id: String = UUID().uuidString) {
        guard canNotify else { return }
        let c = UNMutableNotificationContent()
        c.title = title
        c.body = body
        c.sound = .default
        UNUserNotificationCenter.current().add(UNNotificationRequest(identifier: id, content: c, trigger: nil))
    }

    private static let updateNotification = "update"

    /// A click on "SuperBattery x.y.z is available" installs it.
    func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse,
                                withCompletionHandler completionHandler: @escaping () -> Void) {
        let clicked = response.actionIdentifier == UNNotificationDefaultActionIdentifier
            && response.notification.request.identifier == AppDelegate.updateNotification
        DispatchQueue.main.async { [weak self] in
            if clicked { self?.installAvailableUpdate() }
            completionHandler()
        }
    }

    // MARK: - Battery life

    /// Current draw in watts (smoothed when available).
    func watts(_ b: Battery) -> Double? {
        guard let v = b.voltage else { return nil }
        if let d = smoothedDraw { return d * v / 1_000_000 }
        if let a = b.amperage, a < 0 { return -a * v / 1_000_000 }
        return nil
    }

    /// Live estimate: remaining charge / smoothed draw.
    func liveMinutes(_ b: Battery) -> Int? {
        guard let draw = smoothedDraw, let mah = b.remainingMah else { return nil }
        return Estimates.minutesLeft(remainingMah: mah, drawMa: draw)
    }

    /// Battery life gained (minutes) by closing this app — estimate.
    func gainMinutes(_ a: AppUsage, _ b: Battery) -> Int? {
        guard !b.onAC, let p = watts(b), let rem = liveMinutes(b) ?? b.macTimeToEmpty else { return nil }
        return Estimates.gainMinutes(totalWatts: p, minutesLeft: rem, appCPU: a.cpu, totalCPU: hunter.totalCPU)
    }

    func displayName(_ a: AppUsage) -> String {
        a.name == EnergyHunter.webPagesName ? s.safariWebPages : a.name
    }

    @objc func refresh() {
        let s = self.s
        guard let b = Battery.read() else {
            item.button?.image = nil
            item.button?.title = s.noBattery
            return
        }
        if lastOnAC != b.onAC { smoothedDraw = nil; lastOnAC = b.onAC }
        if !b.onAC, let a = b.amperage, a < 0 {
            let now = Date()
            if let previous = smoothedDraw, let t0 = lastDrawSample {
                smoothedDraw = Estimates.smooth(previous: previous, sample: -a, elapsed: now.timeIntervalSince(t0))
            } else {
                smoothedDraw = -a
            }
            lastDrawSample = now
        }
        last = b

        var text: String
        var percentShown = false
        if b.onAC {
            if b.charging {
                text = b.macTimeToFull.map(s.hoursMinutes) ?? "…"
            } else {
                text = s.percent(b.percent)
                percentShown = true
            }
        } else {
            let live = liveMinutes(b)
            let mins = settings.useMacEstimate ? (b.macTimeToEmpty ?? live) : (live ?? b.macTimeToEmpty)
            text = mins.map(s.hoursMinutes) ?? s.calculating
        }
        if settings.showPercent && !percentShown { text += " · " + s.percent(b.percent) }
        if settings.huntAlerts && !b.onAC, let worst = hunter.top(1).first, worst.cpu >= hogThreshold {
            text = "⚠︎ " + text
        }
        item.button?.title = " " + text
        item.button?.image = icon(for: b)
        if menuOpen { syncLiveSection() }
    }

    func icon(for b: Battery) -> NSImage? {
        let name: String
        if b.onAC {
            name = "battery.100percent.bolt"
        } else {
            switch b.percent {
            case ..<13: name = "battery.0percent"
            case ..<38: name = "battery.25percent"
            case ..<63: name = "battery.50percent"
            case ..<88: name = "battery.75percent"
            default: name = "battery.100percent"
            }
        }
        let img = NSImage(systemSymbolName: name, accessibilityDescription: "Battery")
        img?.isTemplate = true
        return img
    }

    // MARK: - Power-hungry apps

    @objc func huntTick() {
        hunter.sample()
        guard settings.huntAlerts, let b = last, !b.onAC else { return }
        for a in hunter.top(3) where a.cpu >= hogThreshold {
            if let t = lastAlert[a.name], Date().timeIntervalSince(t) < 1800 { continue }
            lastAlert[a.name] = Date()
            notify(title: s.hogTitle(displayName(a)),
                   body: s.hogBody(cpu: Int(a.cpu.rounded()), gainMinutes: gainMinutes(a, b)))
        }
    }

    // MARK: - Updates

    private func startUpdateChecks() {
        guard AppInfo.isBundled else { return }
        // Checks every hour whether the daily check is due (survives sleep and long sessions)
        updateTimer = repeatingTimer(3600, #selector(autoUpdateCheck))
        DispatchQueue.main.asyncAfter(deadline: .now() + 15) { [weak self] in self?.autoUpdateCheck() }
    }

    @objc func autoUpdateCheck() {
        guard settings.autoUpdateCheck else { return }
        if let lastCheck = settings.lastUpdateCheck, Date().timeIntervalSince(lastCheck) < 23 * 3600 { return }
        updater.check { [weak self] result in
            guard let self = self, case .success(let release) = result else { return }
            guard let version = release?.version.description else {
                self.settings.lastUpdateCheck = Date()
                return
            }
            // An update that is waiting is looked up again at the next start, so that it comes back to the menu.
            guard self.announcedVersion != version else { return }
            self.announcedVersion = version
            self.notify(title: self.s.updateAvailableTitle(version), body: self.s.updateNotificationBody, id: AppDelegate.updateNotification)
        }
    }
}
