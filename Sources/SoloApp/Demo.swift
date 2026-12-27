import AppKit
import SoloCore
import SwiftUI

/// SOLO_DEMO=1 shows sample games and starts nothing real.
/// SOLO_PICTURES=<folder> also saves a picture of every screen, then quits.
@MainActor enum Demo {
    static let isOn = ProcessInfo.processInfo.environment["SOLO_DEMO"] != nil

    private actor SampleHelper: Helper {
        let real: HelperClient
        init(_ real: HelperClient) { self.real = real }
        func describe(_ g: GameKind) async throws -> Description { try await real.describe(g) }
        func players(in file: URL) async throws -> [RoomLookup.Player] {
            file.lastPathComponent == "a" ? [.init(name: "Sam", game: "Stardew Valley", kind: .stardew)] : [.init(name: "Alex", game: "Minecraft", kind: nil)]
        }
        func validate(_ s: SoloCore.Settings, game: GameKind) async throws -> [Problem] { try await real.validate(s, game: game) }
        func generate(_ s: SoloCore.Settings, game: GameKind, into: URL) async throws -> MadeGame {
            let f = into.appending(path: "AP_1.zip")
            try Data().write(to: f)
            return MadeGame(file: f, player: game == .hitman ? "Agent47" : "S-Ab12Cd34")
        }
        func received(in f: URL, game: GameKind) async throws -> Received {
            guard game != .hitman else {
                return Received(items: [LogItem(item: "Level - Mendoza", source: "Starting item", kind: "key"),
                                        LogItem(item: "Melee - Claw Hammer", source: "Itempickup - Crowbar"),
                                        LogItem(item: "Level - Paris", source: "Disguise - Chef (Mendoza)", kind: "key")], kinds: [:])
            }
            return Received(items: (1...14).map { LogItem(item: $0 % 5 == 0 ? "Progressive Pickaxe" : "Resource Pack: \($0 * 10) Wood", source: "Quest \($0): a check with rather a long name",
                                                          kind: ["", "key", "useful", "trap"][$0 % 4]) }, kinds: [:])
        }
        func spoiler(in f: URL, game: GameKind) async throws -> SpoilerLog {
            let real = ProcessInfo.processInfo.environment["SOLO_SPOILERS"].map { URL(filePath: $0).appending(path: "\(game.rawValue).zip") }
            guard let real else { return SpoilerLog(starting: [], places: [], steps: [], settings: [], more: []) }
            return try await self.real.spoiler(in: real, game: game)
        }
        func room(at link: String) async throws -> RoomLookup {
            RoomLookup(room: "aB3dE5", tracker: "t", players: [
                .init(name: "Robin", game: "Balatro", kind: .balatro), .init(name: "Sam", game: "Stardew Valley", kind: .stardew),
                .init(name: "Alex", game: "Minecraft", kind: nil),
                .init(name: "Kim", game: "Terraria", kind: .terraria, blocked: "This run uses Calamity, which this app doesn't set up.")])
        }
        func shared(run: URL, game: GameKind) async throws -> SharedState {
            SharedState(progress: .init(goalMode: "checks", done: 12, needed: 90, complete: false, detail: "", checks: 12, total: 90),
                        players: [.init(name: "Robin", game: "Balatro", done: 12, total: 90, complete: false), .init(name: "Sam", game: "Stardew Valley", done: 240, total: 240, complete: true),
                                  .init(name: "Alex", game: "Minecraft", done: 31, total: 105, complete: false)],
                        received: Received(items: [LogItem(item: "Red Deck", source: "Starting item", kind: "key"), LogItem(item: "Joker", source: "Ante 1", kind: "useful"),
                                                   LogItem(item: "Overstock", source: "From Sam: Quest: Getting Started", kind: "key"), LogItem(item: "Lost Money", source: "From Alex: Stone Age", kind: "trap")], kinds: [:]),
                        gone: run.path.contains("gone"))
        }
        func hintItems(in gameFile: URL?, game: GameKind, slot: Int) async throws -> HintList {
            let names: [(String, String)] = game == .hitman
                ? [("Level - Dubai", "Missions"), ("Level - Mumbai", "Missions"), ("Level - Paris", "Missions"), ("Pistol - Silenced Pistol", "Gear"), ("Poison - Emetic Grenade", "Gear"),
                   ("Tool - Lockpick", "Gear"), ("Explosive - An Explosive With A Name That Goes On For Much Longer Than Usual", "Gear"),
                   ("Suit - Tactical Turtleneck", "Outfits"), ("Starting Location - Paris - Attic", "Places"), ("Contract Piece", "Other")]
                : [("Baron", "Jokers"), ("Blueprint", "Jokers"), ("Mime", "Jokers"), ("Ghost Deck", "Decks"), ("Red Stake", "Stakes"), ("The Sun", "Cards"), ("Mega Arcana Pack", "Packs")]
            return HintList(items: names.enumerated().map { HintItem(id: $0, name: $1.0, group: $1.1, count: game == .hitman ? 1 : nil) }, known: game == .hitman)
        }
        func guide(to game: GameKind, run: URL?, slot: Int) async throws -> ItemGuide {
            let g = try await real.guide(to: game, run: nil, slot: 1)
            // The sample runs have no files to read, so they get the numbers a usual run has.
            return run == nil ? g : ItemGuide(items: g.items.map { GuideItem(id: $0.id, name: $0.name, group: $0.group, text: $0.text, steps: $0.steps, total: max(1, $0.steps.count)) })
        }
        func progress(of f: URL, game: GameKind) async throws -> SoloCore.Progress {
            let info = try String(contentsOf: f.deletingLastPathComponent().appending(path: "game.json"), encoding: .utf8)
            if game != .hitman { return .init(goalMode: "checks", done: 61, needed: 240, complete: info.contains("Quick one"), detail: "", checks: 61, total: 240) }
            if info.contains("Paris") { return .init(goalMode: "contract_collection", done: 2, needed: 5, complete: false, detail: "casual", checks: 9) }
            if info.contains("Silent") { return .init(goalMode: "level_completion", done: 1, needed: 1, complete: true, detail: "master", checks: 80) }
            return .init(goalMode: "number_of_completions", done: 4, needed: 10, complete: false, detail: "professional", checks: 41)
        }
    }

    private actor SampleServices: Services {
        var alive: Set<Part> = []
        private func pause() async { try? await Task.sleep(for: .milliseconds(400)) }
        func closeGame() { alive.remove(.game) }
        func missing(_ k: GameKind) async -> String? { k == .shapez ? "shapez's Archipelago mod isn't installed." : nil }
        func gameIsRunning(_ k: GameKind) async -> Bool { alive.contains(.game) }
        func afterClose(_ r: Run) async throws {}
        func leftovers() async -> [Leftover] { [] }
        func stop(_ l: [Leftover]) async throws {}
        func startPeacock() async throws { await pause(); alive.insert(.peacock) }
        func startServer(_ g: Game, popups: Bool) async throws { await pause(); alive.insert(.server) }
        func startClient(player: String) async throws { await pause(); alive.insert(.client) }
        func startPatcher() async throws -> PatcherResult { await pause(); alive.insert(.patcher); return .started }
        func openGame(_ r: Run) async throws { alive.insert(.game) }
        func isAlive(_ p: Part) async -> Bool { alive.contains(p) }
        func stopPart(_ p: Part) async throws { await pause(); alive.remove(p) }
        func trouble(_ p: Part) async -> String? {
            p == .patcher && ProcessInfo.processInfo.environment["SOLO_TROUBLE"] != nil
                ? "The patcher doesn't recognize this version of HITMAN. It may need an update." : nil
        }
        nonisolated func log(for p: Part) -> URL { URL(filePath: "/nowhere") }
        func askHint(_ item: Int) async -> Bool { true }
        func hearsHints() async -> Bool { true }
        func restartHints() async {}
        func setHintPrice(_ percent: Int) async {}
        nonisolated func hintLog(shared: Bool) -> URL { Demo.hintFile }
    }

    private static let services = SampleServices()
    nonisolated fileprivate static let hintFile = FileManager.default.temporaryDirectory.appending(path: "solo demo hints \(UUID().uuidString)")

    static func model() -> AppModel {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let base = FileManager.default.temporaryDirectory.appending(path: "solo demo \(UUID().uuidString)")
        let script = ProcessInfo.processInfo.environment["SOLO_HELPER"].map { URL(filePath: $0) }
            ?? (Bundle.main.resourceURL ?? base).appending(path: "solo_helper.py")
        let helper = SampleHelper(HelperClient(python: home.appending(path: "Archipelago/venv/bin/python"), script: script))
        let store = GameStore(root: base.appending(path: "Games"), support: base.appending(path: "Support"), helper: helper) {
            try FileManager.default.removeItem(at: $0)  // demo games never reach the real Trash
        }
        return AppModel(helper: helper, services: services, store: store, old: nil)
    }

    static func takePicturesIfAsked(model: AppModel, window: NSWindow) {
        guard isOn else { return }
        Task { @MainActor in
            do { try await takePictures(model: model, window: window) } catch { NSLog("Demo failed: \(error)"); exit(1) }
        }
    }

    private static func picture(_ name: String, _ view: some View, in window: NSWindow, folder: String) async throws {
        // SOLO_ONLY=hints takes just the pictures with that word in their name.
        if let only = ProcessInfo.processInfo.environment["SOLO_ONLY"], !name.contains(only) { return }
        window.setContentSize(NSSize(width: 820, height: 600))
        window.contentView = NSHostingView(rootView: view.frame(minWidth: 820, minHeight: 600).background(Color.page)
            .tint(.hitmanRed).preferredColorScheme(.dark))
        try await Task.sleep(for: .milliseconds(350))
        guard let v = window.contentView, let r = v.bitmapImageRepForCachingDisplay(in: v.bounds) else { return }
        v.cacheDisplay(in: v.bounds, to: r)
        try r.representation(using: .png, properties: [:])?.write(to: URL(filePath: folder).appending(path: "\(name).png"))
    }

    private static func takePictures(model: AppModel, window: NSWindow) async throws {
        while !model.isReady { try await Task.sleep(for: .milliseconds(50)) }
        await model.openNewGame(.hitman)
        while model.form == nil { try await Task.sleep(for: .milliseconds(50)) }
        let samples: [(GameKind, String)] = [
            (.terraria, "First world"), (.shapez, "Factory"), (.stardew, "Community Center run"), (.balatro, "Quick one"),
            (.hitman, "Silent Assassin only"), (.hitman, "Quick Paris run with a very long name that keeps going well past the edge of the window"),
            (.balatro, "Jokers first"), (.hitman, "Freelancer-style"),
        ]
        for (kind, name) in samples {
            let g = try await model.store.create(name: name, kind: kind, settings: [:])
            try model.store.markPlayed(g)
        }
        let friends = try model.store.join(RoomInfo(room: "aB3dE5", tracker: "t", seed: nil, slot: 1, player: "Robin", mine: false, players: [
            SharedPlayer(name: "Robin", game: "Balatro"), SharedPlayer(name: "Sam", game: "Stardew Valley"), SharedPlayer(name: "Alex", game: "Minecraft")]), kind: .balatro)
        try model.store.rename(friends, to: "Friday group")
        try model.store.markPlayed(friends)
        model.screen = .start
        await model.refresh()
        guard let folder = ProcessInfo.processInfo.environment["SOLO_PICTURES"], let form = model.form else { return }
        try await picture("start", StartView(model: model), in: window, folder: folder)
        if ProcessInfo.processInfo.environment["SOLO_SPOILERS"] != nil {
            for k in GameKind.allCases {
                guard let g = model.games.first(where: { $0.kind == k }) else { continue }
                await model.openSpoilerLog(g)
                guard let s = model.spoiler else { continue }
                for tab in ["Places", "Walkthrough", "Settings"] + s.log.more.map(\.title) {
                    try await picture("spoiler-\(k.rawValue)-\(tab)", SpoilerView(model: model, game: g, log: s.log, tab: tab), in: window, folder: folder)
                }
            }
        }
        model.openJoin()
        try await picture("join-empty", JoinView(model: model), in: window, folder: folder)
        await model.lookUp("x")
        try await picture("join", JoinView(model: model, link: "https://archipelago.gg/room/aB3dE5"), in: window, folder: folder)
        let unmade = try model.store.join(RoomInfo(room: "", tracker: "", seed: "1", slot: 1, player: "Robin", mine: true, players: [
            SharedPlayer(name: "Robin", game: "shapez"), SharedPlayer(name: "Sam", game: "Stardew Valley")]), kind: .shapez)
        try model.store.rename(unmade, to: "Weekend factory")
        await model.refresh()
        try await picture("start-unmade", StartView(model: model), in: window, folder: folder)
        try await picture("room-failed", RoomView(model: model, game: unmade), in: window, folder: folder)
        try await picture("room-ready", RoomView(model: model, game: friends), in: window, folder: folder)
        model.store.canStartOver(unmade) ? () : try FileManager.default.removeItem(at: unmade.folder)
        await model.refresh()
        await model.openPicker()
        try await picture("picker", PickerView(model: model), in: window, folder: folder)
        for s in form.sections {
            try await picture("new-\(s.rawValue)", NewGameView(model: model, form: form, section: s), in: window, folder: folder)
        }
        for k in [GameKind.balatro, .shapez, .terraria, .stardew] {
            await model.openNewGame(k)
            guard let other = model.form else { continue }
            if k == .balatro {
                try await picture("players-alone", NewGameView(model: model, form: other, section: .players), in: window, folder: folder)
                other.setup.withFriends = true
                other.setup.name = "Robin"
                await other.setup.add(URL(filePath: "/a")); await other.setup.add(URL(filePath: "/b"))
                try await picture("players", NewGameView(model: model, form: other, section: .players), in: window, folder: folder)
                other.setup.withFriends = false
            }
            for s in other.sections {
                try await picture("\(k.rawValue)-\(s.rawValue)", NewGameView(model: model, form: other, section: s), in: window, folder: folder)
            }
        }
        form.settings["goal_mode"] = .string("contract_collection_level_completion")
        try await picture("new-Goal-both", NewGameView(model: model, form: form, section: .goal), in: window, folder: folder)
        form.settings["goal_mode"] = .string("number_of_completions")
        form.settings["goal_amount"] = .int(21)
        while form.isChecking { try await Task.sleep(for: .milliseconds(50)) }
        try await picture("new-problem", NewGameView(model: model, form: form, section: .goal), in: window, folder: folder)
        if let field = form.fields(in: .gear).first(where: { $0.id == "excluded_items" }) {
            try await picture("items", ItemPicker(form: form, field: field), in: window, folder: folder)
        }
        let playing = Task { @MainActor in await model.play(model.games.first { $0.kind == .hitman }!) }
        try await Task.sleep(for: .milliseconds(600))
        try await picture("playing-starting", PlayingView(model: model), in: window, folder: folder)
        await playing.value
        await model.sequence.poll()
        await model.sequence.poll()
        await model.updateFeed()
        try await picture("playing", PlayingView(model: model), in: window, folder: folder)
        try await picture("hints-away", PlayingView(model: model, showsHints: true), in: window, folder: folder)
        func say(_ points: Int, _ cost: Int, _ list: String) async throws {
            try Data(("{\"hints\": {\"points\":\(points),\"cost\":\(cost),\"each\":1,\"percent\":10,\"total\":207,\"have\":{},\"list\":[\(list)]}}\n").utf8).write(to: hintFile)
            await model.updateFeed()
        }
        let solo = "{\"id\":5,\"item\":\"Tool - Lockpick\",\"place\":\"Itempickup - Crowbar\",\"from\":\"Agent47\",\"to\":\"Agent47\",\"mine\":true,\"found\":false,\"kind\":\"key\"},{\"id\":90,\"item\":\"Level - Berlin\",\"place\":\"Miami Completed\",\"from\":\"Agent47\",\"to\":\"Agent47\",\"mine\":true,\"found\":true,\"kind\":\"key\"}"
        try await say(64, 20, solo)
        try await picture("hints", PlayingView(model: model, showsHints: true), in: window, folder: folder)
        while model.guide == nil, !model.guideFailed { try await Task.sleep(for: .milliseconds(50)) }
        if let g = model.sequence.game {
            try await picture("hints-list", HintPicker(model: model, game: g, chosen: 2), in: window, folder: folder)
            try await picture("hints-list-ready", HintPicker(model: model, game: g, group: "Gear", chosen: 5), in: window, folder: folder)
            try await picture("hints-list-none", HintPicker(model: model, game: g, search: "zzz"), in: window, folder: folder)
        }
        try await say(13, 20, "")
        try await picture("hints-not-yet", PlayingView(model: model, showsHints: true), in: window, folder: folder)
        for (kind, name, search) in [(GameKind.stardew, "Progressive Pickaxe", "progressive"), (.balatro, "Blueprint", ""), (.hitman, "Tool - Lockpick", ""), (.shapez, "Rising Belt Upgrade", ""), (.terraria, "Post-Plantera", "")] {
            await model.openGuide(kind, run: kind == .stardew ? model.games.first { $0.kind == kind } : nil)
            guard let page = model.guidePage else { continue }
            model.guidePage = nil
            try await picture("guide-\(kind.rawValue)", GuideView(page: page, search: search, chosen: page.guide[name]?.id), in: window, folder: folder)
        }
        await services.closeGame()
        _ = await model.saveAndStop()
        if let g = model.games.first(where: { $0.kind == .stardew }) {
            await model.play(g)
            await model.sequence.poll()
            await model.updateFeed()
            await model.updatePlayingProgress()
            try await picture("playing-stardew", PlayingView(model: model), in: window, folder: folder)
            await services.closeGame()
            _ = await model.saveAndStop()
        }
        if let g = model.games.first(where: \.isShared) {
            await model.play(g)
            await model.sequence.poll()
            await model.updateFeed()
            await model.updatePlayingProgress()
            try await picture("playing-shared", PlayingView(model: model), in: window, folder: folder)
            try await say(51, 37, "{\"id\":1,\"item\":\"Blueprint\",\"place\":\"Quest: Getting Started\",\"from\":\"Sam\",\"to\":\"Robin\",\"mine\":true,\"found\":false,\"kind\":\"key\"},{\"id\":91,\"item\":\"Progressive Fishing Rod\",\"place\":\"Shop Item 5 at White Stake\",\"from\":\"Robin\",\"to\":\"Sam\",\"mine\":false,\"found\":false,\"kind\":\"useful\"},{\"id\":92,\"item\":\"Rusty Key\",\"place\":\"Shop Item 2 at White Stake\",\"from\":\"Robin\",\"to\":\"Sam\",\"mine\":false,\"found\":true,\"kind\":\"key\"}")
            try await picture("hints-shared", PlayingView(model: model, showsHints: true), in: window, folder: folder)
            try await picture("hints-list-shared", HintPicker(model: model, game: g), in: window, folder: folder)
        }
        exit(0)
    }
}
