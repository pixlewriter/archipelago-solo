import Foundation

public protocol Helper: Sendable {
    func describe(_ game: GameKind) async throws -> Description
    func validate(_ s: Settings, game: GameKind) async throws -> [Problem]
    func generate(_ s: Settings, game: GameKind, into: URL) async throws -> MadeGame
    func progress(of gameFile: URL, game: GameKind) async throws -> Progress
    func received(in gameFile: URL, game: GameKind) async throws -> Received
    func spoiler(in gameFile: URL, game: GameKind) async throws -> SpoilerLog
    func shared(run: URL, game: GameKind) async throws -> SharedState
    func room(at link: String) async throws -> RoomLookup
    /// What the player can ask a hint for. Without the run's file, that is everything in the game.
    func hintItems(in gameFile: URL?, game: GameKind, slot: Int) async throws -> HintList
    /// What every item does. With the run's file, also how many it has and which steps.
    func guide(to game: GameKind, run gameFile: URL?, slot: Int) async throws -> ItemGuide
    func spoiler(in gameFile: URL, game: GameKind, slot: Int) async throws -> SpoilerLog
    func players(in file: URL) async throws -> [RoomLookup.Player]
    func export(_ s: Settings, game: GameKind, player: OwnPlayer, to: URL) async throws
    func generateShared(_ s: Settings, game: GameKind, player: OwnPlayer, friends: [URL], into: URL) async throws -> MadeSharedGame
    func makeRoom(run: URL, session: URL) async throws -> MadeRoom
    func useRoom(at link: String, run: URL) async throws -> MadeRoom
}

public extension Helper {
    private var none: SoloError { SoloError("Shared runs aren't available here.") }
    func shared(run: URL, game: GameKind) async throws -> SharedState { throw none }
    func room(at link: String) async throws -> RoomLookup { throw none }
    func hintItems(in gameFile: URL?, game: GameKind, slot: Int) async throws -> HintList { throw none }
    func guide(to game: GameKind, run gameFile: URL?, slot: Int) async throws -> ItemGuide { throw none }
    func spoiler(in gameFile: URL, game: GameKind, slot: Int) async throws -> SpoilerLog { try await spoiler(in: gameFile, game: game) }
    func players(in file: URL) async throws -> [RoomLookup.Player] { throw none }
    func export(_ s: Settings, game: GameKind, player: OwnPlayer, to: URL) async throws { throw none }
    func generateShared(_ s: Settings, game: GameKind, player: OwnPlayer, friends: [URL], into: URL) async throws -> MadeSharedGame { throw none }
    func makeRoom(run: URL, session: URL) async throws -> MadeRoom { throw none }
    func useRoom(at link: String, run: URL) async throws -> MadeRoom { throw none }
}

/// A newly created game: its file, and the name its player has on the server.
public struct MadeGame: Equatable, Sendable {
    public let file: URL
    public let player: String
    public init(file: URL, player: String) { self.file = file; self.player = player }
}

/// Keeps one helper process running and matches replies to requests.
/// If the helper dies, waiting requests fail and the next one starts a new helper.
public actor HelperClient: Helper {
    private let python, script: URL
    private let log: URL?
    private let arguments: [String]
    private var process: Process?
    private var input: FileHandle?
    private var nextID = 0
    private var waiting: [Int: CheckedContinuation<Data, Error>] = [:]

    public init(python: URL, script: URL, log: URL? = nil, arguments: [String] = []) {
        self.python = python; self.script = script; self.log = log; self.arguments = arguments
        signal(SIGPIPE, SIG_IGN)  // writing to a dead helper should fail, not end the app
    }

    var processID: Int32? { process?.processIdentifier }

    private struct Args: Encodable {
        let game: String
        var settings: Settings?
        var out_dir, game_file, run_dir: String?
        var slot: Int?
        var name, path: String?
        var shared_deaths: Bool?
        var files: [String]?
        var hint_cost: Int?
    }

    public func describe(_ game: GameKind) async throws -> Description { try await ask("describe", Args(game: game.rawValue)) }

    public func validate(_ s: Settings, game: GameKind) async throws -> [Problem] {
        struct Result: Decodable { let problems: [Problem] }
        let r: Result = try await ask("validate", Args(game: game.rawValue, settings: s))
        return r.problems
    }

    public func generate(_ s: Settings, game: GameKind, into: URL) async throws -> MadeGame {
        struct Result: Decodable { let file, player: String }
        let r: Result = try await ask("generate", Args(game: game.rawValue, settings: s, out_dir: into.path))
        return MadeGame(file: URL(filePath: r.file), player: r.player)
    }

    public func progress(of gameFile: URL, game: GameKind) async throws -> Progress {
        try await ask("progress", Args(game: game.rawValue, game_file: gameFile.path))
    }

    public func received(in gameFile: URL, game: GameKind) async throws -> Received {
        try await ask("received", Args(game: game.rawValue, game_file: gameFile.path))
    }

    public func spoiler(in gameFile: URL, game: GameKind) async throws -> SpoilerLog {
        try await ask("spoiler", Args(game: game.rawValue, game_file: gameFile.path))
    }

    public func hintItems(in gameFile: URL?, game: GameKind, slot: Int) async throws -> HintList {
        struct Args: Encodable { let game: String; let game_file: String?; let slot: Int }
        return try await ask("hint_items", Args(game: game.rawValue, game_file: gameFile?.path, slot: slot))
    }

    public func guide(to game: GameKind, run gameFile: URL?, slot: Int) async throws -> ItemGuide {
        struct Args: Encodable { let game: String; let game_file: String?; let slot: Int; let balatro: String? }
        return try await ask("guide", Args(game: game.rawValue, game_file: gameFile?.path, slot: slot, balatro: game == .balatro ? Self.balatro.path : nil))
    }

    /// Balatro's own files, which say what its cards do.
    private static let balatro = FileManager.default.homeDirectoryForCurrentUser
        .appending(path: "Library/Application Support/Steam/steamapps/common/Balatro/Balatro.app/Contents/Resources/Balatro.love")

    public func shared(run: URL, game: GameKind) async throws -> SharedState {
        try await ask("shared", Args(game: game.rawValue, run_dir: run.path))
    }

    public func room(at link: String) async throws -> RoomLookup {
        struct Args: Encodable { let link: String }
        return try await ask("room", Args(link: link))
    }

    public func spoiler(in gameFile: URL, game: GameKind, slot: Int) async throws -> SpoilerLog {
        try await ask("spoiler", Args(game: game.rawValue, game_file: gameFile.path, slot: slot))
    }

    public func players(in file: URL) async throws -> [RoomLookup.Player] {
        struct Args: Encodable { let path: String }
        struct Result: Decodable { let players: [RoomLookup.Player] }
        let r: Result = try await ask("player_file", Args(path: file.path))
        return r.players
    }

    public func export(_ s: Settings, game: GameKind, player: OwnPlayer, to: URL) async throws {
        struct Nothing: Decodable {}
        let _: Nothing = try await ask("export", Args(game: game.rawValue, settings: s, name: player.name, path: to.path, shared_deaths: player.sharedDeaths))
    }

    public func generateShared(_ s: Settings, game: GameKind, player: OwnPlayer, friends: [URL], into: URL) async throws -> MadeSharedGame {
        struct Result: Decodable { let file, seed: String; let slot: Int; let players: [SharedPlayer] }
        let r: Result = try await ask("generate_shared", Args(game: game.rawValue, settings: s, out_dir: into.path, name: player.name,
                                                              shared_deaths: player.sharedDeaths, files: friends.map(\.path), hint_cost: player.hintPrice))
        return MadeSharedGame(file: URL(filePath: r.file), seed: r.seed, slot: r.slot, players: r.players)
    }

    public func makeRoom(run: URL, session: URL) async throws -> MadeRoom {
        struct Args: Encodable { let run_dir, session_file: String }
        return try await ask("make_room", Args(run_dir: run.path, session_file: session.path))
    }

    public func useRoom(at link: String, run: URL) async throws -> MadeRoom {
        struct Args: Encodable { let run_dir, link: String }
        return try await ask("use_room", Args(run_dir: run.path, link: link))
    }

    private struct Request<A: Encodable>: Encodable { let id: Int; let cmd: String; let args: A }
    private struct Status: Decodable { let id: Int?; let ok: Bool; let error: String?; let damaged: Bool? }
    private struct Reply<R: Decodable>: Decodable { let result: R }

    private func ask<A: Encodable, R: Decodable>(_ cmd: String, _ args: A) async throws -> R {
        let input = try runningInput()
        nextID += 1
        let id = nextID
        let line = try JSONEncoder().encode(Request(id: id, cmd: cmd, args: args)) + Data("\n".utf8)
        let data: Data = try await withCheckedThrowingContinuation { c in
            waiting[id] = c
            do { try input.write(contentsOf: line) } catch {
                waiting.removeValue(forKey: id)?.resume(throwing: Self.stopped)
            }
        }
        let status = try JSONDecoder().decode(Status.self, from: data)
        if status.damaged == true { throw DamagedGame() }
        guard status.ok else { throw SoloError(status.error ?? "Something went wrong.") }
        return try JSONDecoder().decode(Reply<R>.self, from: data).result
    }

    private static let stopped = SoloError("The settings helper stopped. Try again.")

    private func runningInput() throws -> FileHandle {
        if let process, process.isRunning, let input { return input }
        let p = Process(), stdin = Pipe(), stdout = Pipe()
        p.executableURL = python
        p.arguments = ["-B", "-W", "ignore", script.path] + arguments  // -B: write nothing inside the app
        p.environment = MacServices.cleanEnvironment(ProcessInfo.processInfo.environment)
        p.standardInput = stdin
        p.standardOutput = stdout
        if let log {
            FileManager.default.createFile(atPath: log.path, contents: nil)
            p.standardError = try FileHandle(forWritingTo: log)
        } else {
            p.standardError = FileHandle.nullDevice
        }
        do { try p.run() } catch { throw SoloError("The settings helper couldn't start. Is Archipelago still installed?") }
        process = p
        input = stdin.fileHandleForWriting
        let out = stdout.fileHandleForReading
        // Reading waits, so it gets a thread of its own. Swift's shared threads are few,
        // and with all of them waiting nothing else in the app could run.
        let (chunks, more) = AsyncStream.makeStream(of: Data.self)
        Thread.detachNewThread {
            while case let chunk = out.availableData, !chunk.isEmpty { more.yield(chunk) }
            more.finish()
        }
        Task { [weak self] in
            var buffer = Data()
            for await chunk in chunks {
                buffer.append(chunk)
                while let end = buffer.firstIndex(of: 10) {
                    await self?.received(Data(buffer[buffer.startIndex..<end]))
                    buffer.removeSubrange(buffer.startIndex...end)
                }
            }
            await self?.ended(p)
        }
        return stdin.fileHandleForWriting
    }

    private func received(_ line: Data) {
        guard let id = (try? JSONDecoder().decode(Status.self, from: line))?.id else { return }
        waiting.removeValue(forKey: id)?.resume(returning: line)
    }

    private func ended(_ p: Process) {
        guard p === process else { return }
        process = nil
        input = nil
        for c in waiting.values { c.resume(throwing: Self.stopped) }
        waiting = [:]
    }
}
