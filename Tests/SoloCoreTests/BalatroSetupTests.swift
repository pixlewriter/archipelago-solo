import Foundation
import Testing
@testable import SoloCore

@MainActor struct BalatroSetupTests {
    let dir: URL
    let setup: BalatroSetup
    let run: Run

    init() async throws {
        dir = try temporaryFolder()
        setup = BalatroSetup(game: dir.appending(path: "Balatro"), mods: dir.appending(path: "Mods/Balatro"),
                             world: dir.appending(path: "balatro.apworld"))
        let store = GameStore(root: dir.appending(path: "Games"), support: dir.appending(path: "S"), helper: FakeHelper())
        run = store.run(for: try await store.create(name: "Ünï 1", kind: .balatro, settings: [:]))
    }

    private func put(_ paths: String...) throws {
        for p in paths {
            let url = dir.appending(path: p)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data().write(to: url)
        }
    }

    @Test func connectionFileIsWritten() throws {
        let folder = run.saves.appending(path: "Library/Application Support/Balatro")
        try setup.prepare(run, port: 38281)
        let file = folder.appending(path: "APSettings.json")
        let written = try #require(try JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: AnyHashable])
        #expect(written == ["APAddress": "localhost", "APPort": 38281, "APSlot": run.player, "APPassword": ""])
        // Continuing a run keeps everything else in its folder.
        try Data("profile".utf8).write(to: folder.appending(path: "settings.jkr"))
        try setup.prepare(run, port: 38281)
        #expect(contents(folder) == ["APSettings.json", "settings.jkr"])
    }

    /// While the tutorial is unfinished, Balatro starts over instead of offering to continue a round.
    @Test func tutorialIsAlreadyDoneInANewRun() throws {
        let file = run.saves.appending(path: "Library/Application Support/Balatro/settings.jkr")
        try setup.prepare(run, port: 38281)
        #expect(try String(contentsOf: file, encoding: .utf8) == #"return {["tutorial_complete"]=true,}"#)
        // What the game saved itself is kept.
        try Data("the game's own".utf8).write(to: file)
        try setup.prepare(run, port: 38281)
        #expect(try String(contentsOf: file, encoding: .utf8) == "the game's own")
    }

    @Test func opensWithItsOwnModsAndSaves() {
        let c = setup.open(run)
        #expect(c.program == dir.path + "/Balatro/Balatro.app/Contents/MacOS/love")
        #expect(c.folder.path == dir.path + "/Balatro")
        #expect(c.environment == ["DYLD_INSERT_LIBRARIES": dir.path + "/Balatro/liblovely.dylib",
                                  "LOVELY_MOD_DIR": dir.path + "/Mods/Balatro", "HOME": run.saves.path])
        #expect(!c.handsOver)
    }

    @Test func missingModIsExplained() throws {
        #expect(setup.missing() == "Balatro isn't installed.")
        try put("Balatro/Balatro.app/Contents/MacOS/love")
        #expect(setup.missing() == "Balatro's mod loader isn't installed.")
        try put("Balatro/liblovely.dylib", "Mods/Balatro/Steamodded/version.lua")
        #expect(setup.missing() == "Balatro's Archipelago mod isn't installed.")
        try put("Mods/Balatro/BalatroAP/randomizer.lua")
        #expect(setup.missing() == "Balatro's Archipelago mod isn't installed.")
        try put("balatro.apworld")
        #expect(setup.missing() == nil)
    }

    /// Any open Balatro counts, also one started from Steam or Crosswind.
    @Test func anyOpenBalatroIsFound() {
        #expect(setup.matches(path: "/x/Balatro.app/Contents/MacOS/love", command: "./Balatro.app/Contents/MacOS/love"))
        #expect(setup.matches(path: "./Balatro.app/Contents/MacOS/love", command: ""))
        #expect(!setup.matches(path: "/Applications/love.app/Contents/MacOS/love", command: ""))
    }
}
