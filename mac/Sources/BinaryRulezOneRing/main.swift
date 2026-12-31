import AppKit

// Command line:
//   --uninstall   removes the settings and the automatic start (used by install.sh)
//   --portable    runs from where it is, without installing
//   --show        opens the window
//   --update      installs the latest version again, without asking whether it is newer

let arguments = CommandLine.arguments
Texts.use(Settings.language)

MainActor.assumeIsolated {
    if arguments.contains("--uninstall") {
        AppDelegate.removeTraces()
        exit(0)
    }

    let app = NSApplication.shared
    app.setActivationPolicy(.accessory)
    let delegate = AppDelegate()

    // Opened from the Downloads folder: goes to ~/Applications and starts from there.
    let moves = AppInfo.isBundled && !AppInfo.isInstalledCopy && !arguments.contains("--portable")
    if moves || arguments.contains("--update") {
        Task { @MainActor in
            do {
                try await Updates.reinstall(moves ? ["ONERING_APP": Bundle.main.bundlePath] : [:])
                exit(0) // the installed copy has started
            } catch {
                let alert = NSAlert()
                alert.messageText = T("L'installation a échoué.", "The installation failed.")
                alert.informativeText = error.localizedDescription
                NSApp.activate(ignoringOtherApps: true)
                alert.runModal()
                exit(1)
            }
        }
    } else {
        app.delegate = delegate
    }
    withExtendedLifetime(delegate) { app.run() }
}
