import Foundation

/// Where runs, logs and remembered settings are kept.
public struct AppStorage: Sendable {
    public let runs, support: URL
    /// False for any copy of the app that isn't the installed one. Those use separate test runs.
    public let isReal: Bool
    /// Where the HITMAN-only app kept its runs, and the launcher before it. Nil for test copies, which never move anything.
    public let old: Old?
    public struct Old: Sendable { public let games, support, launcherRun: URL }

    public static func of(app: URL, home: URL) -> AppStorage {
        let folder = home.appending(path: "HITMAN-Archipelago")
        if app.standardizedFileURL.path == folder.appending(path: "Archipelago.app").path {
            return AppStorage(runs: folder.appending(path: "Archipelago Games"),
                              support: home.appending(path: "Library/Application Support/Archipelago"), isReal: true,
                              old: Old(games: folder.appending(path: "Games"),
                                       support: home.appending(path: "Library/Application Support/HITMAN solo archipelago"),
                                       launcherRun: folder.appending(path: "Solo Run/Game")))
        }
        let test = folder.appending(path: "Solo App/build/test-runs")
        return AppStorage(runs: test.appending(path: "Archipelago Games"), support: test.appending(path: "Support"), isReal: false, old: nil)
    }
}
