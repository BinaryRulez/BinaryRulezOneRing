import AppKit
import IOKit.ps

/// What the ring reads and does on this Mac.
struct Computer {
    struct Failure: LocalizedError {
        let text: String
        var errorDescription: String? { text }
    }

    private static let files = FileManager.default

    // MARK: - Reading

    static func location(_ app: MacApp) -> URL? {
        [Places.homeApplications, Places.applications].map { $0.appendingPathComponent(app.bundleName + ".app", isDirectory: true) }
            .first { files.fileExists(atPath: $0.appendingPathComponent("Contents/Info.plist").path) }
    }

    /// Read from the disk each time: Bundle keeps what it has seen first.
    private static func info(_ bundle: URL) -> [String: Any] {
        guard let data = try? Data(contentsOf: bundle.appendingPathComponent("Contents/Info.plist")) else { return [:] }
        return (try? PropertyListSerialization.propertyList(from: data, format: nil)) as? [String: Any] ?? [:]
    }

    static func installedVersion(_ app: MacApp) -> Version? {
        location(app).map { Version(info($0)["CFBundleShortVersionString"] as? String ?? "") ?? Version(0, 0, 0) }
    }

    static func instances(_ app: MacApp) -> [NSRunningApplication] {
        guard let id = location(app).flatMap({ info($0)["CFBundleIdentifier"] as? String }) else { return [] }
        return NSRunningApplication.runningApplications(withBundleIdentifier: id).filter { !$0.isTerminated }
    }

    static func has(_ need: String?) -> Bool {
        guard need == "battery" else { return true }
        guard let info = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(), let list = IOPSCopyPowerSourcesList(info)?.takeRetainedValue() as? [CFTypeRef] else { return false }
        return list.contains { source in
            let description = IOPSGetPowerSourceDescription(info, source)?.takeUnretainedValue() as? [String: Any]
            return description?[kIOPSTypeKey] as? String == kIOPSInternalBatteryType
        }
    }

    static var system: Int { ProcessInfo.processInfo.operatingSystemVersion.majorVersion }

    // MARK: - Doing

    static func open(_ app: MacApp) async throws {
        guard let place = location(app) else { return }
        _ = try await NSWorkspace.shared.openApplication(at: place, configuration: NSWorkspace.OpenConfiguration())
    }

    /// Runs the app's own install script, the one its page tells to paste in the Terminal.
    static func install(_ app: MacApp) async throws { try await runScript(app, []) }

    private static func runScript(_ app: MacApp, _ arguments: [String]) async throws {
        let script = files.temporaryDirectory.appendingPathComponent("onering-\(UUID().uuidString).sh")
        defer { try? files.removeItem(at: script) }
        try await Web.get(Web.file(app.script, of: app.id)).write(to: script)
        let result = await Shell.run("/bin/bash", [script.path] + arguments)
        guard result.status == 0 else { throw Failure(text: Shell.error(in: result.output)) }
    }

    static func uninstall(_ app: MacApp) async throws {
        guard let place = location(app) else { return }
        let script = try await Web.get(Web.file(app.script, of: app.id))
        if String(decoding: script, as: UTF8.self).contains("--uninstall") {
            try await runScript(app, ["--uninstall"])
            return
        }
        // No way to ask it: closed, then put in the Trash with its settings.
        let id = info(place)["CFBundleIdentifier"] as? String
        try await quit(app, at: place)
        var leftovers = [place]
        if let id = id {
            leftovers.append(Places.home.appendingPathComponent("Library/LaunchAgents/\(id).plist"))
            leftovers.append(Places.home.appendingPathComponent("Library/Application Support/\(id)"))
            _ = await Shell.run("/usr/bin/defaults", ["delete", id])
        }
        leftovers.append(Places.home.appendingPathComponent("Library/Application Support/\(app.bundleName)"))
        for item in leftovers where files.fileExists(atPath: item.path) { try files.trashItem(at: item, resultingItemURL: nil) }
    }

    private static func quit(_ app: MacApp, at place: URL) async throws {
        let running = instances(app)
        guard !running.isEmpty else { return }
        if let argument = app.quitArgument, let program = info(place)["CFBundleExecutable"] as? String {
            _ = await Shell.run(place.appendingPathComponent("Contents/MacOS/\(program)").path, [argument], limit: 20)
        } else {
            running.forEach { $0.terminate() }
        }
        for _ in 0..<40 where !instances(app).isEmpty { try await Task.sleep(nanoseconds: 250_000_000) }
        guard instances(app).isEmpty else {
            throw Failure(text: T("\(app.name) ne se ferme pas. Quitte-le, puis réessaie.", "\(app.name) does not close. Quit it, then try again."))
        }
    }
}

enum Shell {
    /// Runs a program and gives back all it has written. The status is -1 when it could not run or took too long.
    static func run(_ program: String, _ arguments: [String], limit: TimeInterval = 900) async -> (status: Int32, output: String) {
        await withCheckedContinuation { continuation in
            DispatchQueue.global(qos: .userInitiated).async {
                // A file rather than a pipe: what the script starts may keep it open.
                let log = FileManager.default.temporaryDirectory.appendingPathComponent("onering-\(UUID().uuidString).log")
                FileManager.default.createFile(atPath: log.path, contents: nil)
                defer { try? FileManager.default.removeItem(at: log) }
                let process = Process()
                process.executableURL = URL(fileURLWithPath: program)
                process.arguments = arguments
                process.currentDirectoryURL = Places.home
                process.standardInput = FileHandle.nullDevice
                let output = try? FileHandle(forWritingTo: log)
                process.standardOutput = output
                process.standardError = output
                var status: Int32 = -1
                do {
                    try process.run()
                    let end = Date().addingTimeInterval(limit)
                    while process.isRunning && Date() < end { Thread.sleep(forTimeInterval: 0.1) }
                    if process.isRunning { process.terminate() } else { status = process.terminationStatus }
                } catch {}
                try? output?.close()
                continuation.resume(returning: (status, (try? String(contentsOf: log, encoding: .utf8)) ?? ""))
            }
        }
    }

    /// The line of a script that says why it stopped.
    static func error(in output: String) -> String {
        // macOS guards the apps in the Applications folder; the scripts speak of the Terminal, but here the ring asks.
        if output.contains("Gestion des apps") || output.contains("App Management") {
            return T("autorise l'Anneau dans Réglages > Confidentialité et sécurité > Gestion des apps", "allow the ring in Settings > Privacy & Security > App Management")
        }
        let lines = output.split(whereSeparator: \.isNewline).map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        guard let line = lines.first(where: { $0.hasPrefix("❌") }) ?? lines.last else { return T("l'installateur n'a pas abouti", "the installer did not finish") }
        return line.trimmingCharacters(in: CharacterSet(charactersIn: "❌ "))
    }
}
