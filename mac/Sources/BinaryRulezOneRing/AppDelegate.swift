import AppKit
import ServiceManagement
import SwiftUI

/// Escape and Command-W close the window; the app stays in the menu bar.
final class RingWindow: NSWindow {
    override func cancelOperation(_ sender: Any?) { close() }

    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        guard event.modifierFlags.intersection(.deviceIndependentFlagsMask) == .command, event.charactersIgnoringModifiers == "w" else { return super.performKeyEquivalent(with: event) }
        close()
        return true
    }
}

final class ActionItem: NSMenuItem {
    private let run: () -> Void

    init(_ title: String, checked: Bool = false, enabled: Bool = true, image: NSImage? = nil, _ run: @escaping () -> Void) {
        self.run = run
        super.init(title: title, action: #selector(clicked), keyEquivalent: "")
        target = self
        state = checked ? .on : .off
        isEnabled = enabled
        self.image = image
    }

    required init(coder: NSCoder) { fatalError("not used") }

    @objc private func clicked() { run() }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    private let ring = Ring(Catalog.listed)
    private let updates = Updates()
    private var icon: NSStatusItem!
    private var window: RingWindow!
    private var timer: Timer?
    private var lastDailyCheck = Date.distantPast

    func applicationDidFinishLaunching(_ notification: Notification) {
        icon = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        icon.button?.image = Pictures.menuBar
        icon.button?.setAccessibilityLabel(AppInfo.name)
        icon.button?.target = self
        icon.button?.action = #selector(iconClicked)
        icon.button?.sendAction(on: [.leftMouseUp, .rightMouseUp])

        makeWindow()
        updates.obstacle = { [ring] in
            ring.busy ? T("Attends la fin des installations en cours, puis réessaie.", "Wait for the current installations to finish, then try again.") : nil
        }
        updates.otherClick = { [weak self] in self?.showWindow() }
        updates.start()

        // Opening the app again turns the automatic start back on.
        if AppInfo.isInstalledCopy { try? SMAppService.mainApp.register() }
        if !Settings.alreadySeen || CommandLine.arguments.contains("--show") {
            Settings.alreadySeen = true
            showWindow()
        } else { check() }

        // Every hour, sees whether the daily check is due: this survives the sleep of the Mac.
        timer = Timer.scheduledTimer(withTimeInterval: 3600, repeats: true) { [weak self] _ in Task { @MainActor in self?.checkEveryDay() } }
        DispatchQueue.main.asyncAfter(deadline: .now() + 60) { [weak self] in self?.checkEveryDay() }
    }

    /// The app is opened while it runs already.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
        showWindow()
        return false
    }

    private func checkEveryDay() {
        guard Settings.autoUpdate, Date().timeIntervalSince(lastDailyCheck) > 23 * 3600 else { return }
        lastDailyCheck = Date()
        Task {
            await updates.search(asked: false)
            check()
        }
    }

    // MARK: - Window

    private func makeWindow() {
        window = RingWindow(contentRect: NSRect(x: 0, y: 0, width: 600, height: Settings.windowHeight), styleMask: [.titled, .closable, .resizable], backing: .buffered, defer: true)
        window.title = AppInfo.name
        window.isReleasedWhenClosed = false
        window.appearance = NSAppearance(named: .darkAqua)
        window.backgroundColor = NSColor(Theme.back)
        window.titlebarAppearsTransparent = true
        window.collectionBehavior = [.moveToActiveSpace, .fullScreenNone]
        window.delegate = self
        let content = NSHostingView(rootView: RingView(ring: ring, actions: RingActions(
            check: { [weak self] in self?.check() },
            install: { [weak self] in self?.install($0) },
            open: { [weak self] in self?.open($0) },
            uninstall: { [weak self] in self?.uninstallApp($0) },
            page: { NSWorkspace.shared.open($0.app.page) })))
        content.sizingOptions = [] // windowWillResize decides
        window.contentView = content
    }

    /// Only the height can be changed.
    func windowWillResize(_ sender: NSWindow, to size: NSSize) -> NSSize {
        NSSize(width: 600, height: max(size.height, 300 + sender.frame.height - sender.contentLayoutRect.height))
    }

    /// The green button: as high as the screen, at the same place.
    func windowWillUseStandardFrame(_ window: NSWindow, defaultFrame: NSRect) -> NSRect {
        NSRect(x: window.frame.minX, y: defaultFrame.minY, width: 600, height: defaultFrame.height)
    }

    func windowDidResize(_ notification: Notification) {
        if window.isVisible { Settings.windowHeight = window.contentLayoutRect.height } // else the screen has decided, not the user
    }

    /// Under the menu bar, on the side of the icon.
    private func showWindow() {
        if !window.isVisible, let area = (icon.button?.window?.screen ?? NSScreen.main)?.visibleFrame {
            let title = window.frame.height - window.contentLayoutRect.height
            window.setContentSize(NSSize(width: 600, height: min(max(Settings.windowHeight, 300), area.height - title - 16)))
            window.setFrameTopLeftPoint(NSPoint(x: area.maxX - window.frame.width - 12, y: area.maxY - 8))
        }
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
        follow()
    }

    @objc private func iconClicked() {
        let event = NSApp.currentEvent
        if event?.type == .rightMouseUp || event?.modifierFlags.contains(.control) == true {
            icon.menu = makeMenu() // only for this click: a left click opens the window
            icon.button?.performClick(nil)
            icon.menu = nil
        } else if window.isVisible && NSApp.isActive { window.close() } else { showWindow() }
    }

    // MARK: - Apps

    /// The versions are looked up again when they are more than ten minutes old.
    private func follow() {
        if let date = ring.lastCheck, Date().timeIntervalSince(date) < 600 { ring.look() } else { check() }
    }

    private func check() {
        Task {
            await ring.check()
            await Pictures.fetch(ring.apps.map(\.app))
            ring.look() // shows the new icons
        }
    }

    private func install(_ apps: [AppState]) {
        guard !apps.isEmpty else { return }
        Task {
            let failed = await ring.install(apps)
            guard !window.isVisible else { return } // the window already shows it
            let names = (failed.isEmpty ? apps : failed).map(\.app.name).joined(separator: ", ")
            updates.notify(AppInfo.name, (failed.isEmpty ? T("En place : ", "Ready: ") : T("Échec : ", "Failed: ")) + names, important: !failed.isEmpty)
        }
    }

    private func open(_ app: AppState) { Task { await ring.open(app) } }

    private func uninstallApp(_ state: AppState) {
        guard confirm(T("Désinstaller \(state.app.name) ?", "Uninstall \(state.app.name)?"), T("Ses réglages seront supprimés aussi.", "Its settings will be removed too.")) else { return }
        Task { await ring.uninstall(state) }
    }

    private func confirm(_ title: String, _ text: String) -> Bool {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = text
        alert.addButton(withTitle: T("Désinstaller", "Uninstall"))
        alert.addButton(withTitle: T("Annuler", "Cancel"))
        NSApp.activate(ignoringOtherApps: true)
        return alert.runModal() == .alertFirstButtonReturn
    }

    // MARK: - Menu

    private func makeMenu() -> NSMenu {
        ring.look()
        let menu = NSMenu()
        menu.autoenablesItems = false
        let missing = ring.missing, outdated = ring.outdated
        func title(_ text: String, _ apps: [AppState]) -> String { apps.isEmpty ? text : text + " (\(apps.count))" }

        menu.addItem(ActionItem(T("Ouvrir l'Anneau", "Open the ring")) { [weak self] in self?.showWindow() })
        menu.addItem(.separator())
        menu.addItem(ActionItem(title(T("Tout installer", "Install all"), missing), enabled: !missing.isEmpty) { [weak self] in self?.install(missing) })
        menu.addItem(ActionItem(title(T("Tout mettre à jour", "Update all"), outdated), enabled: !outdated.isEmpty) { [weak self] in self?.install(outdated) })
        menu.addItem(appMenu(T("Installer", "Install"), ring.apps.filter(\.canInstall)) { [weak self] in self?.install([$0]) })
        menu.addItem(appMenu(T("Mettre à jour", "Update"), outdated) { [weak self] in self?.install([$0]) })
        menu.addItem(appMenu(T("Ouvrir", "Open"), ring.apps.filter(\.canOpen)) { [weak self] in self?.open($0) })
        menu.addItem(.separator())
        menu.addItem(ActionItem(updates.menuTitle) { [weak self] in Task { await self?.updates.menuClicked() } })
        menu.addItem(ActionItem(T("Rechercher chaque jour", "Check every day"), checked: Settings.autoUpdate) { Settings.autoUpdate.toggle() })
        menu.addItem(subMenu("Language / Langue", [("auto", T("Automatique", "Automatic")), ("fr", "Français"), ("en", "English")].map { code, name in
            ActionItem(name, checked: Settings.language == code) { [weak self] in
                Settings.language = code
                Texts.use(code)
                self?.ring.language = code
            }
        }))
        menu.addItem(ActionItem("\(AppInfo.name) \(AppInfo.version)" + T(" sur GitHub", " on GitHub")) { NSWorkspace.shared.open(AppInfo.repositoryURL) })
        menu.addItem(ActionItem(T("Désinstaller…", "Uninstall…")) { [weak self] in self?.uninstall() })
        menu.addItem(ActionItem(T("Quitter", "Quit")) { [weak self] in self?.quit() })
        return menu
    }

    private func appMenu(_ title: String, _ apps: [AppState], _ action: @escaping (AppState) -> Void) -> NSMenuItem {
        subMenu(title, apps.map { state in ActionItem(state.app.name, image: Pictures.menuIcon(state.app)) { action(state) } })
    }

    private func subMenu(_ title: String, _ items: [NSMenuItem]) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        item.isEnabled = !items.isEmpty
        let menu = NSMenu()
        menu.autoenablesItems = false
        items.forEach(menu.addItem)
        item.submenu = menu
        return item
    }

    // MARK: - End

    /// Closes, and does not start with the next session.
    private func quit() {
        if AppInfo.isInstalledCopy { try? SMAppService.mainApp.unregister() }
        NSApp.terminate(nil)
    }

    private func uninstall() {
        guard confirm(T("Désinstaller BinaryRulezOneRing ?", "Uninstall BinaryRulezOneRing?"),
                      T("L'appli, ses réglages et son démarrage automatique seront supprimés. Les applications qu'elle a installées restent.",
                        "The app, its settings and its automatic start will be removed. The apps it has installed stay.")) else { return }
        AppDelegate.removeTraces()
        try? FileManager.default.removeItem(at: AppInfo.installURL)
        NSApp.terminate(nil)
    }

    /// Everything but the app itself.
    static func removeTraces() {
        try? SMAppService.mainApp.unregister()
        UserDefaults.standard.removePersistentDomain(forName: AppInfo.bundleID)
    }
}
