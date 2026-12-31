import XCTest
@testable import BinaryRulezOneRing

@MainActor
final class RingTests: XCTestCase {
    private static let root = URL(fileURLWithPath: #filePath).deletingLastPathComponent().appendingPathComponent("../../..").standardized

    private func list() throws -> CatalogFile { try CatalogFile.read(Data(contentsOf: Self.root.appendingPathComponent("apps.json"))) }

    override func setUp() async throws { Texts.use("en") }

    func testVersions() {
        XCTAssertEqual(Version("v1.2", prefix: "v"), Version(1, 2, 0))
        XCTAssertNil(Version("latest", prefix: "v"))
        XCTAssertNil(Version("1.2-beta"))
        XCTAssertLessThan(Version(1, 9, 9), Version(1, 10, 0))
        let tags = "003d1111 refs/tags/mac-v1.9.0\n003d2222 refs/tags/mac-v1.10.0\n003d3333 refs/tags/v4.0.0\n003d4444 refs/tags/mac-v1.10.0^{}\n0000"
        XCTAssertEqual(Web.versions(inTags: tags, prefix: "mac-v"), [Version(1, 10, 0), Version(1, 9, 0)])
    }

    func testListKeepsOnlyMacApps() throws {
        let apps = try list().macApps
        XCTAssertEqual(apps.map(\.id), ["ClaudeUtilisation", "MAJ-3-Clics", "Split", "SuperBattery"])
        XCTAssertEqual(apps[1].bundleName, "MAJ 3 Clics")
        XCTAssertEqual(apps[1].tagPrefix, "mac-v")
        XCTAssertFalse(apps[1].french.contains("Windows"))
    }

    func testBadNamesAreRefused() throws {
        let text = #"{"apps":[{"id":"../x","name":"x","fr":"","en":"","mac":{}},{"id":"a","name":"a","fr":"","en":"","mac":{"app":"../../b"}},{"id":"b","name":"b","fr":"","en":"","mac":{"script":"-x/y.sh"}}]}"#
        XCTAssertEqual(try CatalogFile.read(Data(text.utf8)).macApps, [])
    }

    func testDiscoveryFindsMacProjectsOnly() async throws {
        let repositories = #"[{"name":"NewMac","description":"Does things","fork":false,"archived":false},{"name":"QuickSound","description":null,"fork":false,"archived":false},{"name":"WindowsOnly","description":null,"fork":false,"archived":false},{"name":"Old","description":null,"fork":false,"archived":true},{"name":"Split","description":null,"fork":false,"archived":false},{"name":"BinaryRulezOneRing","description":null,"fork":false,"archived":false}]"#
        var asked: [String] = []
        let get: (URL) async throws -> Data = { url in
            asked.append(url.path)
            if url.host == "api.github.com" { return Data(repositories.utf8) }
            if url.path.hasSuffix("/NewMac/HEAD/install.sh") { return Data("#!/bin/bash\nAPP_NAME=\"New Mac\"\n[ \"$(uname)\" = Darwin ]".utf8) }
            if url.path.hasSuffix("/QuickSound/HEAD/install-mac.sh") { return Data("uname Darwin".utf8) }
            if url.path.hasSuffix("/WindowsOnly/HEAD/install.sh") { return Data("for Linux".utf8) }
            throw Web.Failure(status: 404)
        }
        let found = await Discovery.find(known: try list(), get: get)
        XCTAssertEqual(found.map(\.id), ["NewMac", "QuickSound"])
        XCTAssertEqual(found[0].bundleName, "New Mac")
        XCTAssertEqual(found[0].english, "Does things")
        XCTAssertEqual(found[1].script, "install-mac.sh")
        XCTAssertEqual(found[1].english, "All the sound settings behind one icon") // from the Windows part of the list
        XCTAssertFalse(asked.contains { $0.contains("/Old/") || $0.contains("/Split/") })

        // GitHub refuses to answer: what was found stays.
        let again = await Discovery.find(known: try list()) { _ in throw Web.Failure(status: 403) }
        XCTAssertEqual(again.map(\.id), ["NewMac", "QuickSound"])
        XCTAssertTrue(Discovery.failed)
    }

    func testErrorOfAScript() {
        XCTAssertEqual(Shell.error(in: "▶︎ Looking\n❌ Download failed\nmore\n"), "Download failed")
        XCTAssertEqual(Shell.error(in: "one\ntwo\n"), "two")
        XCTAssertTrue(Shell.error(in: "❌ Autorise Terminal dans Réglages, Gestion des apps.").contains("App Management"))
    }

    func testShell() async {
        let result = await Shell.run("/bin/bash", ["-c", "echo hello; exit 3"])
        XCTAssertEqual(result.status, 3)
        XCTAssertEqual(result.output, "hello\n")
        let slow = await Shell.run("/bin/sleep", ["30"], limit: 0.5)
        XCTAssertEqual(slow.status, -1)
    }

    func testStates() {
        var state = AppState(app: MacApp(id: "a", name: "a", french: "", english: "", bundleName: "a", minimumSystem: 13))
        XCTAssertFalse(state.canInstall) // no version known
        state.latest = Version(1, 0, 0)
        XCTAssertTrue(state.canInstall)
        state.app.minimumSystem = 99
        XCTAssertFalse(state.canInstall)
        XCTAssertTrue(state.detail.contains("macOS 99"))
        state.app.minimumSystem = 13
        state.installed = Version(0, 9, 0)
        XCTAssertTrue(state.canUpdate)
        XCTAssertEqual(state.verb, "Update")
    }

    /// Installs the published apps on this machine, then removes them. SuperBattery and ClaudeUtilisation are taken out of the list: they must be discovered.
    func testRealInstall() async throws {
        guard ProcessInfo.processInfo.environment["ONERING_REAL_INSTALL"] == "1" else { throw XCTSkip("only on a machine made for it") }
        let hidden = ["SuperBattery", "ClaudeUtilisation"]
        let all = try list()
        let known = CatalogFile(apps: all.apps.filter { !hidden.contains($0.id) })
        let ring = Ring([])
        await ring.check { await Discovery.find(known: known, get: Web.get) + known.macApps }
        for app in ring.apps { print("\(app.id): latest \(app.latest?.description ?? "?"), \(app.detail)") }
        XCTAssertFalse(Discovery.failed)
        XCTAssertEqual(Set(ring.apps.map(\.id)), Set(all.macApps.map(\.id)))
        XCTAssertEqual(ring.apps.filter(\.app.discovered).map(\.id).sorted(), hidden.sorted())
        XCTAssertTrue(ring.apps.allSatisfy { $0.latest != nil && $0.installed == nil })
        XCTAssertEqual(ring.apps.first { $0.id == "MAJ-3-Clics" }!.canInstall, Computer.system >= 26)

        let wanted = ring.apps.filter(\.canInstall)
        let failed = await ring.install(wanted)
        for app in ring.apps { print("\(app.id): \(app.installed?.description ?? "-") running \(app.running) \(app.error ?? "")") }
        XCTAssertEqual(failed.map(\.id), [])
        for state in ring.apps where state.isSupported {
            XCTAssertEqual(state.installed, state.latest, state.id)
            XCTAssertTrue(state.running, state.id)
        }

        for state in wanted { await ring.uninstall(state) }
        for state in ring.apps {
            print("\(state.id): removed \(state.installed == nil) \(state.error ?? "")")
            XCTAssertNil(state.installed, state.id)
            XCTAssertNil(state.error, state.id)
        }
    }
}
