import Foundation
import Testing
@testable import SoloCore

@MainActor struct RunFeedTests {
    private let joined = "Notice (all): B-1 (Team #1) playing Balatro has joined. Client(0.6.1), ['AP'].\n"
    private let left = "Notice (all): B-1 (Team #1) has left the game. Client(0.6.1), ['AP'].\n"

    @Test func connectionFollowsTheGameOnly() {
        #expect(!ServerLog("connection open\n", player: "B-1").connected)
        #expect(ServerLog(joined, player: "B-1").connected)
        #expect(!ServerLog(joined + left, player: "B-1").connected)
        #expect(ServerLog(joined + joined + left, player: "B-1").connected)  // reconnected before the old link closed
        let viewer = joined.replacingOccurrences(of: "playing", with: "viewing")
        #expect(!ServerLog(viewer, player: "B-1").connected)
        #expect(ServerLog(joined + viewer + "Notice (all): B-1 (Team #1) has stopped viewing the game. Client(0.6.1), [].\n", player: "B-1").connected)
    }

    @Test func itemsAreReadWithTheirSource() {
        let log = ServerLog("(Team #1) B-1 sent Gift (to share) to B-1 (Shop (Ante 1) #2)\n(Team #1) B-1 sent Half", player: "B-1")
        #expect(log.items == [LogItem(item: "Gift (to share)", source: "Shop (Ante 1) #2")])
    }

    @Test func newItemsJoinTheSavedOnesOnce() async throws {
        let dir = try temporaryFolder(), file = dir.appending(path: "server.log")
        defer { try? FileManager.default.removeItem(at: dir) }
        let feed = RunFeed()
        feed.setSaved(Received(items: [LogItem(item: "Joker", source: "Ante 1")], kinds: ["Tarot": "useful"]))
        try Data((joined + "(Team #1) B-1 sent Joker to B-1 (Ante 1)\n(Team #1) B-1 sent Tarot to B-1 (Ante 2)\n").utf8).write(to: file)
        feed.read(file, player: "B-1", serverIsRunning: true)
        #expect(feed.connected)
        #expect(feed.items.map(\.item) == ["Joker", "Tarot"])
        #expect(feed.items.last?.kind == "useful")
        feed.read(file, player: "B-1", serverIsRunning: false)
        #expect(!feed.connected)
        feed.clear()
        #expect(feed.items.isEmpty)
    }

    @Test func hitmanNamesReadNaturally() {
        #expect(LogItem(item: "Level - Paris", source: "Itempickup - Crowbar").title(in: .hitman) == "New mission: Paris")
        #expect(LogItem(item: "Melee - Claw Hammer", source: "").title(in: .hitman) == "Claw Hammer")
        #expect(LogItem(item: "Level - Paris", source: "Itempickup - Crowbar").origin(in: .hitman) == "Picked up: Crowbar")
        #expect(LogItem(item: "Level - Paris", source: "Disguise - Chef").origin(in: .hitman) == "Wore disguise: Chef")
        #expect(LogItem(item: "Level - Paris", source: "x").title(in: .shapez) == "Level - Paris")
    }
}
