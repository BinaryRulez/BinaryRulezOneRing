import Foundation

enum AppInfo {
    static let name = "BinaryRulezOneRing"
    static let owner = "BinaryRulez"
    static let bundleID = "com.binaryrulez.onering"
    static let repositoryURL = URL(string: "https://github.com/\(owner)/\(name)")!

    /// Written in Info.plist by scripts/build-app.sh, from Directory.Build.props.
    static var version: Version {
        Version(Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "") ?? Version(0, 0, 0)
    }

    /// False for "swift run" and the tests.
    static var isBundled: Bool { Bundle.main.bundleIdentifier == bundleID }

    static var installURL: URL { Places.homeApplications.appendingPathComponent(name + ".app", isDirectory: true) }

    static var isInstalledCopy: Bool {
        Bundle.main.bundleURL.resolvingSymlinksInPath().path == installURL.resolvingSymlinksInPath().path
    }
}

enum Places {
    static let home = FileManager.default.homeDirectoryForCurrentUser
    static let homeApplications = home.appendingPathComponent("Applications", isDirectory: true)
    static let applications = URL(fileURLWithPath: "/Applications", isDirectory: true)
}

/// A version number: "1.2.3", with or without what stands before it in a tag.
struct Version: Comparable, CustomStringConvertible {
    let parts: [Int]

    init(_ major: Int, _ minor: Int, _ patch: Int) { parts = [major, minor, patch] }

    init?(_ text: String, prefix: String = "") {
        guard text.hasPrefix(prefix) else { return nil }
        let numbers = text.dropFirst(prefix.count).split(separator: ".", omittingEmptySubsequences: false).map { Int($0) }
        guard (1...4).contains(numbers.count), numbers.allSatisfy({ $0 != nil && $0! >= 0 }) else { return nil }
        var parts = numbers.map { $0! }
        while parts.count < 3 { parts.append(0) }
        self.parts = parts
    }

    var description: String { parts.map(String.init).joined(separator: ".") }

    static func < (a: Version, b: Version) -> Bool { a.parts.lexicographicallyPrecedes(b.parts) }
}

enum Texts {
    private(set) static var french = true

    /// - Parameter language: "fr", "en" or "auto" (the language of the Mac).
    static func use(_ language: String) {
        french = language == "fr" || (language != "en" && (Locale.preferredLanguages.first ?? "").hasPrefix("fr"))
    }
}

func T(_ french: String, _ english: String) -> String { Texts.french ? french : english }

/// What the user has chosen.
enum Settings {
    private static let store = UserDefaults.standard

    static var language: String {
        get { store.string(forKey: "language") ?? "auto" }
        set { store.set(newValue, forKey: "language") }
    }
    static var autoUpdate: Bool {
        get { store.object(forKey: "autoUpdate") as? Bool ?? true }
        set { store.set(newValue, forKey: "autoUpdate") }
    }
    /// The height chosen for the window.
    static var windowHeight: Double {
        get { store.object(forKey: "windowHeight") as? Double ?? 500 }
        set { store.set(newValue, forKey: "windowHeight") }
    }
    /// The window opens by itself the first time.
    static var alreadySeen: Bool {
        get { store.bool(forKey: "alreadySeen") }
        set { store.set(newValue, forKey: "alreadySeen") }
    }
}
