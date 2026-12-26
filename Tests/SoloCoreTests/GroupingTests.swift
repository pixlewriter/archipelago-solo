import Foundation
import Testing
@testable import SoloCore

@MainActor struct GroupingTests {
    func game(_ kind: GameKind, _ name: String, played: Double?, created: Double = 0, readable: Bool = true) -> Game {
        let folder = URL(filePath: "/x")
        return Game(id: UUID(), kind: kind, player: "p", name: name, created: Date(timeIntervalSince1970: created),
                    lastPlayed: played.map(Date.init(timeIntervalSince1970:)), folder: folder, gameFile: folder, isReadable: readable)
    }

    @Test func groupsFollowTheLatestPlay() {
        let all = [game(.hitman, "h1", played: 50), game(.balatro, "b1", played: 10), game(.balatro, "b2", played: 90),
                   game(.stardew, "s new", played: nil, created: 70)]
        let groups = GameStore.grouped(all)
        #expect(groups.map(\.kind) == [.balatro, .stardew, .hitman])
        #expect(groups.map { $0.games.map(\.name) } == [["b2", "b1"], ["s new"], ["h1"]])
    }

    @Test func unreadableRunsComeLast() {
        let all = [game(.hitman, "bad", played: 99, readable: false), game(.hitman, "good", played: 1), game(.shapez, "z", played: 5)]
        let groups = GameStore.grouped(all)
        #expect(groups.map(\.kind) == [.shapez, .hitman])
        #expect(groups.last?.games.map(\.name) == ["good", "bad"])
        #expect(GameStore.grouped([]).isEmpty)
    }

    /// A copy that was only built must never touch the real runs.
    @Test func aDownloadedAppUsesRealRunsWhereverItIs() {
        let home = URL(filePath: "/Users/someone")
        let folder = "/Users/someone/HITMAN-Archipelago"
        for app in ["\(folder)/Archipelago.app", "/Applications/Archipelago.app", "/Users/someone/Downloads/Archipelago.app",
                    "/private/var/folders/ab/T/AppTranslocation/1234/d/Archipelago.app"] {
            let real = AppStorage.of(app: URL(filePath: app), home: home)
            #expect(real.isReal)
            #expect(real.runs.path == "\(folder)/Archipelago Games")
            #expect(real.support.path == "/Users/someone/Library/Application Support/Archipelago")
        }
        // A copy that was just built, or one started without being an app at all.
        for app in ["\(folder)/Solo App/build/Archipelago.app", "/Users/someone/archipelago-solo/build/Archipelago.app",
                    "/Users/someone/archipelago-solo/.build/out/Products/Debug"] {
            let test = AppStorage.of(app: URL(filePath: app), home: home)
            #expect(!test.isReal)
            #expect(test.runs.path == "\(folder)/Solo App/build/test-runs/Archipelago Games")
            #expect(test.support.path == "\(folder)/Solo App/build/test-runs/Support")
        }
    }
}
