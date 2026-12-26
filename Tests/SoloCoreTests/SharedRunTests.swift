import Foundation
import Testing
@testable import SoloCore

let robinsRoom = RoomInfo(room: "abc", tracker: "t", seed: nil, slot: 2, player: "Robin", mine: false,
                          players: [SharedPlayer(name: "Sam", game: "Minecraft"), SharedPlayer(name: "Robin", game: "Balatro")])

private actor SlowWeb: Helper {
    func describe(_ game: GameKind) async throws -> Description { throw SoloError("no") }
    func validate(_ s: Settings, game: GameKind) async throws -> [Problem] { throw SoloError("no") }
    func generate(_ s: Settings, game: GameKind, into: URL) async throws -> MadeGame { throw SoloError("no") }
    func progress(of gameFile: URL, game: GameKind) async throws -> SoloCore.Progress { throw SoloError("no") }
    func received(in gameFile: URL, game: GameKind) async throws -> Received { throw SoloError("no") }
    func spoiler(in gameFile: URL, game: GameKind) async throws -> SpoilerLog { throw SoloError("no") }
    func shared(run: URL, game: GameKind) async throws -> SharedState { try await Task.sleep(for: .seconds(5)); throw SoloError("archipelago.gg can't be reached.") }
}

@MainActor struct SharedRunTests {
    let base: URL, store: GameStore, helper = FakeHelper()
    init() throws {
        base = try temporaryFolder()
        store = GameStore(root: base.appending(path: "Games"), support: base.appending(path: "S"), helper: helper)
    }

    @Test func aJoinedRunIsListedWithoutAGameFile() throws {
        let g = try store.join(robinsRoom, kind: .balatro)
        #expect(store.games() == [g])
        #expect(g.isReadable && g.isShared && g.room == robinsRoom)
        #expect(g.player == "Robin" && g.name == "With Sam" && g.kind == .balatro)
        #expect(contents(g.folder) == ["game.json", "room.json"])
    }

    @Test func joiningTwiceOpensTheSameRun() throws {
        let g = try store.join(robinsRoom, kind: .balatro)
        #expect(try store.join(robinsRoom, kind: .balatro).id == g.id)
        var sam = robinsRoom; sam.slot = 1; sam.player = "Sam"
        #expect(try store.join(sam, kind: .shapez).id != g.id)
        #expect(store.games().count == 2)
    }

    @Test func aJoinedTerrariaRunHasTheUsualExtraMods() throws {
        let g = try store.join(robinsRoom, kind: .terraria)
        #expect(store.run(for: g).settings == ["mod_recipe_browser": .bool(true), "mod_boss_checklist": .bool(true),
                                               "mod_magic_storage": .bool(true), "mod_ore_excavator": .bool(true)])
    }

    @Test func soloRunsAreReadAsBefore() throws {
        let id = "0B2C9F4E-1D3A-4C5B-8E7F-112233445566", folder = base.appending(path: "Games/\(id)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let info = #"{"name":"Freelancer-style","created":788000000,"kind":"hitman","player":"Agent47","lastPlayed":788100000}"#
        try Data(info.utf8).write(to: folder.appending(path: "game.json"))
        try Data("game".utf8).write(to: folder.appending(path: "AP_1.zip"))
        let g = try #require(store.games().first)
        #expect(!g.isShared && g.isReadable && g.name == "Freelancer-style" && g.player == "Agent47" && g.gameFile.lastPathComponent == "AP_1.zip")
        #expect(try Data(contentsOf: folder.appending(path: "game.json")) == Data(info.utf8))
    }

    /// Without its room, a shared run with a game file must never be played as a solo run.
    @Test func aSharedRunWithADamagedRoomIsUnreadable() throws {
        let g = try store.join(robinsRoom, kind: .balatro)
        try Data("game".utf8).write(to: g.folder.appending(path: "AP_1.zip"))
        try Data("{".utf8).write(to: g.folder.appending(path: "room.json"))
        #expect(store.games().map(\.isReadable) == [false])
    }

    @Test func aSharedRunStartsTheRelayInstead() async throws {
        let services = FakeServices(), sequence = LaunchSequence(services: services, store: store)
        await helper.setDamaged(true)  // the check of the save doesn't concern a shared run
        try await sequence.play(store.join(robinsRoom, kind: .hitman))
        #expect(await services.calls == ["peacock", "relay", "client Robin", "patcher", "game"])
        await services.set { $0.hitmanOpen = false; $0.alive.remove(.server) }
        await sequence.poll()
        await services.set { $0.hitmanOpen = true }
        await sequence.poll()
        #expect(sequence.serverMessage == "The connection to the room stopped. Press Try again.")
    }

    @Test func aDamagedOrMissingSaveCheckIsSkippedForSharedRuns() async throws {
        await helper.setDamaged(true)
        try await store.prepare(store.join(robinsRoom, kind: .balatro))
        let solo = try await store.create(name: "x", kind: .balatro, settings: [:])
        await #expect(throws: DamagedGame()) { try await store.prepare(solo) }
    }

    @Test func aSlowWebsiteDoesNotHoldUpSoloProgress() async throws {
        let store = GameStore(root: base.appending(path: "Games"), support: base.appending(path: "S"), helper: helper, web: SlowWeb())
        let solo = try await store.create(name: "x", kind: .balatro, settings: [:]), shared = try store.join(robinsRoom, kind: .balatro)
        let slow = Task { try await store.shared(of: shared) }
        let began = Date.now
        _ = try await store.progress(of: solo)
        #expect(Date.now.timeIntervalSince(began) < 1)
        slow.cancel()
    }

    @Test func theHelpersAnswerIsUnderstood() throws {
        let answer = """
        {"progress": {"goal_mode": "checks", "done": 1, "needed": 4, "complete": false, "difficulty": "", "detail": "", "checks": 1, "total": 4},
         "players": [{"name": "Robin", "game": "Meadow", "done": 3, "total": 3, "complete": true}],
         "received": {"items": [{"item": "A", "source": "From Robin: B", "kind": "key"}], "kinds": {"A": "key"}}, "old": true, "gone": false, "warning": null}
        """
        let s = try JSONDecoder().decode(SharedState.self, from: Data(answer.utf8))
        #expect(s.progress.done == 1 && s.players[0] == PlayerProgress(name: "Robin", game: "Meadow", done: 3, total: 3, complete: true))
        #expect(s.received.items.count == 1 && s.old && !s.gone && s.warning == nil)
    }

    @Test func aLookedUpRoomSaysWhatCanBePlayed() throws {
        let answer = #"{"room": "abc", "tracker": "t", "players": [{"name": "Robin", "game": "Balatro", "kind": "balatro", "blocked": null}, {"name": "Sam", "game": "Minecraft", "kind": null, "blocked": null}]}"#
        let room = try JSONDecoder().decode(RoomLookup.self, from: Data(answer.utf8))
        #expect(room.players.map(\.kind) == [.balatro, nil])
        #expect(room.info(playing: 0) == RoomInfo(room: "abc", tracker: "t", seed: nil, slot: 1, player: "Robin", mine: false,
                                                  players: [SharedPlayer(name: "Robin", game: "Balatro"), SharedPlayer(name: "Sam", game: "Minecraft")]))
    }

    @Test func waitingChecksAreCounted() throws {
        let g = try store.join(robinsRoom, kind: .balatro), file = g.folder.appending(path: "unsent.json")
        #expect(store.unsent(of: g) == 0)
        try Data(#"{"waiting": [5, 6], "sent": [1], "finished": false}"#.utf8).write(to: file)
        #expect(store.unsent(of: g) == 2)
        try Data("{".utf8).write(to: file)
        #expect(store.unsent(of: g) == 0)
    }

    // MARK: Status

    @Test func relayLinesSetTheStatus() throws {
        let file = base.appending(path: "server.log"), feed = RunFeed()
        func read(_ lines: String...) throws {
            try Data(lines.joined(separator: "\n").utf8).write(to: file)
            feed.read(file, player: "Robin", serverIsRunning: true, shared: true)
        }
        try read(#"{"room": "connecting"}"#, "")
        #expect(feed.room == .connecting && !feed.connected && feed.unsent == 0)
        try read(#"{"room": "connected"}"#, #"{"game": true}"#, #"{"unsent": 2}"#, #"{"item": "Joker", "place": "Ante 1", "from": "Robin", "kind": "key"}"#,
                 #"{"item": "Tarot", "place": "Dig", "from": "Sam", "kind": ""}"#, #"{"item": "Odd", "place": "Starting item", "from": "", "kind": ""}"#, #"{"room": "reco"#)
        #expect(feed.room == .connected && feed.connected && feed.unsent == 2)
        #expect(feed.items == [LogItem(item: "Joker", source: "Ante 1", kind: "key"), LogItem(item: "Tarot", source: "From Sam: Dig"),
                               LogItem(item: "Odd", source: "Starting item")])
        feed.setSaved(Received(items: [LogItem(item: "Joker", source: "Ante 1", kind: "key")], kinds: [:]))
        #expect(feed.items.count == 3)  // the relay lists everything, so nothing is added to it
        for (word, status) in [("wrong room", RoomStatus.wrongRoom), ("gone", .gone), ("password", .password), ("reconnecting", .reconnecting)] {
            try read(#"{"room": "\#(word)"}"#, "")
            #expect(feed.room == status)
        }
        feed.clear()
        #expect(feed.room == nil && feed.unsent == 0)
    }

    @Test func hitmansPlacesReadNaturallyFromOthersToo() {
        #expect(LogItem(item: "x", source: "From Sam: Itempickup - Crowbar").origin(in: .hitman) == "From Sam: Picked up: Crowbar")
    }

    // MARK: The relay itself

    private func relay(_ stage: inout Stage, says lines: [String]) throws -> Game {
        _ = try stage.script("relay.py", """
        import socket, sys, time
        s = socket.create_server(("127.0.0.1", \(stage.port)))
        open("relay events", "w").write(" ".join(sys.argv[1:]))
        for l in \(lines): print(l, flush=True); time.sleep(0.2)
        for line in sys.stdin:
            if line.strip() == "/exit": sys.exit()
        """)
        stage.config.relayCommand = [python, stage.dir.appending(path: "relay.py").path, "--port", "\(stage.port)"]
        return try store.join(robinsRoom, kind: .balatro)
    }

    @Test func theGameWaitsUntilTheRoomIsConnected() async throws {
        var stage = try Stage()
        let g = try relay(&stage, says: [#"{"room": "connecting"}"#, #"{"room": "connected"}"#]), s = MacServices(config: stage.config)
        try await s.startServer(g, popups: false)
        #expect(text(s.log(for: .server)).contains("connected"))
        #expect(text(stage.dir.appending(path: "relay events")) == "--port \(stage.port) --run \(g.folder.path)")
        let pid = try #require(await s.processID(.server))
        let found = await MacServices(config: stage.config).leftovers().filter { $0.pid == pid }
        #expect(found.map(\.part) == [.server])
        try await s.stopPart(.server)
        #expect(await !s.isAlive(.server))
    }

    @Test(arguments: [(#"{"room": "gone"}"#, "This room no longer exists."), (#"{"room": "password"}"#, "Rooms with a password aren't supported yet."),
                      (#"{"trouble": "archipelago.gg can't be reached."}"#, "archipelago.gg can't be reached."),
                      (#"{"room": "wrong room"}"#, "The room at this link doesn't match this run, so nothing was sent to it.")])
    func aRoomThatCantBeReachedStopsTheStart(line: String, message: String) async throws {
        var stage = try Stage()
        let g = try relay(&stage, says: [#"{"room": "connecting"}"#, line]), s = MacServices(config: stage.config)
        await #expect(throws: SoloError(message)) { try await s.startServer(g, popups: false) }
        #expect(await !s.isAlive(.server))
    }

    @Test func theRelayCountsAsALeftoverServer() {
        func part(_ c: String) -> Part? { MacServices.leftoverPart(command: c, port: 38281) }
        #expect(part("/x/Python.app/Contents/MacOS/Python -B /My Apps/Archipelago.app/Contents/Resources/relay.py --port 38281 --run /a b/c") == .server)
        #expect(part("/x/bin/python relay.py --port 38999 --run /a") == nil)
        #expect(part("vim /x/relay.py --port 38281 --run /a") == nil)
        #expect(part("/x/bin/python /x/other_relay.py --port 38281 --run /a") == nil)
    }

    /// Everything but the screens and the game: look a room up, join it, connect, see progress, stop.
    @Test func aRoomIsJoinedAndConnected() async throws {
        let site = Process(), out = Pipe(), input = Pipe()
        site.executableURL = URL(filePath: python)
        site.arguments = ["-W", "ignore", projectRoot.appending(path: "Tests/stand_in_room.py").path]
        site.standardOutput = out; site.standardInput = input; site.standardError = FileHandle.nullDevice
        try site.run()
        defer { try? input.fileHandleForWriting.close() }
        let words = String(decoding: out.fileHandleForReading.availableData, as: UTF8.self).split(whereSeparator: \.isWhitespace).map(String.init)
        try #require(words.count == 2)

        var stage = try Stage()
        let relay = projectRoot.appending(path: "helper/relay.py").path
        stage.config.relayCommand = [python, "-B", relay, "--port", "\(stage.port)", "--site", words[0]]
        let web = HelperClient(python: URL(filePath: python), script: projectRoot.appending(path: "helper/solo_helper.py"), arguments: ["--site", words[0]])
        let store = GameStore(root: stage.dir.appending(path: "Games"), support: stage.dir.appending(path: "S"), helper: helper, web: web)
        let room = try await store.room(at: words[1])
        #expect(room.players.map(\.kind) == [.balatro, nil])
        await #expect(throws: SoloError.self) { try await store.room(at: "https://example.com/room/abc") }
        let g = try store.join(room.info(playing: 0), kind: .balatro), services = MacServices(config: stage.config), feed = RunFeed()
        try await services.startServer(g, popups: false)
        #expect(await eventually {
            feed.read(services.log(for: .server), player: g.player, serverIsRunning: true, shared: true)
            return feed.room == .connected && feed.items.map(\.source) == ["Starting item"]
        })
        #expect(store.games().first?.room?.seed == "12345")
        let s = try await store.shared(of: g)
        #expect(s.progress.done == 0 && s.progress.needed == 5 && s.players.map(\.name) == ["Robin", "Sam"] && s.received.items.map(\.source) == ["Starting item"])
        try await services.stopPart(.server)
        #expect(await !services.isAlive(.server))
    }
}
