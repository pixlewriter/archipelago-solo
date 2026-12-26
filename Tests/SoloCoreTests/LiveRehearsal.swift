import Foundation
import Testing
@testable import SoloCore

/// SOLO_LIVE=1: starts the real Peacock (a temporary copy), game server and HITMAN client.
/// Never opens HITMAN or the patcher, and refuses to run if Peacock or a game is already running.
@Suite(.enabled(if: ProcessInfo.processInfo.environment["SOLO_LIVE"] != nil))
struct LiveRehearsal {
    @MainActor @Test func realProgramsStartInOrderAndStop() async throws {
        let base = try temporaryFolder(), files = FileManager.default
        var config = MacConfig.live(resources: base, logs: base.appending(path: "Logs"))
        let copy = base.appending(path: "Peacock")
        try files.createDirectory(at: copy, withIntermediateDirectories: true)
        for item in contents(config.peacockFolder) where !["userdata", "logs", "contractSessions"].contains(item) {
            try files.copyItem(at: config.peacockFolder.appending(path: item), to: copy.appending(path: item))
        }
        config.peacockFolder = copy
        config.logs = base.appending(path: "Logs")
        config.port = 38299
        config.serverCommand = config.serverCommand.map { $0 == "38281" ? "38299" : $0 }
        config.clientCommand = config.clientCommand.map { $0 == "localhost:38281" ? "localhost:38299" : $0 }
        config.popupCommand += ["--connect", "ws://localhost:38299", "--no-popup"]
        let services = MacServices(config: config)
        try #require(await services.leftovers().isEmpty)
        try #require(await !services.gameIsRunning(.hitman))

        let helper = realHelper()
        let store = GameStore(root: base.appending(path: "Games"), support: base.appending(path: "S"), helper: helper)
        let game = try await store.create(name: "Rehearsal", kind: .hitman, settings: helper.describe(.hitman).defaults)

        var failure: Error?
        do {
            try await services.startPeacock()
            try await services.startServer(game.gameFile)
            let start = Date.now
            try await services.startClient(player: "Agent47")
            print("client ready after \(Date.now.timeIntervalSince(start)) s")
            let log = try String(contentsOf: services.log(for: .peacock), encoding: .utf8)
            let data = try #require(log.range(of: "Connected to AP with data"))
            #expect(log[data.upperBound...].contains("sendCheckedLocations"))
            #expect(log.contains("Setting Flag: Level - "))
            for p in [Part.peacock, .server, .client] { #expect(await services.isAlive(p)) }
        } catch { failure = error }
        for p in [Part.client, .server, .peacock] {
            try await services.stopPart(p)
            #expect(await !services.isAlive(p))
        }
        if let failure { throw failure }
        #expect(contents(game.folder).contains { $0.hasSuffix(".apsave") })
        #expect(try await helper.progress(of: game.gameFile, game: .hitman).needed == 10)
    }
}
