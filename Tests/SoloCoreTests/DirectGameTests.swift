import Foundation
import Testing
@testable import SoloCore

/// A small program in place of a game. It writes down how it was started, then runs until told to stop.
private struct StandInGame: GameSetup {
    let program: String
    var needs: String?
    var broken = false
    func missing() -> String? { needs }
    func prepare(_ r: Run, port: Int) throws {
        if broken { throw SoloError("The settings couldn't be written.") }
        try FileManager.default.createDirectory(at: r.saves, withIntermediateDirectories: true)
        try "\(r.player) \(port)".write(to: r.saves.appending(path: "connection"), atomically: true, encoding: .utf8)
    }
    func open(_ r: Run) -> OpenCommand {
        OpenCommand(program: program, arguments: ["--saves", r.saves.path], environment: ["SAVES": r.saves.path], folder: r.saves)
    }
    func matches(path: String, command: String) -> Bool { command.contains(program) }
}

@MainActor final class DirectGameTests {
    var stage: Stage
    let store: GameStore
    let program: String

    init() throws {
        stage = try Stage()
        stage.config.serverCommand = try stage.server()
        program = try stage.script("stand-in \(UUID().uuidString)", """
        #!/bin/sh
        { pwd -P; echo "$2"; echo "$SAVES"; echo "$DYLD_INSERT_LIBRARIES"; cat connection; } > "$SAVES/started"
        while [ ! -e "$SAVES/quit" ]; do sleep 0.05; done
        """)
        stage.config.setups = [.shapez: StandInGame(program: program)]
        store = GameStore(root: stage.dir.appending(path: "Games"), support: stage.dir.appending(path: "S"), helper: FakeHelper())
    }

    private func run(_ name: String = "Ünï run 1") async throws -> Run {
        store.run(for: try await store.create(name: name, kind: .shapez, settings: [:]))
    }
    private func quit(_ r: Run, _ s: MacServices) async throws {
        try Data().write(to: r.saves.appending(path: "quit"))
        #expect(await eventually { await !s.gameIsRunning(.shapez) })
    }

    @Test func gameGetsItsOwnEnvironmentAndFolder() async throws {
        let s = MacServices(config: stage.config), r = try await run()
        try await s.openGame(r)
        #expect(await s.gameIsRunning(.shapez))
        let started = r.saves.appending(path: "started"), saves = r.saves.path
        #expect(await eventually { text(started).contains("\(r.player) \(stage.port)") })
        let lines = text(started).components(separatedBy: "\n")
        #expect(URL(filePath: lines[0]).lastPathComponent == "Saves")
        #expect(Array(lines[1...3]) == [saves, saves, ""])
        try await quit(r, s)
    }

    @Test func openGameBlocksPlay() async throws {
        let s = MacServices(config: stage.config), sequence = LaunchSequence(services: s, store: store), r = try await run()
        try await s.openGame(r)
        await sequence.play(r.game)
        #expect(sequence.phase == .needsGameClosed(.shapez))
        #expect(stage.events.isEmpty)
        try await quit(r, s)
    }

    @Test func gameThatNeverAppearsIsReported() async throws {
        stage.config.setups = [.shapez: StandInGame(program: "/usr/bin/true")]
        let sequence = LaunchSequence(services: MacServices(config: stage.config), store: store)
        await sequence.play(try await run().game)
        for _ in 0...46 { await sequence.poll() }
        #expect(sequence.parts[.game] == .problem("shapez didn't open. Check Steam, then try again."))
        #expect(await sequence.saveAndStop() == .stopped)
    }

    @Test func serverStoppingDuringPlayIsShown() async throws {
        let s = MacServices(config: stage.config), sequence = LaunchSequence(services: s, store: store), r = try await run()
        await sequence.play(r.game)
        await sequence.poll()
        #expect(sequence.parts == [.server: .running, .game: .running])
        kill(try #require(await s.processID(.server)), SIGKILL)
        #expect(await eventually { await !s.isAlive(.server) })
        await sequence.poll()
        #expect(sequence.parts == [.server: .stopped, .game: .running])
        try await quit(r, s)
        #expect(await sequence.saveAndStop() == .stopped)
    }

    /// After a crash the server may still belong to the game that is open.
    @Test func gameLeftFromACrashIsFound() async throws {
        let before = MacServices(config: stage.config), r = try await run()
        try await before.startServer(r.game.gameFile, popups: false)
        try await before.openGame(r)
        let after = MacServices(config: stage.config), sequence = LaunchSequence(services: after, store: store)
        await sequence.play(r.game)
        #expect(sequence.phase == .needsGameClosed(.shapez))
        #expect(await before.isAlive(.server))
        try await quit(r, before)
        try await before.stopPart(.server)
    }

    @Test func copyOpenedWhileSteamStartsIsNotTakenForTheRun() async throws {
        let mark = stage.dir.appending(path: "steam open"), r = try await run(), other = MacServices(config: stage.config)
        stage.config.openSteam = ["/usr/bin/touch", mark.path]
        stage.config.steamIsOpen = { FileManager.default.fileExists(atPath: mark.path) }
        stage.config.steamSettle = 2
        let s = MacServices(config: stage.config)
        let opening = Task { try await s.openGame(r) }
        #expect(await eventually { FileManager.default.fileExists(atPath: mark.path) })
        try await other.openGame(r)
        await #expect(throws: SoloError("Quit shapez first, then try again.")) { try await opening.value }
        try await quit(r, other)
    }

    @Test func failedPrepareNeverOpensTheGame() async throws {
        stage.config.setups = [.shapez: StandInGame(program: program, broken: true)]
        let s = MacServices(config: stage.config), r = try await run()
        await #expect(throws: SoloError("The settings couldn't be written.")) { try await s.openGame(r) }
        #expect(await !s.gameIsRunning(.shapez))
    }

    @Test func missingPartsAreNamedBeforeOpening() async throws {
        stage.config.setups = [.shapez: StandInGame(program: program, needs: "shapez isn't installed.")]
        let s = MacServices(config: stage.config), r = try await run()
        await #expect(throws: SoloError("shapez isn't installed.")) { try await s.openGame(r) }
        #expect(await !s.gameIsRunning(.shapez))
    }

    @Test func steamIsOpenedFirst() async throws {
        let mark = stage.dir.appending(path: "steam open"), r = try await run()
        stage.config.openSteam = ["/usr/bin/touch", mark.path]
        stage.config.steamIsOpen = { FileManager.default.fileExists(atPath: mark.path) }
        let s = MacServices(config: stage.config)
        try await s.openGame(r)
        #expect(contents(stage.dir).contains("steam open"))
        #expect(await s.gameIsRunning(.shapez))
        try await quit(r, s)
    }

    @Test func steamThatNeverOpensIsReported() async throws {
        stage.config.steamIsOpen = { false }
        stage.config.steamLimit = 0.3
        let s = MacServices(config: stage.config), r = try await run()
        await #expect(throws: SoloError("Steam didn't open. Open Steam, then try again.")) { try await s.openGame(r) }
        #expect(await !s.gameIsRunning(.shapez))
    }
}
