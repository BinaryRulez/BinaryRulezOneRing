import AppKit

@MainActor
enum Pictures {
    static let ring: NSImage = Bundle.main.url(forResource: "ring", withExtension: "png").flatMap(NSImage.init(contentsOf:)) ?? NSImage()

    static let menuBar: NSImage = {
        let image = ring.copy() as! NSImage
        image.size = NSSize(width: 18, height: 18)
        return image
    }()

    private static var icons: [String: NSImage] = [:]
    private static var asked: Set<String> = []

    /// The picture that comes with the ring, else the one fetched from GitHub, else the app's own.
    static func of(_ app: MacApp) -> NSImage? {
        if let icon = icons[app.id] { return icon }
        if let url = Bundle.main.url(forResource: app.id, withExtension: "png", subdirectory: "apps"), let icon = NSImage(contentsOf: url) {
            icons[app.id] = icon
            return icon
        }
        return Computer.location(app).map { NSWorkspace.shared.icon(forFile: $0.path) }
    }

    /// Looks for the icons of the apps that came after this version of the ring.
    static func fetch(_ apps: [MacApp]) async {
        for app in apps where of(app) == nil && !asked.contains(app.id) {
            asked.insert(app.id)
            for place in [Web.file("assets/apps/\(app.id).png", of: AppInfo.name), Web.file("assets/icon.png", of: app.id), Web.file("docs/icon.png", of: app.id)] {
                guard let data = try? await Web.get(place), let icon = NSImage(data: data) else { continue }
                icons[app.id] = icon
                break
            }
        }
    }

    static func menuIcon(_ app: MacApp) -> NSImage? {
        guard let icon = of(app)?.copy() as? NSImage else { return nil }
        icon.size = NSSize(width: 16, height: 16)
        return icon
    }
}
