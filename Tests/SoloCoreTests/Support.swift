import Foundation
@testable import SoloCore

let home = FileManager.default.homeDirectoryForCurrentUser
let projectRoot = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()

func realHelper() -> HelperClient {
    HelperClient(python: home.appending(path: "Archipelago/venv/bin/python"),
                 script: projectRoot.appending(path: "helper/solo_helper.py"))
}

func temporaryFolder() throws -> URL {
    let url = FileManager.default.temporaryDirectory.appending(path: "solo tests \(UUID().uuidString)")
    try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
    return url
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
    func describe() async throws -> Description { Description(options: [:], levels: [], items: [], defaults: [:]) }
    func validate(_ s: Settings) async throws -> [Problem] { [] }
    func generate(_ s: Settings, into: URL) async throws -> URL {
        if fails { throw SoloError("Not enough levels") }
        generated += 1
        let file = into.appending(path: "AP_\(generated).zip")
        try Data("game \(generated)".utf8).write(to: file)
        return file
    }
    func progress(of gameFile: URL) async throws -> SoloCore.Progress {
        if damaged { throw DamagedGame() }
        if stopped { throw SoloError("The settings helper stopped. Try again.") }
        return .init(goalMode: "number_of_completions", done: 0, needed: 10, complete: false, difficulty: "professional", checks: 0)
    }
}
