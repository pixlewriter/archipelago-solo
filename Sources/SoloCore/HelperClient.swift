import Foundation

public protocol Helper: Sendable {
    func describe() async throws -> Description
    func validate(_ s: Settings) async throws -> [Problem]
    func generate(_ s: Settings, into: URL) async throws -> URL
    func progress(of gameFile: URL) async throws -> Progress
}

/// Keeps one helper process running and matches replies to requests.
/// If the helper dies, waiting requests fail and the next one starts a new helper.
public actor HelperClient: Helper {
    private let python, script: URL
    private let log: URL?
    private var process: Process?
    private var input: FileHandle?
    private var nextID = 0
    private var waiting: [Int: CheckedContinuation<Data, Error>] = [:]

    public init(python: URL, script: URL, log: URL? = nil) {
        self.python = python; self.script = script; self.log = log
        signal(SIGPIPE, SIG_IGN)  // writing to a dead helper should fail, not end the app
    }

    var processID: Int32? { process?.processIdentifier }

    public func describe() async throws -> Description { try await ask("describe", [String: String]()) }

    public func validate(_ s: Settings) async throws -> [Problem] {
        struct Result: Decodable { let problems: [Problem] }
        let r: Result = try await ask("validate", ["settings": s])
        return r.problems
    }

    public func generate(_ s: Settings, into: URL) async throws -> URL {
        struct Args: Encodable { let settings: Settings; let out_dir: String }
        struct Result: Decodable { let file: String }
        let r: Result = try await ask("generate", Args(settings: s, out_dir: into.path))
        return URL(filePath: r.file)
    }

    public func progress(of gameFile: URL) async throws -> Progress {
        try await ask("progress", ["game_file": gameFile.path])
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
        p.arguments = ["-W", "ignore", script.path]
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
        Task.detached { [weak self] in
            var buffer = Data()
            while true {
                let chunk = out.availableData
                if chunk.isEmpty { break }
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
