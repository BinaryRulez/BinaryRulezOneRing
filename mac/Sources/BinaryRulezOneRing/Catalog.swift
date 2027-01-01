import Foundation

/// An app that this ring can install. Its own install script does the work: download, checksum, signature, start.
struct MacApp: Equatable, Identifiable {
    /// The name of its repository.
    var id: String
    var name: String
    var french: String
    var english: String
    /// "battery", when it is of no use without one.
    var needs: String?
    /// The name of the app in the Applications folder, without ".app".
    var bundleName: String
    var script = "install.sh"
    /// The oldest macOS it runs on.
    var minimumSystem = 13
    var tagPrefix = "v"
    /// Opening it again shows its window; the others only have a menu.
    var hasWindow = false
    /// What closes it for good, when quitting does not.
    var quitArgument: String?
    /// Found on GitHub, not in apps.json.
    var discovered = false

    var description: String { T(french, english) }
    var page: URL { Web.repository(id) }
}

/// apps.json, shared with the Windows version: only the apps that have a "mac" part count here.
struct CatalogFile: Decodable {
    struct Entry: Decodable {
        let id, name, fr, en: String
        let needs: String?
        let mac: Mac?
    }

    struct Mac: Decodable {
        let app, script, tags, quit, fr, en: String?
        let macos: Int?
        let window: Bool?
    }

    let apps: [Entry]

    static func read(_ data: Data) throws -> CatalogFile { try JSONDecoder().decode(CatalogFile.self, from: data) }

    var macApps: [MacApp] {
        apps.compactMap { entry in
            guard let mac = entry.mac else { return nil }
            let app = MacApp(id: entry.id, name: entry.name, french: mac.fr ?? entry.fr, english: mac.en ?? entry.en, needs: entry.needs,
                             bundleName: mac.app ?? entry.name, script: mac.script ?? "install.sh", minimumSystem: mac.macos ?? 13,
                             tagPrefix: mac.tags ?? "v", hasWindow: mac.window ?? false, quitArgument: mac.quit)
            return app.isValid ? app : nil
        }
    }
}

extension MacApp {
    /// These names end up in addresses and paths.
    var isValid: Bool {
        func matches(_ text: String, _ pattern: String) -> Bool { text.range(of: "^(?:" + pattern + ")$", options: .regularExpression) != nil }
        return matches(id, #"\w[\w.-]*"#) && matches(bundleName, #"\w[\w .-]*"#) && matches(script, #"[\w-]+\.sh"#) && matches(tagPrefix, #"[\w-]+"#)
    }
}

/// The list of apps. The one on GitHub wins, so that a new app shows up without a new version of this program.
@MainActor
enum Catalog {
    private static var known: CatalogFile = embedded

    private static var embedded: CatalogFile {
        Bundle.main.url(forResource: "apps", withExtension: "json").flatMap { try? CatalogFile.read(Data(contentsOf: $0)) } ?? CatalogFile(apps: [])
    }

    static var listed: [MacApp] { known.macApps }

    /// The new projects first, then the list.
    static func latest() async -> [MacApp] {
        if let data = try? await Web.get(Web.file("apps.json", of: AppInfo.name)), let list = try? CatalogFile.read(data), !list.apps.isEmpty { known = list }
        return await Discovery.find(known: known, get: Web.get) + listed
    }
}

/// Finds the projects of the account that have a Mac version apps.json does not know yet.
/// They follow the habits of the others: an install script for the Mac at the root, and a published release.
@MainActor
enum Discovery {
    private struct Repository: Decodable {
        let name: String
        let description: String?
        let fork, archived: Bool
    }

    private static var last: [MacApp] = []
    /// The last search could not be done.
    static var failed: Bool { failure != nil }
    private(set) static var failure: Error?

    static func find(known: CatalogFile, get: @escaping (URL) async throws -> Data) async -> [MacApp] {
        let skip = Set(known.macApps.map { $0.id.lowercased() } + [AppInfo.name.lowercased()])
        do {
            let list = try await get(URL(string: "https://api.github.com/users/\(AppInfo.owner)/repos?per_page=100&sort=created")!)
            var found: [MacApp] = []
            for repository in try JSONDecoder().decode([Repository].self, from: list)
            where !repository.fork && !repository.archived && !skip.contains(repository.name.lowercased()) {
                if let app = try await examine(repository, known.apps.first { $0.id.lowercased() == repository.name.lowercased() }, get) { found.append(app) }
            }
            last = found
            failure = nil
        } catch { failure = error } // what was found before is kept
        return last.filter { !skip.contains($0.id.lowercased()) }
    }

    /// - Parameter entry: what the list says of it, when only its Windows version is known.
    private static func examine(_ repository: Repository, _ entry: CatalogFile.Entry?, _ get: (URL) async throws -> Data) async throws -> MacApp? {
        for script in ["install.sh", "install-mac.sh"] {
            let text: String
            do { text = String(decoding: try await get(Web.file(script, of: repository.name)), as: UTF8.self) }
            catch let failure as Web.Failure where failure.status == 404 { continue }
            guard text.contains("Darwin") else { continue }
            let app = MacApp(id: repository.name, name: entry?.name ?? repository.name,
                             french: entry?.fr ?? repository.description ?? "Nouvel utilitaire BinaryRulez",
                             english: entry?.en ?? repository.description ?? "New BinaryRulez app",
                             needs: entry?.needs, bundleName: bundleName(in: text) ?? repository.name, script: script, hasWindow: true, discovered: true)
            return app.isValid ? app : nil
        }
        return nil
    }

    /// The scripts name their app at the top: APP_NAME="Split".
    static func bundleName(in script: String) -> String? {
        for line in script.split(whereSeparator: \.isNewline) where line.hasPrefix("APP_NAME=\"") && line.hasSuffix("\"") {
            let name = line.dropFirst(10).dropLast()
            return name.isEmpty || name.contains("$") ? nil : String(name)
        }
        return nil
    }
}
