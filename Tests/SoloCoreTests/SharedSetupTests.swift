import Foundation
import Testing
@testable import SoloApp
@testable import SoloCore

/// Answers like the helper does, and can lose the website.
private actor RoomHelper: Helper {
    var calls: [String] = []
    var isDown = false
    func setDown(_ v: Bool) { isDown = v }
    var isSlow = false
    func setSlow(_ v: Bool) { isSlow = v }
    let usual = FakeHelper()
    func describe(_ g: GameKind) async throws -> Description {
        var d = try await usual.describe(g)
        d.sharedDeaths = g != .hitman
        return d
    }
    func validate(_ s: Settings, game: GameKind) async throws -> [Problem] { [] }
    func generate(_ s: Settings, game: GameKind, into: URL) async throws -> MadeGame { calls.append("solo"); return try await usual.generate(s, game: game, into: into) }
    func progress(of f: URL, game: GameKind) async throws -> SoloCore.Progress { try await usual.progress(of: f, game: game) }
    func received(in f: URL, game: GameKind) async throws -> Received { try await usual.received(in: f, game: game) }
    func spoiler(in f: URL, game: GameKind) async throws -> SpoilerLog { try await usual.spoiler(in: f, game: game) }
    func players(in file: URL) async throws -> [RoomLookup.Player] {
        let name = try String(contentsOf: file, encoding: .utf8)
        if name == "bad" { throw SoloError("This isn't an Archipelago settings file.") }
        return [.init(name: name, game: "Balatro", kind: .balatro)]
    }
    func generateShared(_ s: Settings, game: GameKind, player: OwnPlayer, friends: [URL], into: URL) async throws -> MadeSharedGame {
        calls.append("shared \(player.name) deaths \(player.sharedDeaths)")
        let made = try await usual.generate(s, game: game, into: into)
        let others = try friends.map { SharedPlayer(name: try String(contentsOf: $0, encoding: .utf8), game: "Balatro") }
        return MadeSharedGame(file: made.file, seed: made.file.deletingPathExtension().lastPathComponent, slot: 1, players: [SharedPlayer(name: player.name, game: "shapez")] + others)
    }
    func makeRoom(run: URL, session: URL) async throws -> MadeRoom {
        calls.append("upload")
        if isDown { throw SoloError("The room couldn't be made.") }
        return MadeRoom(room: "r\(calls.count)", tracker: "t")
    }
    func room(at link: String) async throws -> RoomLookup {
        RoomLookup(room: "found", tracker: "t", players: [.init(name: "Sam", game: "Balatro", kind: .balatro), .init(name: "Alex", game: "Minecraft", kind: nil),
                                                          .init(name: "Kim", game: "Terraria", kind: .terraria, blocked: "This run uses Calamity, which this app doesn't set up.")])
    }
    func shared(run: URL, game: GameKind) async throws -> SharedState {
        if isSlow { try await Task.sleep(for: .seconds(6)) }
        return SharedState(progress: .init(goalMode: "checks", done: 1, needed: 9, complete: false, detail: "", checks: 1, total: 9), players: [], received: Received(items: [], kinds: [:]),
                    warning: "Your add-on isn't the same version.")
    }
    func useRoom(at link: String, run: URL) async throws -> MadeRoom {
        if link.contains("other") { throw SoloError("That room is for a different game.") }
        return MadeRoom(room: "byhand", tracker: "t2")
    }
}

@MainActor struct SharedSetupTests {
    let base: URL, store: GameStore
    private let helper = RoomHelper()
    init() throws {
        base = try temporaryFolder()
        store = GameStore(root: base.appending(path: "Games"), support: base.appending(path: "S"), helper: helper)
    }

    private func form(_ k: GameKind = .shapez) async throws -> SettingsForm {
        let f = SettingsForm(game: k, description: try await helper.describe(k), last: nil, helper: helper, playerName: store.playerName)
        while f.isChecking { try await Task.sleep(for: .milliseconds(20)) }
        return f
    }
    private func friend(_ name: String) throws -> URL {
        let f = base.appending(path: "\(UUID().uuidString).yaml")
        try Data(name.utf8).write(to: f)
        return f
    }
    private func ready(_ friends: String...) async throws -> SettingsForm {
        let f = try await form()
        f.setup.withFriends = true; f.setup.name = "Robin"
        for x in friends { await f.setup.add(try friend(x)) }
        return f
    }

    @Test func justMeCreatesASoloRun() async throws {
        let f = try await form()
        #expect(f.sections.last == .players && !f.setup.withFriends && f.canPlay)
        f.setup.name = "way too long for a name"  // doesn't matter alone
        #expect(f.canPlay)
        let g = try #require(await f.create(in: store))
        #expect(!g.isShared && contents(g.folder) == ["AP_1.zip", "game.json", "settings.json"])
        #expect(await helper.calls == ["solo"])
    }

    @Test func createRoomNeedsTwoPlayers() async throws {
        let f = try await ready()
        #expect(!f.canPlay && f.problems(in: .players).map(\.message) == ["Add at least one friend's settings file."])
        await f.setup.add(try friend("Sam"))
        #expect(f.canPlay)
        f.setup.remove(f.setup.friends[0])
        #expect(!f.canPlay)
    }

    @Test func namesAreChecked() async throws {
        let f = try await ready("Sam")
        for (name, problem) in [(" ", "Type your player name."), ("Robin{1}", "Names can't have { } or % in them."), ("A%", "Names can't have { } or % in them."),
                                (String(repeating: "a", count: 17), "Names can have up to 16 characters."), ("sAM", "Two players are called Sam.")] {
            f.setup.name = name
            #expect(f.setup.problem == problem)
        }
        f.setup.name = " Robin "
        #expect(f.setup.problem == nil)
        await f.setup.add(try friend("SAM"))
        #expect(f.setup.friends.count == 1 && f.setup.refusal == "Someone called SAM is already in this game.")
        await f.setup.add(try friend("bad"))
        #expect(f.setup.friends.count == 1 && f.setup.refusal == "This isn't an Archipelago settings file.")
        await f.setup.add(try friend("Alex"))
        #expect(f.setup.friends.count == 2 && f.setup.refusal == nil)
    }

    @Test func theNameIsRememberedAndStartsEmpty() async throws {
        #expect(try await form().setup.name == "")
        _ = await (try await ready("Sam")).create(in: store)
        #expect(try await form().setup.name == "Robin")
    }

    @Test func aGameThatCannotShareDeathsNeverDoes() async throws {
        let f = try await form(.hitman)
        f.setup.sharedDeaths = true
        #expect(!f.setup.canShareDeaths && !f.setup.player.sharedDeaths)
    }

    @Test func aRoomIsMade() async throws {
        let f = try await ready("Sam"); f.setup.sharedDeaths = true
        let g = try #require(await f.create(in: store))
        #expect(await helper.calls == ["shared Robin deaths true"])  // nothing is uploaded yet
        #expect(g.isShared && g.needsRoom && g.isReadable && g.player == "Robin")
        await #expect(throws: SoloError.self) { try await store.prepare(g) }
        let made = try await store.finishMaking(g)
        #expect(made.room == RoomInfo(room: "r2", tracker: "t", seed: "AP_1", slot: 1, player: "Robin", mine: true,
                                      players: [SharedPlayer(name: "Robin", game: "shapez"), SharedPlayer(name: "Sam", game: "Balatro")]))
        #expect(!made.needsRoom && made.id == g.id)
        try await store.prepare(made)
    }

    @Test func aFailedUploadKeepsTheRun() async throws {
        let g = try #require(await (try await ready("Sam")).create(in: store))
        await helper.setDown(true)
        await #expect(throws: SoloError.self) { try await store.finishMaking(g) }
        #expect(store.games().map(\.needsRoom) == [true])
        await #expect(throws: SoloError.self) { try await store.useRoom("https://archipelago.gg/room/other", for: g) }
        #expect(store.games().map(\.needsRoom) == [true])
        let made = try await store.useRoom("https://archipelago.gg/room/byhand", for: g)
        #expect(made.room?.room == "byhand" && made.room?.seed == "AP_1" && !made.needsRoom)
        #expect(!store.canManage(made))  // that room belongs to the browser it was made in
    }

    @Test func startOverMakesANewRun() async throws {
        let f = try await ready("Sam")
        let g = try await store.finishMaking(try #require(await f.create(in: store)))
        try FileManager.default.createDirectory(at: g.folder.appending(path: "Saves"), withIntermediateDirectories: true)
        let before = contents(g.folder), room = try Data(contentsOf: g.folder.appending(path: "room.json"))
        #expect(store.canStartOver(g))
        let new = try await store.startOver(g)
        #expect(new.id != g.id && new.needsRoom && new.room?.seed == "AP_2" && new.name == g.name && new.room?.players == g.room?.players)
        #expect(!contents(new.folder).contains("Saves"))
        #expect(try contents(g.folder) == before && Data(contentsOf: g.folder.appending(path: "room.json")) == room)
        #expect(try !store.canStartOver(store.join(robinsRoom, kind: .balatro)))
    }

    // MARK: What the buttons do

    private func app() -> (AppModel, FakeServices) {
        let services = FakeServices()
        return (AppModel(helper: helper, services: services, store: store, old: nil), services)
    }

    private func filledForm(_ m: AppModel) async throws {
        await m.openNewGame(.shapez)
        let f = try #require(m.form)
        f.setup.withFriends = true; f.setup.name = "Robin"
        await f.setup.add(try friend("Sam"))
        while f.isChecking { try await Task.sleep(for: .milliseconds(20)) }
    }

    @Test func createRoomShowsTheLinkAndStartsNothing() async throws {
        let (m, services) = app()
        try await filledForm(m)
        await m.createAndPlay()
        #expect(m.screen == .room && m.roomGame?.room?.link == "https://archipelago.gg/room/r2" && m.roomProblem == nil && !m.isMakingRoom)
        #expect(await services.calls.isEmpty)
        #expect(m.games.map(\.needsRoom) == [false])
    }

    @Test func anUnmadeRoomIsFinishedInsteadOfPlayed() async throws {
        let (m, services) = app()
        await helper.setDown(true)
        try await filledForm(m)
        await m.createAndPlay()
        #expect(m.screen == .room && m.roomProblem == "The room couldn't be made." && m.roomGame?.needsRoom == true)
        m.screen = .start
        let g = try #require(m.games.first)
        await m.play(g)
        #expect(m.screen == .room && !m.isPlaying)
        #expect(await services.calls.isEmpty)
        await m.useRoom("https://archipelago.gg/room/other", for: g)
        #expect(m.message == "That room is for a different game." && m.roomGame?.needsRoom == true)
        await helper.setDown(false)
        await m.makeRoom(g)
        #expect(m.roomGame?.needsRoom == false && m.roomProblem == nil)
    }

    @Test func joiningAsksBeforeAnotherVersionIsPlayed() async throws {
        let (m, services) = app()
        m.openJoin()
        await m.lookUp("https://archipelago.gg/room/found")
        let players = try #require(m.found?.players)
        #expect(players.map(m.obstacle) == [nil, "Not in this app", "This run uses Calamity, which this app doesn't set up."])
        await m.join(0)
        let g = try #require(m.games.first)
        #expect(m.screen == .start && g.room?.players.count == 3)
        for _ in 0..<100 where m.shared[g.id] == nil { try await Task.sleep(for: .milliseconds(20)) }
        await m.play(g)
        #expect(m.warning?.text == "Your add-on isn't the same version." && !m.isPlaying)
        #expect(await services.calls.isEmpty)
    }

    @Test func aSlowWebsiteDoesntHoldUpThePlayingScreen() async throws {
        let (m, _) = app()
        await helper.setSlow(true)
        await m.lookUp("https://archipelago.gg/room/found")
        await m.join(0)
        await m.play(try #require(m.games.first))
        #expect(m.isPlaying)
        let began = ContinuousClock.now
        await m.updateFeed()
        await m.updatePlayingProgress()
        #expect(ContinuousClock.now - began < .seconds(3))
        await m.updateFeed()
    }

    /// The real helper and generator, and a stand-in website.
    @Test func aRealRoomIsMadeAndConnected() async throws {
        let site = try StandInSite()
        defer { site.stop() }
        let real = realHelper(), web = HelperClient(python: URL(filePath: python), script: projectRoot.appending(path: "helper/solo_helper.py"), arguments: ["--site", site.url])
        let store = GameStore(root: base.appending(path: "Real"), support: base.appending(path: "RS"), helper: real, web: web)
        let sam = base.appending(path: "Sam.yaml")
        try await real.export(real.describe(.shapez).defaults, game: .shapez, player: OwnPlayer(name: "Sam", sharedDeaths: false), to: sam)
        let f = SettingsForm(game: .terraria, description: try await real.describe(.terraria), last: nil, helper: real, playerName: "Robin")
        #expect(f.setup.canShareDeaths)
        f.setup.withFriends = true
        await f.setup.add(sam)
        #expect(f.setup.friends.flatMap(\.players).map(\.kind) == [.shapez])
        while f.isChecking { try await Task.sleep(for: .milliseconds(20)) }
        let g = try await store.finishMaking(try #require(await f.create(in: store)))
        let log = try await real.spoiler(in: g.gameFile, game: .terraria, slot: g.room!.slot)
        #expect(log.places.contains { $0.item.hasSuffix(" (for Sam)") })
        #expect(store.canManage(g))

        var stage = try Stage()
        stage.config.relayCommand = [python, "-B", projectRoot.appending(path: "helper/relay.py").path, "--port", "\(stage.port)", "--site", site.url]
        let services = MacServices(config: stage.config)
        try await services.startServer(g, popups: false)
        #expect(RelayLog(try String(contentsOf: services.log(for: .server), encoding: .utf8), player: "Robin").room == .connected)
        #expect(try await store.shared(of: g).players.map(\.name).sorted() == ["Robin", "Sam"])
        try await services.stopPart(.server)
    }
}
