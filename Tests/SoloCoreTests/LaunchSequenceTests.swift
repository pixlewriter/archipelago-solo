import Foundation
import Testing
@testable import SoloCore

actor FakeServices: Services {
    var calls: [String] = []
    var alive: Set<Part> = []
    var hitmanOpen = false
    var found: [Leftover] = []
    var failing: Set<Part> = []
    var patcherResult = PatcherResult.started
    var holdClient = false
    var held: CheckedContinuation<Void, Never>?
    var hitmanAppears = true
    var diesDuringPassword: Part?

    func set(_ change: @Sendable (isolated FakeServices) -> Void) { change(self) }
    func releaseClient() { held?.resume(); held = nil }
    func clear() { calls = [] }

    private func start(_ p: Part) throws {
        calls.append("\(p)")
        if failing.contains(p) { throw SoloError("\(p) failed") }
        alive.insert(p)
    }
    func missing(_ k: GameKind) async -> String? { nil }
    var openKinds: Set<GameKind> = []
    var opened: [Run] = []
    var closing: String?
    func gameIsRunning(_ k: GameKind) async -> Bool { k == .hitman ? hitmanOpen : openKinds.contains(k) }
    func afterClose(_ r: Run) async throws {
        if r.game.kind != .hitman { calls.append("after close") }
        if let closing { throw SoloError(closing) }
    }
    func leftovers() async -> [Leftover] { found }
    func stop(_ l: [Leftover]) async throws {
        calls.append("stop leftovers " + l.map { "\($0.part)" }.joined(separator: ","))
        found.removeAll { x in l.contains { $0.pid == x.pid } }
    }
    func startPeacock() async throws { try start(.peacock) }
    func startServer(_ g: Game, popups: Bool) async throws {
        try start(.server)
        started.append(g)
        if g.isShared { calls[calls.count - 1] = "relay" }
    }
    func startClient(player: String) async throws {
        if holdClient { await withCheckedContinuation { held = $0 } }
        try start(.client)
        if player != "Agent47" { calls[calls.count - 1] = "client \(player)" }
    }
    func startPatcher() async throws -> PatcherResult {
        if patcherResult == .cancelled { calls.append("patcher"); return .cancelled }
        try start(.patcher)
        if let p = diesDuringPassword { alive.remove(p) }
        return .started
    }
    func openGame(_ r: Run) async throws {
        calls.append("game")
        opened.append(r)
        guard hitmanAppears else { return }
        if r.game.kind == .hitman { hitmanOpen = true } else { openKinds.insert(r.game.kind) }
    }
    func isAlive(_ p: Part) async -> Bool { p == .game ? hitmanOpen : alive.contains(p) }
    func stopPart(_ p: Part) async throws {
        calls.append("stop \(p)")
        if failing.contains(p) { throw SoloError("\(p) won't stop") }
        alive.remove(p)
    }
    var troubles: [Part: String] = [:]
    func trouble(_ p: Part) async -> String? { troubles[p] }
    nonisolated func log(for p: Part) -> URL { URL(filePath: "/dev/null") }
    var asked: [Int] = []
    var started: [Game] = [], prices: [Int] = []
    func setHintPrice(_ percent: Int) async { prices.append(percent) }
    func askHint(_ item: Int) async -> Bool { asked.append(item); return alive.contains(.server) }
    func restartHints() async { calls.append("hints") }
    func hearsHints() async -> Bool { true }
    nonisolated func hintLog(shared: Bool) -> URL { URL(filePath: "/dev/null") }
}

@MainActor struct LaunchSequenceTests {
    let services = FakeServices()
    let store: GameStore
    let sequence: LaunchSequence
    let helper = FakeHelper()

    init() throws {
        let base = try temporaryFolder()
        store = GameStore(root: base.appending(path: "Games"), support: base.appending(path: "S"), helper: helper)
        sequence = LaunchSequence(services: services, store: store)
    }
    func game(_ name: String = "g") async throws -> Game { try await store.create(name: name, kind: .hitman, settings: [:]) }
    func playing() async throws {
        try await sequence.play(game())
        await sequence.poll()
        #expect(sequence.phase == .playing)
        await services.clear()
    }

    @Test func startsInSafeOrder() async throws {
        let g = try await game()
        await sequence.play(g)
        #expect(await services.calls == ["peacock", "server", "client", "patcher", "game"])
        await sequence.poll()
        #expect(sequence.phase == .playing)
        #expect(sequence.game?.id == g.id)
        #expect(Part.allCases.allSatisfy { sequence.parts[$0] == .running })
        #expect(store.games().first?.lastPlayed != nil)
    }

    @Test func hitmanWaitsForGameData() async throws {
        await services.set { $0.holdClient = true }
        let g = try await game()
        let run = Task { await sequence.play(g) }
        while await services.held == nil { try await Task.sleep(for: .milliseconds(5)) }
        try await Task.sleep(for: .milliseconds(100))
        #expect(await services.calls == ["peacock", "server"])
        #expect(sequence.parts[.client] == .starting)
        await services.releaseClient()
        await run.value
        #expect(await services.calls.suffix(3) == ["client", "patcher", "game"])
    }

    @Test func openHitmanBlocksPlay() async throws {
        await services.set { $0.hitmanOpen = true }
        let g = try await game()
        await sequence.play(g)
        #expect(sequence.phase == .needsGameClosed(.hitman))
        #expect(await services.calls.isEmpty)
        await services.set { $0.hitmanOpen = false }
        await sequence.play(g)
        #expect(sequence.phase == .playing)
    }

    @Test func checkingFirstDoesNotLookLikePlaying() async throws {
        await services.set { $0.hitmanOpen = true }
        let g = try await game()
        var seen: [LaunchSequence.Phase] = []
        let watch = Task { while !Task.isCancelled { if seen.last != sequence.phase { seen.append(sequence.phase) }; await Task.yield() } }
        await sequence.play(g)
        watch.cancel()
        #expect(!seen.contains(.starting))
    }

    @Test func cancelReturnsToTheStart() async throws {
        await services.set { $0.hitmanOpen = true }
        try await sequence.play(game())
        sequence.cancel()
        #expect(sequence.phase == .idle)
        #expect(sequence.game == nil)
    }

    @Test func leftoversBlockPlay() async throws {
        await services.set { $0.found = [Leftover(part: .server, pid: 7, canStop: true)] }
        try await sequence.play(game())
        #expect(sequence.phase == .needsLeftoversStopped([.server]))
        #expect(await services.calls.isEmpty)
        await sequence.stopLeftoversAndPlay()
        #expect(await services.calls == ["stop leftovers server", "peacock", "server", "client", "patcher", "game"])
    }

    @Test func oldPatcherIsReused() async throws {
        await services.set { $0.found = [Leftover(part: .patcher, pid: 8, canStop: false)]; $0.alive = [.patcher] }
        try await sequence.play(game())
        #expect(await services.calls == ["peacock", "server", "client", "game"])
        #expect(sequence.parts[.patcher] == .running)
    }

    @Test func cancelledPasswordHoldsHitman() async throws {
        await services.set { $0.patcherResult = .cancelled }
        try await sequence.play(game())
        #expect(sequence.parts[.patcher] == .stopped)
        #expect(await !services.calls.contains("game"))
        await services.set { $0.patcherResult = .started; $0.calls = [] }
        await sequence.retry(.patcher)
        #expect(await services.calls == ["patcher", "game"])
    }

    @Test func failureStopsTheChain() async throws {
        await services.set { $0.failing = [.server] }
        try await sequence.play(game())
        #expect(sequence.parts[.server] == .problem("server failed"))
        #expect(sequence.parts[.client] == .stopped)
        #expect(await services.calls == ["peacock", "server"])
        await services.set { $0.failing = []; $0.calls = [] }
        await sequence.retry(.server)
        #expect(await services.calls == ["server", "client", "patcher", "game"])
    }

    @Test func closedClientCanRestart() async throws {
        try await playing()
        await services.set { $0.alive.remove(.client) }
        await sequence.poll()
        #expect(sequence.parts[.client] == .stopped)
        #expect(sequence.parts[.server] == .running)
        await sequence.retry(.client)
        #expect(await services.calls == ["client"])
        #expect(sequence.parts[.client] == .running)
    }

    @Test func restartingPeacockSendsTheGameAgain() async throws {
        try await playing()
        await services.set { $0.alive.remove(.peacock) }
        await sequence.poll()
        await sequence.retry(.peacock)
        #expect(await services.calls == ["stop client", "peacock", "client"])
    }

    @Test func peacockDyingBehindThePasswordBoxSendsTheGameAgain() async throws {
        await services.set { $0.patcherResult = .cancelled }
        try await sequence.play(game())
        await services.set { $0.alive.remove(.peacock); $0.patcherResult = .started; $0.calls = [] }
        await sequence.poll()
        await sequence.retry(.peacock)
        #expect(await services.calls == ["stop client", "peacock", "client", "patcher", "game"])
    }

    @Test func reopeningHitmanAfterPeacockDiedSendsTheGameAgain() async throws {
        await services.set { $0.hitmanAppears = false }
        try await sequence.play(game())
        for _ in 0..<47 { await sequence.poll() }
        await services.set { $0.alive.remove(.peacock); $0.calls = [] }
        await sequence.poll()
        await sequence.retry(.game)
        #expect(await services.calls == ["stop client", "peacock", "client", "game"])
    }

    @Test func hitmanStaysClosedIfAPartDiedDuringThePasswordBox() async throws {
        await services.set { $0.diesDuringPassword = .peacock }
        try await sequence.play(game())
        #expect(await !services.calls.contains("game"))
        #expect(sequence.parts[.peacock] == .problem("This stopped before HITMAN could open. Try again."))
        #expect(sequence.parts[.game] == .stopped)
        await services.set { $0.diesDuringPassword = nil; $0.calls = [] }
        await sequence.retry(.peacock)
        #expect(await services.calls == ["stop client", "peacock", "client", "game"])
    }

    @Test func damagedGameNeverReachesTheServer() async throws {
        let g = try await game()
        await helper.setDamaged(true)
        await sequence.play(g)
        #expect(await services.calls == ["peacock"])
        #expect(sequence.parts[.server] == .problem(DamagedGame().localizedDescription))
    }

    @Test func startingKeepsABackupOfTheSave() async throws {
        let g = try await game()
        let save = g.gameFile.deletingPathExtension().appendingPathExtension("apsave")
        let backup = g.folder.appending(path: "Progress backup.apsave")
        for text in ["one", "two"] {
            try Data(text.utf8).write(to: save)
            await sequence.play(g)
            #expect((try? String(contentsOf: backup, encoding: .utf8)) == text)
            await sequence.poll()
            await services.set { $0.hitmanOpen = false }
            await sequence.poll()
            #expect(await sequence.saveAndStop() == .stopped)
        }
        #expect(contents(g.folder).filter { $0.hasSuffix(".zip") }.count == 1)
    }

    @Test func playTwiceRunsOnce() async throws {
        let g = try await game()
        async let one: Void = sequence.play(g)
        async let two: Void = sequence.play(g)
        _ = await (one, two)
        #expect(await services.calls == ["peacock", "server", "client", "patcher", "game"])
    }

    @Test func quittingHitmanKeepsTheRest() async throws {
        try await playing()
        await services.set { $0.hitmanOpen = false }
        await sequence.poll()
        #expect(sequence.parts[.game] == .stopped)
        #expect(sequence.parts.filter { $0.value == .running }.count == 4)
        await sequence.retry(.game)
        #expect(await services.calls == ["game"])
    }

    @Test func reopeningHitmanStartsAMissingClientFirst() async throws {
        try await playing()
        await services.set { $0.hitmanOpen = false; $0.alive.remove(.client) }
        await sequence.poll()
        await sequence.retry(.game)
        #expect(await services.calls == ["client", "game"])
    }

    @Test func hitmanThatNeverAppearsIsReported() async throws {
        await services.set { $0.hitmanAppears = false }
        try await sequence.play(game())
        await sequence.poll()
        #expect(sequence.parts[.game] == .starting)
        for _ in 0..<45 { await sequence.poll() }
        #expect(sequence.parts[.game] == .problem("HITMAN didn't open. Check Steam, then try again."))
    }

    @Test func patcherTroubleIsShown() async throws {
        try await playing()
        await services.set { $0.troubles = [.patcher: "too new"] }
        await sequence.poll()
        #expect(sequence.parts[.patcher] == .problem("too new"))
        #expect(sequence.parts[.client] == .running)
        await services.set { $0.troubles = [:] }
        await sequence.poll()
        #expect(sequence.parts[.patcher] == .running)
    }

    @Test func saveAndStopRefusesWhileHitmanRuns() async throws {
        try await playing()
        #expect(await sequence.saveAndStop() == .gameOpen)
        #expect(await services.calls.isEmpty)
        #expect(sequence.phase == .playing)
    }

    @Test func saveAndStopOrder() async throws {
        try await playing()
        await services.set { $0.hitmanOpen = false }
        #expect(await sequence.saveAndStop() == .stopped)
        #expect(await services.calls == ["stop client", "stop server", "stop patcher", "stop peacock"])
        #expect(sequence.phase == .idle)
        #expect(sequence.game == nil)
    }

    @Test func partThatWontStopIsShown() async throws {
        try await playing()
        await services.set { $0.hitmanOpen = false; $0.failing = [.server] }
        #expect(await sequence.saveAndStop() == .failed)
        #expect(sequence.parts[.server] == .problem("server won't stop"))
        #expect(sequence.phase == .playing)
        #expect(await services.calls == ["stop client", "stop server"])
    }

    @Test func stuckPatcherDoesNotKeepPeacockRunning() async throws {
        try await playing()
        await services.set { $0.hitmanOpen = false; $0.failing = [.patcher] }
        #expect(await sequence.saveAndStop() == .failed)
        #expect(await services.calls == ["stop client", "stop server", "stop patcher", "stop peacock"])
        #expect(sequence.parts[.peacock] == .stopped)
        #expect(sequence.stopProblem == "patcher won't stop")
        await services.set { $0.failing = [] }
        #expect(await sequence.saveAndStop() == .stopped)
        #expect(sequence.stopProblem == nil)
    }

    @Test func serverOnlyGameStartsServerThenGame() async throws {
        let g = try await store.create(name: "b", kind: .balatro, settings: ["goal": .string("beat_decks")])
        await sequence.play(g)
        await sequence.poll()
        #expect(await services.calls == ["server", "game"])
        #expect(sequence.parts == [.server: .running, .game: .running])
        let run = try #require(await services.opened.first)
        #expect(run.player == "balatro-1")
        #expect(run.settings == ["goal": .string("beat_decks")])
        #expect(run.saves == g.folder.appending(path: "Saves"))
    }

    @Test func stoppedServerSaysWhatToDo() async throws {
        await sequence.play(try await store.create(name: "t", kind: .terraria, settings: [:]))
        await sequence.poll()
        #expect(sequence.serverMessage == nil)
        await services.set { $0.alive = [] }
        await sequence.poll()
        #expect(sequence.serverMessage == "The game server stopped. Press Try again. Then reload your world.")
        await sequence.retry(.server)
        #expect(sequence.serverMessage == nil)
        #expect(await services.calls.suffix(1) == ["server"])
    }

    @Test func serverOnlyGameStopsAfterItCloses() async throws {
        await sequence.play(try await store.create(name: "b", kind: .balatro, settings: [:]))
        await sequence.poll()
        await services.clear()
        #expect(await sequence.saveAndStop() == .gameOpen)
        #expect(await services.calls.isEmpty)
        await services.set { $0.openKinds = [] }
        #expect(await sequence.saveAndStop() == .stopped)
        #expect(await services.calls == ["stop server", "after close"])
    }

    @Test func failedTidyingUpIsReportedAndTriedAgain() async throws {
        await sequence.play(try await store.create(name: "b", kind: .balatro, settings: [:]))
        await services.set { $0.openKinds = []; $0.closing = "Your saves couldn't be put back." }
        await sequence.poll()
        await sequence.poll()
        await services.set { $0.openKinds = [.balatro] }
        await sequence.poll()
        await services.set { $0.openKinds = [] }
        await sequence.poll()
        #expect(await sequence.saveAndStop() == .failed)
        #expect(sequence.stopProblem == "Your saves couldn't be put back.")
        #expect(sequence.phase == .playing)
        await services.set { $0.closing = nil }
        #expect(await sequence.saveAndStop() == .stopped)
    }

    @Test func leftoverServerWaitsForItsGameToClose() async throws {
        await services.set { $0.found = [Leftover(part: .server, pid: 7, canStop: true)]; $0.openKinds = [.balatro] }
        await sequence.play(try await store.create(name: "s", kind: .shapez, settings: [:]))
        #expect(sequence.phase == .needsGameClosed(.balatro))
        #expect(await services.calls.isEmpty)
    }

    @Test func peacockIsLeftAloneByOtherGames() async throws {
        await services.set { $0.found = [Leftover(part: .peacock, pid: 7, canStop: true), Leftover(part: .patcher, pid: 8, canStop: true)] }
        await sequence.play(try await store.create(name: "s", kind: .shapez, settings: [:]))
        #expect(await services.calls == ["server", "game"])
    }

    @Test func pressingPlayTwiceCreatesOneGame() async throws {
        let form = SettingsForm(game: .hitman, description: try await FakeHelper().describe(.hitman), last: nil, helper: FakeHelper())
        while form.isChecking { try await Task.sleep(for: .milliseconds(20)) }
        async let one = form.create(in: store)
        async let two = form.create(in: store)
        let made = await [one, two].compactMap { $0 }
        #expect(made.count == 1)
        #expect(store.games().count == 1)
    }

    @Test func failedCreationKeepsTheSettings() async throws {
        let helper = FakeHelper()
        await helper.setFails(true)
        let failing = GameStore(root: try temporaryFolder(), support: try temporaryFolder(), helper: helper)
        let form = SettingsForm(game: .hitman, description: try await realHelper().describe(.hitman), last: nil, helper: helper)
        while form.isChecking { try await Task.sleep(for: .milliseconds(20)) }
        let before = form.settings
        #expect(await form.create(in: failing) == nil)
        #expect(form.creationError == "Not enough levels")
        #expect(form.settings == before)
        #expect(!form.isCreating)
    }
}
