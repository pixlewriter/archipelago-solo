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

    /// Until it is installed, the app must never touch the real runs.
    @Test func onlyTheInstalledAppUsesTheRealRuns() {
        let home = URL(filePath: "/Users/x"), folder = "/Users/x/HITMAN-Archipelago"
        let real = AppStorage.of(app: URL(filePath: "\(folder)/Archipelago.app"), home: home)
        #expect(real.runs.path == "\(folder)/Archipelago Games")
        #expect(real.support.path == "/Users/x/Library/Application Support/Archipelago")
        #expect(real.isReal)
        for app in ["\(folder)/Solo App/build/Archipelago.app", "\(folder)/Old launcher backup/Archipelago.app", "/tmp/Archipelago.app"] {
            let test = AppStorage.of(app: URL(filePath: app), home: home)
            #expect(test.runs.path == "\(folder)/Solo App/build/test-runs/Archipelago Games")
            #expect(test.support.path == "\(folder)/Solo App/build/test-runs/Support")
            #expect(!test.isReal)
        }
    }
}
