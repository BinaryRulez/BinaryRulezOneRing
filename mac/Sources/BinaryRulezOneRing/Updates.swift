import AppKit
import UserNotifications

/// The update of the ring itself, the same way as in every BinaryRulez app: a click on the notification installs it,
/// and "Install update x.y.z" stays in the menu for later.
@MainActor
final class Updates: NSObject, UNUserNotificationCenterDelegate {
    private static let updateNotification = "update"

    private(set) var available: Version?
    private var working = false
    /// Why an update cannot start now.
    var obstacle: () -> String? = { nil }
    /// A click on another notification.
    var otherClick: () -> Void = {}

    var menuTitle: String {
        available.map { T("Installer la mise à jour \($0) de l'Anneau", "Install update \($0) of the ring") }
            ?? T("Rechercher une mise à jour de l'Anneau", "Check for updates of the ring")
    }

    func menuClicked() async { available == nil ? await search(asked: true) : await install() }

    // MARK: - Update

    private func newer() async throws -> Version? {
        guard let latest = try await Web.latestVersion(of: AppInfo.name, tagPrefix: "v"), latest > AppInfo.version else { return nil }
        return latest
    }

    /// - Parameter asked: by the user, who then gets an answer in any case.
    func search(asked: Bool) async {
        guard !working else { return }
        working = true
        defer { working = false }
        do {
            let found = try await newer()
            let known = available
            available = found
            if let found = found {
                guard asked || found != known else { return }
                notify("\(AppInfo.name) \(found)" + T(" est disponible", " is available"),
                       T("Clique ici pour l'installer. Pour plus tard : clic droit sur l'icône.", "Click here to install it. For later: right-click the icon."),
                       id: Updates.updateNotification, important: asked)
            } else if asked {
                notify(AppInfo.name, T("C'est déjà la dernière version (", "This is already the latest version (") + "\(AppInfo.version)).", important: true)
            }
        } catch {
            if asked { notify(AppInfo.name, T("Impossible de rechercher une mise à jour : ", "Could not check for updates: ") + error.localizedDescription, important: true) }
        }
    }

    func install() async {
        guard let offered = available, !working else { return }
        if let obstacle = obstacle() { return notify(AppInfo.name, obstacle, important: true) }
        working = true
        defer { working = false }
        do {
            // Looked up again: it may have been withdrawn since.
            guard let latest = try await newer() else {
                available = nil
                return notify(AppInfo.name, T("La mise à jour \(offered) n'existe plus.", "Update \(offered) no longer exists."), important: true)
            }
            notify("\(AppInfo.name) \(latest)", T("Téléchargement de la mise à jour…", "Downloading the update…"))
            try await Updates.reinstall([:])
        } catch {
            notify(AppInfo.name, T("La mise à jour a échoué : ", "The update failed: ") + error.localizedDescription, important: true)
        }
    }

    /// Runs the install script that came with this app. It closes this copy when the new one is ready, so an update never gets past this.
    static func reinstall(_ environment: [String: String]) async throws {
        guard let script = Bundle.main.url(forResource: "install", withExtension: "sh") else { throw Computer.Failure(text: "install.sh") }
        environment.forEach { setenv($0.key, $0.value, 1) }
        let result = await Shell.run("/bin/bash", [script.path])
        guard result.status == 0 else { throw Computer.Failure(text: Shell.error(in: result.output)) }
    }

    // MARK: - Notifications

    func start() {
        guard AppInfo.isBundled else { return }
        UNUserNotificationCenter.current().delegate = self
        Task { _ = try? await UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) }
    }

    /// - Parameter important: shown in a message box when the user has turned notifications off.
    func notify(_ title: String, _ text: String, id: String = "message", important: Bool = false) {
        guard AppInfo.isBundled else { return }
        Task {
            let center = UNUserNotificationCenter.current()
            if await center.notificationSettings().authorizationStatus == .authorized {
                let content = UNMutableNotificationContent()
                content.title = title
                content.body = text
                center.removeDeliveredNotifications(withIdentifiers: [id])
                try? await center.add(UNNotificationRequest(identifier: id, content: content, trigger: nil))
            } else if important {
                let isUpdate = id == Updates.updateNotification
                let alert = NSAlert()
                alert.messageText = title
                alert.informativeText = isUpdate ? "" : text
                if isUpdate { alert.addButton(withTitle: T("Installer", "Install")); alert.addButton(withTitle: T("Plus tard", "Later")) }
                NSApp.activate(ignoringOtherApps: true)
                if alert.runModal() == .alertFirstButtonReturn && isUpdate { await install() }
            }
        }
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse,
                                            withCompletionHandler done: @escaping () -> Void) {
        let clicked = response.actionIdentifier == UNNotificationDefaultActionIdentifier
        let isUpdate = response.notification.request.identifier == "update"
        Task { @MainActor in
            if clicked && isUpdate { await self.install() } else if clicked { self.otherClick() }
        }
        done()
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification,
                                            withCompletionHandler done: @escaping (UNNotificationPresentationOptions) -> Void) {
        done([.banner, .list])
    }
}
