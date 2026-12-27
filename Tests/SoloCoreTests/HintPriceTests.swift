import Foundation
import Testing
@testable import SoloCore

@Suite struct HintPriceWordsTests {
    /// The same sums the game server does.
    @Test(arguments: [(10, 207, 20), (5, 207, 10), (2, 207, 4), (20, 207, 41), (10, 370, 37), (2, 20, 1), (0, 207, 0)])
    func checksPerHint(percent: Int, total: Int, cost: Int) { #expect(HintPrice.cost(percent, of: total) == cost) }

    @Test func wordsSayWhatAHintCosts() {
        #expect(HintPrice.label(0, of: 207) == "Free")
        #expect(HintPrice.label(5, of: 207) == "5% \u{00B7} 10 checks")
        #expect(HintPrice.label(2, of: 20) == "2% \u{00B7} 1 check")
        #expect(HintPrice.label(10, of: nil) == "10% of checks (usual)" && HintPrice.label(5, of: nil) == "5% of checks")
    }

    @Test func aPriceSetElsewhereIsOfferedToo() {
        #expect(HintPrice.offered(with: 10) == [0, 2, 5, 10, 20])
        #expect(HintPrice.offered(with: 15) == [0, 2, 5, 10, 15, 20])
    }

    @Test func theServersPriceIsRead() {
        let s = HintLog("{\"hints\": {\"points\":3,\"cost\":1,\"each\":1,\"percent\":5,\"total\":20,\"have\":{},\"list\":[]}}\n").state
        #expect(s?.percent == 5 && s?.total == 20)
    }
}

@MainActor struct HintPriceTests {
    let base: URL, store: GameStore
    init() throws {
        base = try temporaryFolder()
        store = GameStore(root: base.appending(path: "Games"), support: base.appending(path: "S"), helper: FakeHelper())
    }
    private func form(_ price: Int = 10) async throws -> SettingsForm {
        let f = SettingsForm(game: .shapez, description: try await FakeHelper().describe(.shapez), last: nil, helper: FakeHelper(), hintPrice: price)
        while f.isChecking { try await Task.sleep(for: .milliseconds(20)) }
        return f
    }

    @Test func aNewRunKeepsItsPriceAndTheNextOneStartsWithIt() async throws {
        #expect(store.lastHintPrice == 10)
        let f = try await form()
        f.hintPrice = 5
        let g = try #require(await f.create(in: store))
        #expect(g.hintPrice == 5 && store.games().first?.hintPrice == 5 && store.lastHintPrice == 5)
        let next = try await form(store.lastHintPrice)
        #expect(next.hintPrice == 5)
        next.reset()
        #expect(next.hintPrice == 10)
    }

    @Test func aRunFromBeforeCanGetOne() async throws {
        let g = try await store.create(name: "Old", kind: .hitman, settings: [:])
        #expect(g.hintPrice == nil)
        try store.setHintPrice(g, to: 2)
        try store.rename(g, to: "Newer")
        let now = try #require(store.games().first)
        #expect(now.hintPrice == 2 && now.name == "Newer")
        #expect(store.lastHintPrice == 10)  // only new runs decide that
    }

    @Test func aRoomsPriceStaysAsItIs() async throws {
        let g = try store.join(robinsRoom, kind: .balatro)
        #expect(throws: SoloError.self) { try store.setHintPrice(g, to: 0) }
        #expect(store.games().first?.hintPrice == nil)
    }

    @Test func theFriendsGameGetsThePrice() async throws {
        let f = try await form()
        f.hintPrice = 20
        #expect(f.player.hintPrice == 20)
        // Runs made before keep working.
        #expect(try JSONDecoder().decode(OwnPlayer.self, from: Data(#"{"name":"Robin","sharedDeaths":false}"#.utf8)).hintPrice == nil)
    }

    @Test func aPriceChangedWhilePlayingLastsWhenTheServerStartsAgain() async throws {
        let services = FakeServices(), sequence = LaunchSequence(services: services, store: store)
        let g = try await store.create(name: "x", kind: .hitman, settings: [:], hintPrice: 10)
        await sequence.play(g)
        await sequence.setHintPrice(5)
        #expect(await services.prices == [5] && sequence.game?.hintPrice == 5)
        await services.set { $0.alive.remove(.server) }
        await sequence.poll()
        await sequence.retry(.server)
        #expect(await services.started.map(\.hintPrice) == [10, 5])
    }
}

@Suite struct HintPriceServiceTests {
    private func run(_ s: Stage, price: Int?) -> Game {
        Game(id: UUID(), kind: .hitman, player: "Agent47", name: "x", created: .now, lastPlayed: nil, folder: s.dir,
             gameFile: s.dir.appending(path: "AP_1.zip"), isReadable: true, hintPrice: price)
    }

    @Test func theServerIsToldThePrice() async throws {
        var stage = try Stage()
        stage.config.serverCommand = try stage.server()
        let s = MacServices(config: stage.config)
        try await s.startServer(run(stage, price: 5), popups: false)
        await s.setHintPrice(0)
        try await s.stopPart(.server)
        #expect(stage.events.hasSuffix("AP_1.zip\n/option hint_cost 5\n/option hint_cost 0\n/exit\n"))
    }

    @Test func aRunWithoutAPriceIsLeftAlone() async throws {
        var stage = try Stage()
        stage.config.serverCommand = try stage.server()
        let s = MacServices(config: stage.config)
        await s.setHintPrice(5)  // nothing runs yet
        try await s.startServer(run(stage, price: nil), popups: false)
        try await s.stopPart(.server)
        #expect(!stage.events.contains("/option"))
    }
}
