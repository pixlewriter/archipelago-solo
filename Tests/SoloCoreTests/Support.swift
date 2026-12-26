import Foundation
@testable import SoloCore

let home = FileManager.default.homeDirectoryForCurrentUser
let projectRoot = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()

func realHelper() -> HelperClient {
    HelperClient(python: home.appending(path: "Archipelago/venv/bin/python"),
                 script: projectRoot.appending(path: "helper/solo_helper.py"))
}

/// One helper for tests that only ask about settings, so they don't each load Archipelago.
let settingsHelper = realHelper()

func temporaryFolder() throws -> URL {
    let url = FileManager.default.temporaryDirectory.appending(path: "solo tests \(UUID().uuidString)")
    try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
    return url
}

/// For tests that only care about the game's file.
extension MacServices {
    func startServer(_ file: URL, popups: Bool = true) async throws {
        try await startServer(Game(id: UUID(), kind: .hitman, player: "Agent47", name: "x", created: .now, lastPlayed: nil,
                                   folder: file.deletingLastPathComponent(), gameFile: file, isReadable: true), popups: popups)
    }
}

func contents(_ url: URL) -> [String] {
    ((try? FileManager.default.contentsOfDirectory(atPath: url.path)) ?? []).sorted()
}

actor FakeHelper: Helper {
    var fails = false
    var generated = 0
    var damaged = false
    var stopped = false
    func setDamaged(_ v: Bool) { damaged = v }
    func setStopped(_ v: Bool) { stopped = v }
    func setFails(_ v: Bool) { fails = v }
    func describe(_ game: GameKind) async throws -> Description { Description(options: [:], levels: [], items: [], defaults: [:]) }
    func validate(_ s: Settings, game: GameKind) async throws -> [Problem] { [] }
    func generate(_ s: Settings, game: GameKind, into: URL) async throws -> MadeGame {
        if fails { throw SoloError("Not enough levels") }
        generated += 1
        let file = into.appending(path: "AP_\(generated).zip")
        try Data("game \(generated)".utf8).write(to: file)
        return MadeGame(file: file, player: game == .hitman ? "Agent47" : "\(game.rawValue)-1")
    }
    func received(in gameFile: URL, game: GameKind) async throws -> Received { Received(items: [], kinds: [:]) }
    func spoiler(in gameFile: URL, game: GameKind) async throws -> SpoilerLog { SpoilerLog(starting: [], places: [], steps: [], settings: [], more: []) }
    func progress(of gameFile: URL, game: GameKind) async throws -> SoloCore.Progress {
        if damaged { throw DamagedGame() }
        if stopped { throw SoloError("The settings helper stopped. Try again.") }
        return .init(goalMode: "number_of_completions", done: 0, needed: 10, complete: false, detail: "professional", checks: 0)
    }
}

/// A stand-in for archipelago.gg on this computer, with one room.
final class StandInSite {
    let url, room: String
    private let process = Process(), input = Pipe()
    init() throws {
        let out = Pipe()
        process.executableURL = home.appending(path: "Archipelago/venv/bin/python")
        process.arguments = ["-W", "ignore", projectRoot.appending(path: "Tests/stand_in_room.py").path]
        process.standardOutput = out; process.standardInput = input; process.standardError = FileHandle.nullDevice
        try process.run()
        let words = String(decoding: out.fileHandleForReading.availableData, as: UTF8.self).split(whereSeparator: \.isWhitespace).map(String.init)
        guard words.count == 2 else { throw SoloError("The stand-in website didn't start.") }
        (url, room) = (words[0], words[1])
    }
    func stop() { try? input.fileHandleForWriting.close() }
}
