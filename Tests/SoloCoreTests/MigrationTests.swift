import Foundation
import Testing
@testable import SoloCore

@MainActor struct MigrationTests {
    let base: URL
    var oldGames: URL { base.appending(path: "Games") }
    var oldSupport: URL { base.appending(path: "Old support") }
    var newGames: URL { base.appending(path: "Archipelago Games") }
    var newSupport: URL { base.appending(path: "New support") }

    init() async throws {
        base = try temporaryFolder()
        let old = GameStore(root: oldGames, support: oldSupport, helper: FakeHelper())
        for name in ["First", "Ünï 2"] {
            let g = try await old.create(name: name, kind: .hitman, settings: ["goal": .string(name)])
            try old.markPlayed(g)
            try Data("save \(name)".utf8).write(to: g.gameFile.deletingPathExtension().appendingPathExtension("apsave"))
        }
        try Data().write(to: oldSupport.appending(path: "imported"))
        try FileManager.default.createDirectory(at: oldGames.appending(path: ".creating-half"), withIntermediateDirectories: true)
    }

    private func newStore() -> GameStore { GameStore(root: newGames, support: newSupport, helper: FakeHelper()) }
    private func migrate(_ s: GameStore, running: Bool = false) throws -> Int {
        try s.migrate(from: oldGames, oldSupport: oldSupport, somethingRunning: running)
    }
    /// Every file with its contents.
    private func everything(_ folder: URL) -> [String: Data] {
        let all = FileManager.default.enumerator(atPath: folder.path)?.allObjects as? [String] ?? []
        return Dictionary(uniqueKeysWithValues: all.map { ($0, (try? Data(contentsOf: folder.appending(path: $0))) ?? Data()) })
    }

    @Test func migrationCopiesEveryRunOnce() throws {
        let before = everything(oldGames), old = GameStore(root: oldGames, support: oldSupport, helper: FakeHelper()).games()
        let store = newStore()
        #expect(try migrate(store) == 2)
        let new = store.games()
        #expect(new.map(\.id) == old.map(\.id))
        #expect(new.map(\.name) == old.map(\.name))
        #expect(new.map(\.created) == old.map(\.created))
        #expect(new.map(\.lastPlayed) == old.map(\.lastPlayed))
        #expect(everything(newGames) == before.filter { !$0.key.hasPrefix(".creating") })
        #expect(everything(oldGames) == before)
        // A run deleted later must not come back.
        try FileManager.default.removeItem(at: new[0].folder)
        #expect(try migrate(newStore()) == 0)
        #expect(newStore().games().count == 1)
    }

    @Test func migrationWaitsWhileSomethingRuns() throws {
        let store = newStore()
        #expect(store.canMigrate(from: oldGames))
        #expect(try migrate(store, running: true) == 0)
        #expect(store.games().isEmpty)
        #expect(store.canMigrate(from: oldGames))
        #expect(try migrate(store) == 2)
        #expect(!store.canMigrate(from: oldGames))
    }

    @Test func interruptedMigrationTriesAgain() throws {
        let store = newStore(), first = store.root.appending(path: contents(oldGames).last!)
        // The first try copied one run, then stopped in the middle of the next.
        try FileManager.default.copyItem(at: oldGames.appending(path: first.lastPathComponent), to: first)
        try Data("played since".utf8).write(to: first.appending(path: "note"))
        try FileManager.default.createDirectory(at: newGames.appending(path: ".creating-half"), withIntermediateDirectories: true)
        #expect(try migrate(store) == 1)
        #expect(store.games().count == 2)
        #expect(contents(first).contains("note"))
    }

    @Test func aRunThatCantBeCopiedKeepsTheMoveOpen() throws {
        let store = newStore(), id = contents(oldGames).last!
        let locked = oldGames.appending(path: "\(id)/game.json")
        try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: locked.path)
        #expect(throws: (any Error).self) { try migrate(store) }
        #expect(store.canMigrate(from: oldGames))
        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: locked.path)
        _ = try migrate(store)
        #expect(store.games().count == 2)
    }

    @Test func migratedMarkerStopsTheSoloRunImport() throws {
        let solo = base.appending(path: "Solo Run")
        try FileManager.default.createDirectory(at: solo, withIntermediateDirectories: true)
        try Data("x".utf8).write(to: solo.appending(path: "AP_9.zip"))
        let store = newStore()
        #expect(store.canImport(from: solo))
        _ = try migrate(store)
        #expect(!store.canImport(from: solo))
    }

    @Test func rememberedHitmanSettingsCarryOver() throws {
        let store = newStore()
        _ = try migrate(store)
        #expect(store.lastSettings(for: .hitman) == ["goal": .string("Ünï 2")])
    }

    @Test func nothingToMoveIsFine() throws {
        let store = newStore(), none = base.appending(path: "none")
        #expect(!store.canMigrate(from: none))
        #expect(try store.migrate(from: none, oldSupport: none, somethingRunning: false) == 0)
    }

    @Test func testStorageNeverMigrates() {
        let home = URL(filePath: "/Users/x"), folder = home.appending(path: "HITMAN-Archipelago")
        let real = AppStorage.of(app: folder.appending(path: "Archipelago.app"), home: home)
        #expect(real.old?.games.path == "/Users/x/HITMAN-Archipelago/Games")
        #expect(real.old?.support.path == "/Users/x/Library/Application Support/HITMAN solo archipelago")
        #expect(real.old?.launcherRun.path == "/Users/x/HITMAN-Archipelago/Solo Run/Game")
        #expect(AppStorage.of(app: folder.appending(path: "Solo App/build/Archipelago.app"), home: home).old == nil)
    }
}
