import Foundation
import Observation

/// The parts of a running game, in the order they must start.
/// The client comes before HITMAN on purpose: Peacock keeps finished checks in one
/// profile for all games and only swaps in the right ones when HITMAN logs in.
public enum Part: CaseIterable, Sendable { case peacock, server, client, patcher, hitman }

public enum PartState: Equatable, Sendable { case stopped, starting, running, problem(String) }
public enum PatcherResult: Sendable { case started, cancelled }
public enum StopResult: Sendable { case stopped, hitmanOpen, failed }

public struct Leftover: Equatable, Sendable {
    public let part: Part
    public let pid: Int32
    public let canStop: Bool
    public init(part: Part, pid: Int32, canStop: Bool) { self.part = part; self.pid = pid; self.canStop = canStop }
}

public protocol Services: Sendable {
    func hitmanIsRunning() async -> Bool
    func leftovers() async -> [Leftover]
    func stop(_ l: [Leftover]) async throws
    /// Returns once Peacock answers.
    func startPeacock() async throws
    /// Returns once the server accepts connections. Also starts the item popups.
    func startServer(_ gameFile: URL) async throws
    /// Returns once this game's data has reached Peacock.
    func startClient() async throws
    func startPatcher() async throws -> PatcherResult
    func openHitman() async throws
    func isAlive(_ p: Part) async -> Bool
    /// Does nothing if the part isn't running.
    func stopPart(_ p: Part) async throws
    /// A problem in a part that is still running, or nil.
    func trouble(_ p: Part) async -> String?
    func log(for p: Part) -> URL
}

@MainActor @Observable public final class LaunchSequence {
    public enum Phase: Equatable { case idle, needsHitmanClosed, needsLeftoversStopped([Part]), starting, playing, stopping }

    public private(set) var phase = Phase.idle
    public private(set) var parts: [Part: PartState] = [:]
    public private(set) var game: Game?

    /// Why the last Save and stop didn't finish.
    public private(set) var stopProblem: String?

    private let services: Services
    private let store: GameStore
    private var blocking: [Leftover] = []
    /// True once every part has started, so Try again only concerns the part itself.
    private var chainFinished = false
    private var hitmanPolls = 0
    private var checking = false

    public init(services: Services, store: GameStore) {
        self.services = services
        self.store = store
        resetParts()
    }

    public func log(for p: Part) -> URL { services.log(for: p) }

    private func resetParts() { parts = Dictionary(uniqueKeysWithValues: Part.allCases.map { ($0, .stopped) }) }

    public func play(_ g: Game) async {
        switch phase {
        case .idle, .needsHitmanClosed, .needsLeftoversStopped: break
        default: return
        }
        guard !checking else { return }
        checking = true
        defer { checking = false }
        game = g
        chainFinished = false
        resetParts()
        if await services.hitmanIsRunning() { phase = .needsHitmanClosed; return }
        let found = await services.leftovers()
        // A patcher started from Terminal runs as administrator. It can't be stopped, but works as it is.
        if found.contains(where: { $0.part == .patcher && !$0.canStop }) { parts[.patcher] = .running }
        blocking = found.filter { !($0.part == .patcher && !$0.canStop) }
        if !blocking.isEmpty {
            phase = .needsLeftoversStopped(Part.allCases.filter { p in blocking.contains { $0.part == p } })
            return
        }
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
        case .needsHitmanClosed, .needsLeftoversStopped: phase = .idle; game = nil
        default: break
        }
    }

    private func startMissingParts() async {
        phase = .starting
        for p in Part.allCases where parts[p] != .running {
            guard await start(p) else { break }
            if p == .hitman { chainFinished = true }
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
                try await services.startServer(game.gameFile)
            case .client: try await services.startClient()
            case .patcher:
                if try await services.startPatcher() == .cancelled { parts[p] = .stopped; return false }
            case .hitman:
                // Something may have closed while the password box was open.
                for q in Part.allCases where q != .hitman {
                    if await !services.isAlive(q) {
                        parts[q] = .problem("This stopped before HITMAN could open. Try again.")
                        parts[.hitman] = .stopped
                        return false
                    }
                }
                hitmanPolls = 0
                try await services.openHitman()
                return true  // poll() marks it as running once its window exists
            }
            parts[p] = .running
            return true
        } catch {
            parts[p] = .problem(error.localizedDescription)
            return false
        }
    }

    public func retry(_ p: Part) async {
        guard phase == .playing, parts[p] != .running, parts[p] != .starting else { return }
        if !chainFinished || p == .hitman { await startMissingParts(); return }
        phase = .starting
        if await start(p), p == .peacock { _ = await start(.client) }
        phase = .playing
    }

    public func saveAndStop() async -> StopResult {
        guard phase == .playing else { return .failed }
        phase = .stopping
        stopProblem = nil
        let opening = parts[.hitman] == .starting
        if await services.hitmanIsRunning() || opening { phase = .playing; return .hitmanOpen }
        for p in [Part.client, .server, .patcher, .peacock] {
            do { try await services.stopPart(p); parts[p] = .stopped } catch {
                parts[p] = .problem(error.localizedDescription)
                stopProblem = error.localizedDescription
                // The game is saved by then, so a stuck patcher needn't keep Peacock running.
                if p != .patcher { break }
            }
        }
        if stopProblem != nil { phase = .playing; return .failed }
        resetParts()
        game = nil
        phase = .idle
        return .stopped
    }

    /// Called every 2 seconds while playing.
    public func poll() async {
        guard phase == .playing else { return }
        for p in Part.allCases {
            let alive = await services.isAlive(p)
            let trouble = alive ? await services.trouble(p) : nil
            guard phase == .playing else { return }
            switch parts[p] {
            case .running where !alive: parts[p] = .stopped
            case .running where trouble != nil: parts[p] = .problem(trouble!)
            case .problem where p == .patcher && alive && trouble == nil: parts[p] = .running
            case .starting where p == .hitman:
                hitmanPolls += 1
                if alive { parts[p] = .running }
                else if hitmanPolls > 45 { parts[p] = .problem("HITMAN didn't open. Check Steam, then try again.") }
            case .stopped where p == .hitman && alive, .problem where p == .hitman && alive: parts[p] = .running
            default: break
            }
        }
    }
}
