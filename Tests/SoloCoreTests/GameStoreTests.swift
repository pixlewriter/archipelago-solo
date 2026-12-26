import Foundation
import Testing
@testable import SoloCore

@MainActor struct GameStoreTests {
    let base: URL, root: URL, support: URL, old: URL
    let helper = FakeHelper()
    let store: GameStore

    init() throws {
        base = try temporaryFolder()
        root = base.appending(path: "Games"); support = base.appending(path: "Support"); old = base.appending(path: "Old")
        let trash = base.appending(path: "Trash")
        try FileManager.default.createDirectory(at: trash, withIntermediateDirectories: true)
        store = GameStore(root: root, support: support, helper: helper) {
            try FileManager.default.moveItem(at: $0, to: trash.appending(path: $0.lastPathComponent))
        }
    }

    func makeOldRun() throws {
        try FileManager.default.createDirectory(at: old, withIntermediateDirectories: true)
        for (name, age) in [("AP_1", 100.0), ("AP_2", 10.0)] {
            for ext in ["zip", "apsave"] {
                let f = old.appending(path: "\(name).\(ext)")
                try Data("\(name) \(ext)".utf8).write(to: f)
                try FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSinceNow: -age)], ofItemAtPath: f.path)
            }
        }
    }

    @Test func createMovesFinishedGameIntoPlace() async throws {
        let settings: Settings = ["goal_amount": .int(3), "random_targets": .bool(true), "missions": .list(["paris"])]
        let g = try await store.create(name: "Quick Paris run", kind: .hitman, settings: settings)
        #expect(contents(g.folder) == ["AP_1.zip", "game.json", "settings.json"])
        #expect(contents(root) == [g.id.uuidString])
        #expect(store.games() == [g])
        #expect(store.lastSettings(for: .hitman) == settings)
        #expect(try JSONDecoder().decode(Settings.self, from: Data(contentsOf: g.folder.appending(path: "settings.json"))) == settings)
    }

    @Test func failedCreateAddsNothing() async throws {
        await helper.setFails(true)
        await #expect(throws: SoloError("Not enough levels")) { try await store.create(name: "x", kind: .hitman, settings: [:]) }
        #expect(store.games().isEmpty)
        #expect(contents(root).isEmpty)
    }

    @Test func damagedSaveIsShownAsUnreadable() async throws {
        let g = try await store.create(name: "hurt", kind: .hitman, settings: [:])
        await helper.setDamaged(true)
        await #expect(throws: DamagedGame()) { _ = try await store.progress(of: g) }
        #expect(store.games().map(\.isReadable) == [false])
        #expect(store.games().first?.name == "hurt")
        await helper.setDamaged(false)
        _ = try await store.progress(of: g)
        #expect(store.games().map(\.isReadable) == [true])
    }

    @Test func stoppedHelperDoesNotMarkGamesDamaged() async throws {
        let g = try await store.create(name: "fine", kind: .hitman, settings: [:])
        await helper.setStopped(true)
        await #expect(throws: SoloError.self) { _ = try await store.progress(of: g) }
        #expect(store.games().map(\.isReadable) == [true])
    }

    @Test func realTruncatedSaveAndZipAreDamaged() async throws {
        let helper = realHelper()
        let real = GameStore(root: root, support: support, helper: helper)
        let g = try await real.create(name: "real", kind: .hitman, settings: helper.describe(.hitman).defaults)
        #expect(try await real.progress(of: g).done == 0)
        let save = g.gameFile.deletingPathExtension().appendingPathExtension("apsave")
        try Data([0x78, 0x9c, 1, 2, 3]).write(to: save)
        await #expect(throws: DamagedGame()) { _ = try await real.progress(of: g) }
        try FileManager.default.removeItem(at: save)
        try Data("not a zip".utf8).write(to: g.gameFile)
        await #expect(throws: DamagedGame()) { _ = try await real.progress(of: g) }
    }

    @Test func awkwardNames() async throws {
        let long = String(repeating: "n", count: 300)
        for name in ["a/b", "🎯", long, "same", "same"] { _ = try await store.create(name: name, kind: .hitman, settings: [:]) }
        let blank = try await store.create(name: "   ", kind: .hitman, settings: [:])
        #expect(blank.name == "My new run")
        #expect(store.games().map(\.name).sorted() == ["a/b", "🎯", long, "same", "same", "My new run"].sorted())
    }

    @Test func mostRecentlyPlayedComesFirst() async throws {
        let a = try await store.create(name: "a", kind: .hitman, settings: [:])
        _ = try await store.create(name: "b", kind: .hitman, settings: [:])
        try store.markPlayed(a)
        #expect(store.games().map(\.name) == ["a", "b"])
    }

    @Test func damagedGameIsListedNotRemoved() async throws {
        let bad = try await store.create(name: "bad", kind: .hitman, settings: [:])
        _ = try await store.create(name: "good", kind: .hitman, settings: [:])
        _ = try await store.create(name: "good too", kind: .hitman, settings: [:])
        try Data("{".utf8).write(to: bad.folder.appending(path: "game.json"))
        #expect(store.games().count == 3)
        #expect(store.games().filter { !$0.isReadable }.map(\.id) == [bad.id])
        #expect(store.games().last?.id == bad.id)
        #expect(contents(bad.folder).contains("AP_1.zip"))
    }

    @Test func gameWithoutItsFileIsUnreadable() async throws {
        let g = try await store.create(name: "half deleted", kind: .hitman, settings: [:])
        try FileManager.default.removeItem(at: g.gameFile)
        #expect(store.games().map(\.isReadable) == [false])
        #expect(store.games().map(\.name) == ["half deleted"])
    }

    @Test func importCopiesOnce() async throws {
        try makeOldRun()
        let g = try #require(try store.importExisting(from: old, serverRunning: false))
        #expect(g.name == "Freelancer-style")
        #expect(g.lastPlayed != nil)
        for f in ["AP_2.zip", "AP_2.apsave"] {
            #expect(FileManager.default.contentsEqual(atPath: old.appending(path: f).path, andPath: g.folder.appending(path: f).path))
        }
        #expect(contents(old) == ["AP_1.apsave", "AP_1.zip", "AP_2.apsave", "AP_2.zip"])
        #expect(store.games() == [g])
        #expect(try store.importExisting(from: old, serverRunning: false) == nil)
        try store.delete(g)
        #expect(try store.importExisting(from: old, serverRunning: false) == nil)
        #expect(store.games().isEmpty)
    }

    @Test func importWaitsForServer() async throws {
        try makeOldRun()
        #expect(try store.importExisting(from: old, serverRunning: true) == nil)
        #expect(store.games().isEmpty)
        #expect(try store.importExisting(from: old, serverRunning: false) != nil)
    }

    @Test func gameWithoutAKindIsHitman() async throws {
        let g = try await store.create(name: "old", kind: .hitman, settings: [:])
        try Data(#"{"name":"old","created":0}"#.utf8).write(to: g.folder.appending(path: "game.json"))
        let read = try #require(store.games().first)
        #expect(read.isReadable)
        #expect(read.kind == .hitman)
        #expect(read.player == "Agent47")
    }

    @Test func kindAndPlayerAreKept() async throws {
        _ = try await store.create(name: "s", kind: .stardew, settings: [:])
        let read = try #require(store.games().first)
        #expect(read.kind == .stardew)
        #expect(read.player == "stardew-1")
        try store.rename(read, to: "renamed")
        #expect(store.games().first?.kind == .stardew)
        #expect(store.games().first?.player == "stardew-1")
    }

    @Test func rememberedSettingsAreKeptPerGame() async throws {
        _ = try await store.create(name: "h", kind: .hitman, settings: ["a": .int(1)])
        _ = try await store.create(name: "t", kind: .terraria, settings: ["a": .int(2)])
        #expect(store.lastSettings(for: .hitman) == ["a": .int(1)])
        #expect(store.lastSettings(for: .terraria) == ["a": .int(2)])
        #expect(store.lastSettings(for: .shapez) == nil)
        #expect(contents(support) == ["last-settings-terraria.json", "last-settings.json"])
    }

    @Test func renameKeepsFolder() async throws {
        let g = try await store.create(name: "before", kind: .hitman, settings: [:])
        try store.rename(g, to: "after")
        #expect(store.games().map(\.name) == ["after"])
        #expect(store.games().first?.folder == g.folder)
    }

    @Test func deleteMovesToTheTrash() async throws {
        let g = try await store.create(name: "x", kind: .hitman, settings: [:])
        try store.delete(g)
        #expect(store.games().isEmpty)
        #expect(contents(base.appending(path: "Trash")) == [g.id.uuidString])
    }

    @Test func damagedLastSettingsAreIgnored() throws {
        store.remember(["a": .int(1)], for: .hitman)
        #expect(store.lastSettings(for: .hitman) == ["a": .int(1)])
        try Data("nope".utf8).write(to: support.appending(path: "last-settings.json"))
        #expect(store.lastSettings(for: .hitman) == nil)
    }
}
