import Foundation

/// Reads GitHub. Apart from the list of projects, nothing goes through its API, which answers 60 questions an hour.
enum Web {
    struct Failure: LocalizedError {
        let status: Int
        var errorDescription: String? { T("GitHub a répondu : erreur ", "GitHub answered: error ") + "\(status)" }
    }

    private static let files = "raw.githubusercontent.com"

    private static let session: URLSession = {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.timeoutIntervalForRequest = 20
        return URLSession(configuration: configuration)
    }()

    static func get(_ url: URL) async throws -> Data {
        do { return try await send(url, method: "GET").0 } catch where url.host == files && (error as? Failure)?.status != 404 {
            // The server of the files refuses when it gets many questions from one address: the API has them too.
            let parts = url.path.split(separator: "/") // owner, repository, HEAD, path
            let path = parts.dropFirst(3).joined(separator: "/")
            return try await send(URL(string: "https://api.github.com/repos/\(parts[0])/\(parts[1])/contents/\(path)")!, method: "GET").0
        }
    }

    private static func send(_ url: URL, method: String) async throws -> (Data, URLResponse) {
        var request = URLRequest(url: url)
        request.httpMethod = method
        request.setValue(AppInfo.name, forHTTPHeaderField: "User-Agent")
        if url.host == "api.github.com" { request.setValue("application/vnd.github.raw+json", forHTTPHeaderField: "Accept") } // a file as it is
        if url.host == "api.github.com", let token = ProcessInfo.processInfo.environment["ONERING_GITHUB_TOKEN"], !token.isEmpty {
            request.setValue("Bearer " + token, forHTTPHeaderField: "Authorization") // the tests share their address with many others
        }
        let (data, response) = try await session.data(for: request)
        let status = (response as? HTTPURLResponse)?.statusCode ?? 0
        guard status == 200 else { throw Failure(status: status) }
        return (data, response)
    }

    static func repository(_ name: String) -> URL { URL(string: "https://github.com/\(AppInfo.owner)/\(name)")! }

    static func file(_ path: String, of repository: String) -> URL {
        URL(string: "https://\(files)/\(AppInfo.owner)/\(repository)/HEAD/\(path)")!
    }

    /// The version of the latest release, or nil when nothing is published.
    /// - Parameter tagPrefix: "v", or something else when the Mac version has its own releases, which are then not "the latest".
    static func latestVersion(of name: String, tagPrefix: String) async throws -> Version? {
        guard tagPrefix != "v" else {
            // The address leads to ".../releases/tag/v1.2.3".
            let response = try await send(repository(name).appendingPathComponent("releases/latest"), method: "HEAD").1
            return Version(response.url?.lastPathComponent ?? "", prefix: "v")
        }
        let tags = try await get(URL(string: repository(name).absoluteString + ".git/info/refs?service=git-upload-pack")!)
        for version in versions(inTags: String(decoding: tags, as: UTF8.self), prefix: tagPrefix) {
            // A tag may stand there before its files.
            let sums = repository(name).appendingPathComponent("releases/download/\(tagPrefix)\(version)/SHA256SUMS.txt")
            if (try? await send(sums, method: "HEAD")) != nil { return version }
        }
        return nil
    }

    /// Newest first.
    static func versions(inTags text: String, prefix: String) -> [Version] {
        text.split(whereSeparator: \.isNewline).compactMap { line in
            line.range(of: "refs/tags/").flatMap { Version(String(line[$0.upperBound...]), prefix: prefix) }
        }.sorted(by: >)
    }
}
