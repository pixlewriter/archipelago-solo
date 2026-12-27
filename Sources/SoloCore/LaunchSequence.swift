import Foundation
import Observation

/// The parts of a running game, in the order HITMAN's must start. Other games use fewer.
/// The client comes before HITMAN on purpose: Peacock keeps finished checks in one
/// profile for all games and only swaps in the right ones when HITMAN logs in.
public enum Part: CaseIterable, Sendable { case peacock, server, client, patcher, game }

public enum PartState: Equatable, Sendable { case stopped, starting, running, problem(String) }
public enum PatcherResult: Sendable { case started, cancelled }
public enum StopResult: Sendable { case stopped, gameOpen, failed }

public struct Leftover: Equatable, Sendable {
    public let part: Part
    public let pid: Int32
    public let canStop: Bool
    public init(part: Part, pid: Int32, canStop: Bool) { self.part = part; self.pid = pid; self.canStop = canStop }
}

public protocol Services: Sendable {
    /// What still has to be installed for this game, or nil when it's ready.
    func missing(_ k: GameKind) async -> String?
    func gameIsRunning(_ k: GameKind) async -> Bool
    func leftovers() async -> [Leftover]
    func stop(_ l: [Leftover]) async throws
    /// Returns once Peacock answers.
    func startPeacock() async throws
    /// Returns once the server accepts connections, or for a shared run, once its room is connected.
    /// Can also start the item popups.
    func startServer(_ g: Game, popups: Bool) async throws
    /// Returns once this game's data has reached Peacock.
    func startClient(player: String) async throws
    func startPatcher() async throws -> PatcherResult
    func openGame(_ r: Run) async throws
    /// Tidies up once the game has closed and every other part has stopped.
    func afterClose(_ r: Run) async throws
    /// For every part except the game, which gameIsRunning covers.
    func isAlive(_ p: Part) async -> Bool
    /// Does nothing if the part isn't running.
    func stopPart(_ p: Part) async throws
    /// A problem in a part that is still running, or nil.
    func trouble(_ p: Part) async -> String?
    func log(for p: Part) -> URL
    /// Passes a request on. False when there is nowhere to send it.
    func askHint(_ item: Int) async -> Bool
    /// Whether something is listening for hints. A listener that stopped can't say so itself.
    func hearsHints() async -> Bool
    /// Changes what hints cost in the solo run being played.
    func setHintPrice(_ percent: Int) async
    /// Starts a solo run's hint listener again.
    func restartHints() async
    /// Where hints and answers appear.
    func hintLog(shared: Bool) -> URL
}

@MainActor @Observable public final class LaunchSequence {
    public enum Phase: Equatable { case idle, needsGameClosed(GameKind), needsLeftoversStopped([Part]), starting, playing, stopping }

    public private(set) var phase = Phase.idle
    public private(set) var parts: [Part: PartState] = [:]
    public private(set) var game: Game?

    /// Why the last Save and stop didn't finish.
    public private(set) var stopProblem: String?

    /// What to do inside the game, decided when it started.
    public private(set) var steps: [Step] = []

    private let services: Services
    private let store: GameStore
    private var blocking: [Leftover] = []
    /// True once every part has started, so Try again only concerns the part itself.
    private var chainFinished = false
    private var gamePolls = 0
    private var checking = false

    public init(services: Services, store: GameStore) {
        self.services = services
        self.store = store
        resetParts()
    }

    public func log(for p: Part) -> URL { services.log(for: p) }

    public var definition: GameDefinition { .of(game?.kind ?? .hitman) }

    /// Shown while the game is open without its server.
    public var serverMessage: String? {
        guard phase == .playing, parts[.server] == .stopped, parts[.game] == .running else { return nil }
        return [game?.isShared == true ? "The connection to the room stopped. Press Try again." : "The game server stopped. Press Try again.", definition.afterServerStops].filter { !$0.isEmpty }.joined(separator: " ")
    }

    private func resetParts() { parts = Dictionary(uniqueKeysWithValues: definition.parts.map { ($0, .stopped) }) }

    private func isAlive(_ p: Part) async -> Bool {
        p == .game ? await services.gameIsRunning(definition.kind) : await services.isAlive(p)
    }

    public func play(_ g: Game) async {
        switch phase {
        case .idle, .needsGameClosed, .needsLeftoversStopped: break
        default: return
        }
        guard !checking else { return }
        checking = true
        defer { checking = false }
        game = g
        chainFinished = false
        resetParts()
        if await services.gameIsRunning(g.kind) { phase = .needsGameClosed(g.kind); return }
        // Peacock and the patcher only concern HITMAN, but any game may have left a server or client.
        let found = await services.leftovers().filter { definition.parts.contains($0.part) || $0.part == .client }
        // Whichever game that server belongs to must close first, or its last checks are lost.
        if found.contains(where: { $0.part == .server }) {
            for k in GameKind.allCases where await services.gameIsRunning(k) { phase = .needsGameClosed(k); return }
        }
        // A patcher started from Terminal runs as administrator. It can't be stopped, but works as it is.
        if found.contains(where: { $0.part == .patcher && !$0.canStop }) { parts[.patcher] = .running }
        blocking = found.filter { !($0.part == .patcher && !$0.canStop) }
        if !blocking.isEmpty {
            phase = .needsLeftoversStopped(Part.allCases.filter { p in blocking.contains { $0.part == p } })
            return
        }
        steps = definition.steps(store.run(for: g))
        try? store.markPlayed(g)
        await startMissingParts()
    }

    public func stopLeftoversAndPlay() async {
        guard case .needsLeftoversStopped = phase, let g = game else { return }
        phase = .stopping
        do { try await services.stop(blocking) } catch {
            for l in blocking { parts[l.part] = .problem(error.localizedDescription) }
        }
        phase = .idle
        await play(g)
    }

    public func cancel() {
        switch phase {
        case .needsGameClosed, .needsLeftoversStopped: phase = .idle; game = nil
        default: break
        }
    }

    private func startMissingParts() async {
        phase = .starting
        for p in definition.parts where parts[p] != .running {
            guard await start(p) else { break }
            if p == .game { chainFinished = true }
        }
        phase = .playing
    }

    private func start(_ p: Part) async -> Bool {
        guard let game else { return false }
        parts[p] = .starting
        do {
            switch p {
            case .peacock:
                // A new Peacock knows nothing about this game until the client sends it again.
                if parts[.client] != .stopped {
                    try await services.stopPart(.client)
                    parts[.client] = .stopped
                }
                try await services.startPeacock()
            case .server:
                try await store.prepare(game)
                try await services.startServer(game, popups: definition.hasPopups)
            case .client: try await services.startClient(player: game.player)
            case .patcher:
                if try await services.startPatcher() == .cancelled { parts[p] = .stopped; return false }
            case .game:
                // Something may have closed while the password box was open.
                for q in definition.parts where q != .game {
                    if await !isAlive(q) {
                        parts[q] = .problem("This stopped before \(definition.title) could open. Try again.")
                        parts[.game] = .stopped
                        return false
                    }
                }
                gamePolls = 0
                try await services.openGame(store.run(for: game))
                return true  // poll() marks it as running once its window exists
            }
            parts[p] = .running
            return true
        } catch {
            parts[p] = .problem(error.localizedDescription)
            return false
        }
    }

    /// The server is told now, and again whenever it starts.
    public func setHintPrice(_ percent: Int) async {
        guard game?.isShared == false else { return }
        game?.hintPrice = percent
        await services.setHintPrice(percent)
    }

    public func retry(_ p: Part) async {
        guard phase == .playing, parts[p] != .running, parts[p] != .starting else { return }
        if !chainFinished || p == .game { await startMissingParts(); return }
        phase = .starting
        if await start(p), p == .peacock { _ = await start(.client) }
        phase = .playing
    }

    public func saveAndStop() async -> StopResult {
        guard phase == .playing else { return .failed }
        phase = .stopping
        stopProblem = nil
        let opening = parts[.game] == .starting
        if await isAlive(.game) || opening { phase = .playing; return .gameOpen }
        for p in definition.stopOrder {
            do { try await services.stopPart(p); parts[p] = .stopped } catch {
                parts[p] = .problem(error.localizedDescription)
                stopProblem = error.localizedDescription
                // The game is saved by then, so a stuck patcher needn't keep Peacock running.
                if p != .patcher { break }
            }
        }
        if stopProblem == nil, let game {
            do { try await services.afterClose(store.run(for: game)) } catch { stopProblem = error.localizedDescription }
        }
        if stopProblem != nil { phase = .playing; return .failed }
        game = nil
        steps = []
        resetParts()
        phase = .idle
        return .stopped
    }

    /// Called every 2 seconds while playing.
    public func poll() async {
        guard phase == .playing else { return }
        for p in definition.parts {
            let alive = await isAlive(p)
            let trouble = alive ? await services.trouble(p) : nil
            guard phase == .playing else { return }
            switch parts[p] {
            case .running where !alive: parts[p] = .stopped
            case .running where trouble != nil: parts[p] = .problem(trouble!)
            case .problem where p == .patcher && alive && trouble == nil: parts[p] = .running
            case .starting where p == .game:
                gamePolls += 1
                if alive { parts[p] = .running }
                else if gamePolls > 45 { parts[p] = .problem("\(definition.title) didn't open. Check Steam, then try again.") }
            case .stopped where p == .game && alive, .problem where p == .game && alive: parts[p] = .running
            default: break
            }
        }
    }
}
