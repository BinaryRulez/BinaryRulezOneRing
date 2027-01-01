import SwiftUI

/// The colours of the other BinaryRulez windows, with the gold of the ring.
enum Theme {
    private static func rgb(_ r: Double, _ g: Double, _ b: Double) -> Color { Color(.sRGB, red: r / 255, green: g / 255, blue: b / 255) }
    static let back = rgb(24, 27, 36), card = rgb(38, 43, 56), cardHover = rgb(52, 58, 75), track = rgb(60, 66, 84)
    static let fore = rgb(240, 242, 247), muted = rgb(170, 176, 190), off = rgb(115, 121, 137)
    static let accent = rgb(255, 190, 60), accentHover = rgb(255, 208, 110), bad = rgb(255, 110, 100)
}

/// Gold when it is the thing to do.
struct FlatButton: ButtonStyle {
    var golden = false
    var onCard = false
    @Environment(\.isEnabled) private var enabled
    @State private var hover = false

    func makeBody(configuration: Configuration) -> some View {
        let lit = enabled && (hover || configuration.isPressed), gold = golden && enabled
        let plain = onCard ? (lit ? Theme.track : Theme.cardHover) : (lit ? Theme.cardHover : Theme.card)
        configuration.label
            .lineLimit(1)
            .foregroundColor(!enabled ? Theme.off : gold ? .black : Theme.fore)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(RoundedRectangle(cornerRadius: 7).fill(gold ? (lit ? Theme.accentHover : Theme.accent) : plain))
            .contentShape(Rectangle())
            .onHover { hover = $0 }
    }
}

/// What the window asks for.
struct RingActions {
    var check: () -> Void
    var install: ([AppState]) -> Void
    var open, uninstall, page: (AppState) -> Void
}

/// What is left to install at the top, one line per app below.
struct RingView: View {
    @ObservedObject var ring: Ring
    let actions: RingActions

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 12) {
                Image(nsImage: Pictures.ring).resizable().interpolation(.high).frame(width: 72, height: 72).accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 4) {
                    Text(AppInfo.name).font(.system(size: 21, weight: .semibold)).foregroundColor(Theme.accent)
                    Text(ring.summary).font(.system(size: 13)).foregroundColor(Theme.muted)
                }
            }
            HStack(spacing: 8) {
                Button(T("Tout installer", "Install all") + count(ring.missing)) { actions.install(ring.missing) }
                    .buttonStyle(FlatButton(golden: true)).disabled(ring.missing.isEmpty)
                Button(T("Tout mettre à jour", "Update all") + count(ring.outdated)) { actions.install(ring.outdated) }
                    .buttonStyle(FlatButton(golden: true)).disabled(ring.outdated.isEmpty)
            }
            .font(.system(size: 13, weight: .semibold)).frame(height: 38)
            ScrollView {
                LazyVStack(spacing: 6) {
                    ForEach(ring.apps) { AppRow(state: $0, actions: actions) }
                }
            }
            HStack {
                Text(footer).font(.system(size: 11)).foregroundColor(Theme.off)
                Spacer()
                Button(ring.checking ? T("Recherche…", "Checking…") : T("Rechercher à nouveau", "Check again"), action: actions.check)
                    .buttonStyle(FlatButton()).disabled(ring.checking).font(.system(size: 13)).frame(width: 180, height: 30)
            }
        }
        .padding(14)
        .frame(width: 600)
        .frame(maxHeight: .infinity)
        .background(Theme.back)
    }

    private func count(_ apps: [AppState]) -> String { apps.isEmpty ? "" : " (\(apps.count))" }

    private var footer: String {
        guard let date = ring.lastCheck else { return "" }
        let hour = DateFormatter()
        hour.dateFormat = "HH:mm"
        return T("Vérifié à ", "Checked at ") + hour.string(from: date) + (Discovery.failed ? T(" (sans les nouveaux projets)", " (without new projects)") : "")
    }
}

/// One app: icon, name, versions, what it does, and the button for the next thing to do.
struct AppRow: View {
    let state: AppState
    let actions: RingActions

    var body: some View {
        HStack(spacing: 10) {
            icon.frame(width: 32, height: 32).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 3) {
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    Text(state.app.name).font(.system(size: 13, weight: .semibold)).foregroundColor(Theme.fore)
                    Text(state.versions).font(.system(size: 11)).foregroundColor(state.canUpdate ? Theme.accent : Theme.off)
                }
                Text(state.detail).font(.system(size: 11)).lineLimit(1).help(state.detail)
                    .foregroundColor(state.isBusy ? Theme.accent : state.error != nil ? Theme.bad : Theme.muted)
            }
            Spacer(minLength: 0)
            if state.isBusy { ProgressView().controlSize(.small) }
            Button(state.verb) { act() }
                .buttonStyle(FlatButton(golden: state.canInstall && state.suits || state.canUpdate, onCard: true))
                .disabled(!(state.canInstall || state.canUpdate || state.canOpen))
                .frame(width: 112, height: 30).font(.system(size: 13))
                .accessibilityLabel(state.verb + " " + state.app.name)
            Menu {
                if state.installed != nil { Button(T("Ouvrir", "Open")) { actions.open(state) } }
                Button(T("Page GitHub", "GitHub page")) { actions.page(state) }
                if state.installed != nil { Button(T("Désinstaller…", "Uninstall…")) { actions.uninstall(state) } }
            } label: {
                Image(systemName: "ellipsis").foregroundColor(Theme.fore)
            }
            .menuStyle(.borderlessButton).menuIndicator(.hidden).disabled(state.isBusy)
            .frame(width: 30, height: 30)
            .background(RoundedRectangle(cornerRadius: 7).fill(Theme.cardHover))
            .accessibilityLabel(T("Autres actions : ", "More actions: ") + state.app.name)
        }
        .padding(.horizontal, 12).frame(height: 58)
        .background(RoundedRectangle(cornerRadius: 8).fill(Theme.card))
    }

    @ViewBuilder private var icon: some View {
        if let picture = Pictures.of(state.app) {
            Image(nsImage: picture).resizable().interpolation(.high)
        } else {
            Text(state.app.name.prefix(1)).font(.system(size: 15, weight: .semibold)).foregroundColor(Theme.accent)
                .frame(width: 32, height: 32).background(RoundedRectangle(cornerRadius: 6).fill(Theme.track))
        }
    }

    private func act() {
        if state.canInstall || state.canUpdate { actions.install([state]) } else { actions.open(state) }
    }
}

extension AppState {
    var verb: String {
        if isBusy { return "…" }
        if installed == nil { return T("Installer", "Install") }
        if canUpdate { return T("Mettre à jour", "Update") }
        if !running { return T("Lancer", "Start") }
        return app.hasWindow ? T("Ouvrir", "Open") : T("Installé", "Installed")
    }

    var versions: String {
        guard let installed = installed else { return latest?.description ?? "" }
        if let latest = latest, latest > installed { return "\(installed) → \(latest)" }
        return installed.description
    }

    var detail: String {
        switch step {
        case .waiting: return T("En attente…", "Waiting…")
        case .installing: return T("Installation…", "Installing…")
        case .removing: return T("Désinstallation…", "Uninstalling…")
        case .none: break
        }
        if let error = error { return error }
        if !isSupported { return T("Demande macOS ", "Needs macOS ") + "\(app.minimumSystem) · " + app.description }
        guard installed == nil else { return app.description }
        if !suits { return T("Pour un Mac avec batterie", "For a Mac with a battery") + " · " + app.description }
        return app.discovered ? T("Nouveau", "New") + " · " + app.description : app.description
    }
}
