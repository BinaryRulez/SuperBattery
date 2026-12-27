import AppKit
import BatteryCore

/// One row of the live part of the menu.
struct MenuRow {
    var title = ""
    var bundlePath: String? = nil   // non-nil → clickable row (quits that app)
    var isSeparator = false
    static let separator = MenuRow(isSeparator: true)
}

/// The menu: a live part at the top (battery, health, power-hungry apps), refreshed in place
/// while the menu is open at the same pace as the menu bar, then the settings.
extension AppDelegate {

    // MARK: - Live part

    func liveRows() -> [MenuRow] {
        guard let b = last else { return [] }
        let s = self.s
        var rows: [MenuRow] = []
        func add(_ text: String) { rows.append(MenuRow(title: text)) }

        let state = b.onAC ? (b.charging ? s.stateCharging : s.statePluggedIn) : s.stateOnBattery
        add(s.battery(b.percent, state: state))
        if !b.onAC {
            add(s.liveEstimate(liveMinutes(b).map(s.hoursMinutes) ?? s.calculating))
            add(s.macEstimate(b.macTimeToEmpty.map(s.hoursMinutes) ?? s.calculating))
        } else if b.charging {
            add(s.fullIn(b.macTimeToFull.map(s.hoursMinutes) ?? s.calculating))
        }
        if let w = b.instantWatts, let a = b.amperage {
            add(a < 0 ? s.currentDraw(w) : s.chargingPower(w))
        }
        rows.append(.separator)

        // Battery health
        let beforeHealth = rows.count
        if let full = b.fullMah, let design = b.designMah,
           let pct = Estimates.healthPercent(fullMah: full, designMah: design) {
            add(s.capacity(percent: pct, fullMah: full, designMah: design))
        }
        if let c = b.cycles { add(s.cycles(c)) }
        if let made = b.manufactured {
            add(s.ageMade(s.age(from: made), made: made))
        } else if let h = b.operatingHours {
            add(s.ageApprox(s.age(from: Date(timeIntervalSinceNow: -h * 3600))))
        }
        if rows.count > beforeHealth { rows.append(.separator) }

        // Power-hungry apps. While the menu is open, the displayed order is kept and new apps are
        // added at the end, so a row never switches to another app right when it is clicked.
        add(s.hungryHeader)
        let tops = hunter.top(5)
        if menuOpen {
            for a in tops where shownApps.count < 8 && !shownApps.contains(where: { $0.name == a.name }) {
                shownApps.append(a)
            }
        } else {
            shownApps = tops
        }
        if shownApps.isEmpty { add(s.nothingHungry) }
        for shown in shownApps {
            let a = AppUsage(name: shown.name, bundlePath: shown.bundlePath, cpu: hunter.usage(shown.name)?.cpu ?? 0)
            var text = s.appCPU(displayName(a), cpu: a.cpu)
            if let g = gainMinutes(a, b) { text += s.gainIfClosed(g) }
            if a.cpu >= hogThreshold { text = "⚠︎ " + text }
            rows.append(MenuRow(title: text, bundlePath: a.bundlePath))
        }
        rows.append(.separator)
        return rows
    }

    func configure(_ i: NSMenuItem, _ row: MenuRow) {
        if i.title != row.title { i.title = row.title }
        if (i.representedObject as? String) != row.bundlePath {
            i.representedObject = row.bundlePath
            i.action = row.bundlePath != nil ? #selector(quitApp(_:)) : nil
            i.target = row.bundlePath != nil ? self : nil
            if let p = row.bundlePath {
                let ic = NSWorkspace.shared.icon(forFile: p)
                ic.size = NSSize(width: 16, height: 16)
                i.image = ic
            } else {
                i.image = nil
            }
        }
        i.isEnabled = row.bundlePath != nil
    }

    /// Updates the first rows of the menu in place: only what changed is recreated, so the open
    /// menu does not flicker and the hovered row stays highlighted.
    func syncLiveSection() {
        let rows = liveRows()
        for (idx, row) in rows.enumerated() {
            if idx < liveItems.count && liveItems[idx].isSeparatorItem == row.isSeparator {
                if !row.isSeparator { configure(liveItems[idx], row) }
                continue
            }
            let newItem = row.isSeparator ? NSMenuItem.separator() : NSMenuItem(title: "", action: nil, keyEquivalent: "")
            if !row.isSeparator { configure(newItem, row) }
            if idx < liveItems.count {
                menu.removeItem(liveItems[idx])
                liveItems[idx] = newItem
            } else {
                liveItems.append(newItem)
            }
            menu.insertItem(newItem, at: idx)
        }
        while liveItems.count > rows.count {
            menu.removeItem(liveItems.removeLast())
        }
    }

    // MARK: - NSMenuDelegate

    func menuWillOpen(_ menu: NSMenu) { menuOpen = true }
    func menuDidClose(_ menu: NSMenu) { menuOpen = false }

    func menuNeedsUpdate(_ menu: NSMenu) {
        refresh()
        menu.removeAllItems()
        liveItems = []
        syncLiveSection()
        let s = self.s

        addToggle(s.useLiveEstimate, on: !settings.useMacEstimate, #selector(setLiveEstimate))
        addToggle(s.useMacEstimate, on: settings.useMacEstimate, #selector(setMacEstimate))
        addToggle(s.showPercent, on: settings.showPercent, #selector(togglePercent))
        addToggle(s.hogAlerts, on: settings.huntAlerts, #selector(toggleAlerts))

        let interval = Int(settings.refreshInterval)
        let refreshMenu = NSMenu()
        for seconds in [1, 2, 5, 10, 30, 60] {
            refreshMenu.addItem(actionItem(s.refreshChoice(seconds), #selector(setInterval(_:)), tag: seconds, on: interval == seconds))
        }
        addSubmenu(s.refreshEvery(interval), refreshMenu)

        if AppInfo.isBundled {
            addToggle(s.startAtLogin, on: Installer.startsAtLogin, #selector(toggleStartAtLogin))
        }

        let current = settings.languageChoice
        let languageMenu = NSMenu()
        languageMenu.addItem(actionItem(s.systemLanguage(Language.system()), #selector(setLanguage(_:)), tag: 0, on: current == .system))
        for (i, lang) in Language.allCases.enumerated() {
            languageMenu.addItem(actionItem(lang.nativeName, #selector(setLanguage(_:)), tag: i + 1, on: current == .fixed(lang)))
        }
        addSubmenu(s.language, languageMenu)

        menu.addItem(.separator())
        if let release = updater.available {
            let install = actionItem(s.installUpdate(release.version.description), #selector(installAvailableUpdate))
            install.attributedTitle = NSAttributedString(string: install.title, attributes: [.font: NSFont.boldSystemFont(ofSize: NSFont.systemFontSize)])
            if installingUpdate { install.action = nil }
            menu.addItem(install)
        }
        let check = actionItem(s.checkNow, #selector(checkForUpdatesNow))
        if installingUpdate { check.action = nil }   // greyed out
        menu.addItem(check)
        addToggle(s.checkAutomatically, on: settings.autoUpdateCheck, #selector(toggleAutoUpdate))
        if AppInfo.isBundled {
            menu.addItem(actionItem(s.uninstall, #selector(uninstallApp)))
        }

        menu.addItem(.separator())
        let versionItem = NSMenuItem(title: s.version(AppInfo.version), action: nil, keyEquivalent: "")
        versionItem.isEnabled = false
        menu.addItem(versionItem)
        menu.addItem(actionItem(s.quit, #selector(quitSelf), key: "q"))
    }

    // MARK: - Menu helpers

    func actionItem(_ title: String, _ action: Selector, tag: Int = 0, on: Bool = false, key: String = "") -> NSMenuItem {
        let i = NSMenuItem(title: title, action: action, keyEquivalent: key)
        i.target = self
        i.tag = tag
        i.state = on ? .on : .off
        return i
    }

    func addToggle(_ title: String, on: Bool, _ action: Selector) {
        menu.addItem(actionItem(title, action, on: on))
    }

    func addSubmenu(_ title: String, _ submenu: NSMenu) {
        let i = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        i.submenu = submenu
        menu.addItem(i)
    }

    /// Dialog in front of other windows (the app has no Dock icon).
    @discardableResult
    func alert(_ title: String, _ text: String, buttons: [String]) -> NSApplication.ModalResponse {
        NSApp.activate(ignoringOtherApps: true)
        let a = NSAlert()
        a.messageText = title
        a.informativeText = text
        buttons.forEach { a.addButton(withTitle: $0) }
        return a.runModal()
    }

    // MARK: - Actions

    @objc func quitApp(_ sender: NSMenuItem) {
        guard let path = sender.representedObject as? String else { return }
        for app in NSWorkspace.shared.runningApplications where app.bundleURL?.path == path {
            app.terminate()
        }
    }

    @objc func setLiveEstimate() { settings.useMacEstimate = false; refresh() }
    @objc func setMacEstimate() { settings.useMacEstimate = true; refresh() }
    @objc func togglePercent() { settings.showPercent.toggle(); refresh() }

    @objc func toggleAlerts() {
        settings.huntAlerts.toggle()
        if settings.huntAlerts { askNotificationPermission() }
        refresh()
    }

    @objc func setInterval(_ sender: NSMenuItem) {
        settings.refreshInterval = Double(sender.tag)
        startRefreshTimer()
        refresh()
    }

    @objc func toggleStartAtLogin() {
        let on = !Installer.startsAtLogin
        settings.startAtLogin = on
        Installer.setStartsAtLogin(on)
    }

    @objc func setLanguage(_ sender: NSMenuItem) {
        let all = Language.allCases
        settings.languageChoice = (1...all.count).contains(sender.tag) ? .fixed(all[sender.tag - 1]) : .system
        refresh()
    }

    @objc func toggleAutoUpdate() { settings.autoUpdateCheck.toggle() }

    @objc func checkForUpdatesNow() {
        let before = updater.available
        updater.check { [weak self] result in
            guard let self = self else { return }
            let s = self.s
            switch result {
            case .success(let release?):
                self.offerUpdate(release)
            case .success(nil):
                self.settings.lastUpdateCheck = Date()
                if let before = before { self.updateWithdrawn(before) } else { self.alert(s.upToDate(AppInfo.version), "", buttons: [s.ok]) }
            case .failure(let error):
                self.alert(s.updateCheckFailed, error.localizedDescription, buttons: [s.ok])
            }
        }
    }

    /// "Later" leaves "Install update" in the menu.
    func offerUpdate(_ release: Updater.Release) {
        let s = self.s
        let answer = alert(s.updateAvailableTitle(release.version.description),
                           s.updateAvailableBody(current: AppInfo.version),
                           buttons: [s.install, s.later])
        if answer == .alertFirstButtonReturn { installAvailableUpdate() }
    }

    /// From the menu, or a click on the notification.
    @objc func installAvailableUpdate() {
        guard let offered = updater.available, !installingUpdate else { return }
        installingUpdate = true
        // Looked up again: it may have been withdrawn, or replaced by a newer one.
        updater.check { [weak self] result in
            guard let self = self else { return }
            switch result {
            case .success(let release?):
                self.updater.install(release) { [weak self] error in
                    guard let self = self else { return }
                    guard let error = error else {
                        NSApp.terminate(nil)   // the new version starts once this one has quit
                        return
                    }
                    self.installingUpdate = false
                    if case Updater.UpdateError.withdrawn = error {
                        self.updateWithdrawn(offered)
                    } else {
                        self.alert(self.s.updateFailed, error.localizedDescription, buttons: [self.s.ok])
                    }
                }
            case .success(nil):
                self.installingUpdate = false
                self.updateWithdrawn(offered)
            case .failure(let error):
                self.installingUpdate = false
                self.alert(self.s.updateFailed, error.localizedDescription, buttons: [self.s.ok])
            }
        }
    }

    private func updateWithdrawn(_ release: Updater.Release) {
        updater.forgetAvailable()
        alert(s.updateWithdrawn(release.version.description), "", buttons: [s.ok])
    }

    @objc func uninstallApp() {
        let s = self.s
        let answer = alert(s.uninstallTitle, s.uninstallBody, buttons: [s.uninstallButton, s.cancel])
        guard answer == .alertFirstButtonReturn else { return }
        Installer.uninstall()
        NSApp.terminate(nil)
    }

    /// "Quit" also removes the startup entry; it comes back the next time the app is opened.
    @objc func quitSelf() {
        if AppInfo.isBundled { Installer.setStartsAtLogin(false) }
        NSApp.terminate(nil)
    }
}
