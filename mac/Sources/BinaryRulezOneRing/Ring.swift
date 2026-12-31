import Foundation

enum Step { case none, waiting, installing, removing }

/// One app and where it stands on this Mac.
struct AppState: Identifiable {
    var app: MacApp
    var installed: Version?
    /// Nil as long as GitHub has not answered.
    var latest: Version?
    var running = false
    /// The hardware it is made for is here.
    var suits = true
    var step = Step.none
    var error: String?

    var id: String { app.id }
    var isBusy: Bool { step != .none }
    /// macOS is recent enough.
    var isSupported: Bool { Computer.system >= app.minimumSystem }
    var canInstall: Bool { installed == nil && latest != nil && !isBusy && isSupported }
    var canUpdate: Bool {
        guard let installed = installed, let latest = latest else { return false }
        return latest > installed && !isBusy && isSupported
    }
    /// Opening does something: it is closed, or it has a window.
    var canOpen: Bool { installed != nil && !isBusy && (app.hasWindow || !running) }
}

/// One ring to install them all.
@MainActor
final class Ring: ObservableObject {
    @Published private(set) var apps: [AppState]
    @Published private(set) var checking = false
    /// The last check could not reach GitHub.
    @Published private(set) var offline = false
    @Published private(set) var lastCheck: Date?
    /// Changes with the language, so that the window is written again.
    @Published var language = Settings.language

    private var working = false

    init(_ apps: [MacApp]) { self.apps = apps.map { AppState(app: $0) } }

    var busy: Bool { apps.contains(where: \.isBusy) }
    /// What "Install all" installs: an app made for other hardware is left out.
    var missing: [AppState] { apps.filter { $0.canInstall && $0.suits } }
    var outdated: [AppState] { apps.filter(\.canUpdate) }

    /// The state of the whole, in a few words.
    var summary: String {
        let busy = apps.filter(\.isBusy).count
        if busy > 0 { return T("Travail en cours : ", "In progress: ") + "\(busy) " + (busy > 1 ? T("applications", "apps") : T("application", "app")) }
        if offline { return T("GitHub ne répond pas. Vérifie ta connexion Internet.", "GitHub does not answer. Check your Internet connection.") }
        if checking && apps.allSatisfy({ $0.latest == nil }) { return T("Recherche des dernières versions…", "Looking for the latest versions…") }
        var parts: [String] = []
        if !missing.isEmpty { parts.append("\(missing.count)" + T(" à installer", " to install")) }
        if !outdated.isEmpty { parts.append("\(outdated.count)" + T(" à mettre à jour", " to update")) }
        return parts.isEmpty ? T("Tout est installé et à jour.", "Everything is installed and up to date.") : parts.joined(separator: " · ")
    }

    private func change(_ id: String, _ action: (inout AppState) -> Void) {
        if let index = apps.firstIndex(where: { $0.id == id }) { action(&apps[index]) }
    }

    /// Reads what is installed and running. Quick, without the Internet.
    func look() {
        for state in apps where !state.isBusy { look(at: state.app) }
    }

    private func look(at app: MacApp) {
        change(app.id) {
            $0.installed = Computer.installedVersion(app)
            $0.running = !Computer.instances(app).isEmpty
            $0.suits = Computer.has(app.needs)
        }
    }

    /// Asks GitHub for the list of apps and their latest versions.
    func check(_ readCatalog: () async -> [MacApp] = Catalog.latest) async {
        guard !checking else { return }
        checking = true
        defer { checking = false }
        merge(await readCatalog())
        look()
        var answers = 0
        await withTaskGroup(of: (String, Version?, Bool).self) { group in
            for app in apps.map(\.app) {
                group.addTask {
                    do { return (app.id, try await Web.latestVersion(of: app.id, tagPrefix: app.tagPrefix), true) }
                    catch { return (app.id, nil, false) }
                }
            }
            for await (id, version, answered) in group where answered { // else the version known before is kept
                answers += 1
                change(id) { $0.latest = version }
            }
        }
        offline = answers == 0
        if !offline { lastCheck = Date() }
    }

    private func merge(_ list: [MacApp]) {
        let before = apps
        apps = list.map { app in
            var state = before.first { $0.id == app.id } ?? AppState(app: app)
            state.app = app
            return state
        } + before.filter { state in state.isBusy && !list.contains { $0.id == state.id } }
    }

    /// Installs or updates these apps, one after the other.
    /// - Returns: the ones that failed.
    @discardableResult
    func install(_ wanted: [AppState]) async -> [AppState] {
        let ids = wanted.map(\.id).filter { id in apps.contains { $0.id == id && ($0.canInstall || $0.canUpdate) } }
        for id in ids { change(id) { $0.error = nil; $0.step = .waiting } }
        while working { try? await Task.sleep(nanoseconds: 200_000_000) }
        working = true
        defer { working = false }
        for id in ids {
            guard let app = apps.first(where: { $0.id == id })?.app else { continue }
            change(id) { $0.step = .installing }
            var error: String?
            do { try await Computer.install(app) } catch let failure { error = failure.localizedDescription }
            await finish(app) { state in
                guard error == nil, let latest = state.latest else { return error }
                return (state.installed ?? Version(0, 0, 0)) < latest ? T("l'installateur n'a pas abouti", "the installer did not finish") : nil
            }
        }
        return apps.filter { ids.contains($0.id) && $0.error != nil }
    }

    func uninstall(_ state: AppState) async {
        guard let app = apps.first(where: { $0.id == state.id && $0.installed != nil && !$0.isBusy })?.app else { return }
        change(app.id) { $0.error = nil; $0.step = .removing }
        var error: String?
        do { try await Computer.uninstall(app) } catch let failure { error = failure.localizedDescription }
        await finish(app) { $0.installed != nil ? error ?? T("toujours là", "still there") : nil }
    }

    func open(_ state: AppState) async {
        do { try await Computer.open(state.app) } catch { change(state.id) { $0.error = T("Échec : ", "Failed: ") + error.localizedDescription } }
        try? await Task.sleep(nanoseconds: 1_000_000_000)
        if !busy { look() }
    }

    /// - Parameter problem: what is wrong with the state read afterwards.
    private func finish(_ app: MacApp, _ problem: (AppState) -> String?) async {
        try? await Task.sleep(nanoseconds: 1_500_000_000) // the time to start, or to go
        look(at: app)
        change(app.id) {
            $0.error = problem($0).map { T("Échec : ", "Failed: ") + $0 }
            $0.step = .none
        }
    }
}
