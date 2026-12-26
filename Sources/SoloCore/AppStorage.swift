import Foundation

/// Where runs, logs and remembered settings are kept.
public struct AppStorage: Sendable {
    public let runs, support: URL
    /// False for any copy of the app that isn't the installed one. Those use separate test runs.
    public let isReal: Bool

    public static func of(app: URL, home: URL) -> AppStorage {
        let folder = home.appending(path: "HITMAN-Archipelago")
        if app.standardizedFileURL.path == folder.appending(path: "Archipelago.app").path {
            return AppStorage(runs: folder.appending(path: "Archipelago Games"),
                              support: home.appending(path: "Library/Application Support/Archipelago"), isReal: true)
        }
        let test = folder.appending(path: "Solo App/build/test-runs")
        return AppStorage(runs: test.appending(path: "Archipelago Games"), support: test.appending(path: "Support"), isReal: false)
    }
}
