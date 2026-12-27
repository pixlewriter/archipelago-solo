import AppKit
import Observation
import SoloCore
import UniformTypeIdentifiers

/// Joins the parts together and decides which screen shows.
@MainActor @Observable final class AppModel {
    enum Screen { case start, picker, newGame, spoiler, join, room }

    var screen = Screen.start
    private(set) var games: [Game] = []
    private(set) var progress: [UUID: SoloCore.Progress] = [:]
    /// How everyone is doing, in the runs shared with others.
    private(set) var shared: [UUID: SharedState] = [:]
    /// The room found on the join screen.
    private(set) var found: RoomLookup?
    private(set) var isLookingUp = false
    /// A shared run to ask about before it is opened for the first time, and why.
    var warning: (game: Game, text: String)?
    /// The run whose new room is on screen.
    private(set) var roomGame: Game?
    private(set) var isMakingRoom = false
    private(set) var roomProblem: String?
    /// A room about to be opened in the browser.
    var managing: Game?
    private var askedWebsite: [UUID: Date] = [:]
    private(set) var form: SettingsForm?
    private(set) var isReady = false
    /// The run whose spoiler log is open.
    private(set) var spoiler: (game: Game, log: SpoilerLog)?
    /// Games that can't be played yet, and what is missing.
    private(set) var unavailable: [GameKind: String] = [:]
    /// Something from the old app or launcher is still running, so its runs can't be copied yet.
    private(set) var importIsWaiting = false
    var message: String?

    /// The item guide on screen, for a whole game or for one run.
    struct GuidePage: Identifiable {
        let id = UUID()
        let kind: GameKind
        let run: Game?
        let guide: ItemGuide
        let have: [String: Int]
        let chosen: Int?
    }
    var guidePage: GuidePage?
    /// What the items in the run being played do.
    private(set) var guide: ItemGuide?
    private(set) var guideFailed = false

    let sequence: LaunchSequence
    let feed = RunFeed()
    let hints = HintBoard()
    private var feedGame: UUID?
    let store: GameStore
    private let helper: Helper
    private let services: Services
    /// Runs from before this app, copied once. Nil for test copies of the app.
    private let old: AppStorage.Old?

    init(helper: Helper, services: Services, store: GameStore, old: AppStorage.Old?) {
        self.helper = helper; self.services = services; self.store = store; self.old = old
        sequence = LaunchSequence(services: services, store: store)
    }

    static func live() -> AppModel {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let storage = AppStorage.of(app: Bundle.main.bundleURL, home: home)
        let resources = Bundle.main.resourceURL ?? Bundle.main.bundleURL
        var config = MacConfig.live(resources: resources, logs: storage.support.appending(path: "Logs"))
        // Test copies can use a stand-in for the website.
        let arguments = CommandLine.arguments, at = arguments.firstIndex(of: "--site")
        let site = !storage.isReal && at.map { $0 + 1 < arguments.count } == true ? ["--site", arguments[at! + 1]] : []
        config.relayCommand += site
        let services = MacServices(config: config)  // also makes the log folder
        let helper = HelperClient(python: home.appending(path: "Archipelago/venv/bin/python"),
                                  script: resources.appending(path: "solo_helper.py"),
                                  log: config.logs.appending(path: "helper.log"))
        let web = HelperClient(python: home.appending(path: "Archipelago/venv/bin/python"),
                               script: resources.appending(path: "solo_helper.py"),
                               log: config.logs.appending(path: "website.log"), arguments: site)
        return AppModel(helper: helper, services: services,
                        store: GameStore(root: storage.runs, support: storage.support, helper: helper, web: web),
                        old: storage.old)
    }

    var isPlaying: Bool { [.starting, .playing, .stopping].contains(sequence.phase) }

    func begin() async {
        await refresh()
        isReady = true
        if games.isEmpty && !importIsWaiting { await openPicker() }
        while !Task.isCancelled {
            try? await Task.sleep(for: .seconds(2))
            await sequence.poll()
            await updateFeed()
        }
    }

    func refresh() async {
        await copyOldRuns()
        games = store.games()
        for g in games where !g.isShared { progress[g.id] = try? await store.progress(of: g) }
        games = store.games()  // some may have turned out to be damaged
        // The website can be slow, and solo runs shouldn't wait for it.
        Task { for g in games where g.isShared && g.isReadable && !g.needsRoom { await updateShared(g) } }
    }

    /// Asks the website, which has news about once a minute.
    private func updateShared(_ g: Game) async {
        if let last = askedWebsite[g.id], last > .now - 60, shared[g.id] != nil { return }
        askedWebsite[g.id] = .now
        guard let s = try? await store.shared(of: g) else { return }
        shared[g.id] = s
        progress[g.id] = s.progress
        if feedGame == g.id { feed.setSaved(s.received) }
    }

    func openJoin() { found = nil; screen = .join }

    func lookUp(_ link: String) async {
        guard !isLookingUp else { return }
        isLookingUp = true
        defer { isLookingUp = false }
        found = nil
        for k in GameKind.allCases { unavailable[k] = await services.missing(k) }
        do { found = try await store.room(at: link) } catch { message = error.localizedDescription }
    }

    /// Why a player in the room can't be played here, or nil.
    func obstacle(_ p: RoomLookup.Player) -> String? {
        guard let kind = p.kind else { return "Not in this app" }
        return p.blocked ?? unavailable[kind]
    }

    func join(_ n: Int) async {
        guard let found, let kind = found.players[n].kind else { return }
        do {
            _ = try store.join(found.info(playing: n), kind: kind)
            screen = .start
            await refresh()
        } catch { message = error.localizedDescription }
    }

    func copyRoomLink(_ g: Game) {
        guard let link = g.room?.link else { return }
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(link, forType: .string)
    }

    private func copyOldRuns() async {
        guard let old, store.canMigrate(from: old.games) || store.canImport(from: old.launcherRun) else { return }
        // Copying a run while it is being played would leave its newest progress behind.
        let running = await services.leftovers().contains { $0.part == .server }
            || !NSRunningApplication.runningApplications(withBundleIdentifier: "local.hitman-solo-archipelago").isEmpty
        do {
            _ = try store.migrate(from: old.games, oldSupport: old.support, somethingRunning: running)
            if !store.canMigrate(from: old.games) { _ = try store.importExisting(from: old.launcherRun, serverRunning: running) }
            importIsWaiting = running && (store.canMigrate(from: old.games) || store.canImport(from: old.launcherRun))
        } catch { message = "Your HITMAN runs couldn't be copied. \(error.localizedDescription)" }
    }

    func openPicker() async {
        for k in GameKind.allCases { unavailable[k] = await services.missing(k) }
        screen = .picker
    }

    func openNewGame(_ kind: GameKind) async {
        do {
            let description = try await helper.describe(kind)
            let form = SettingsForm(game: kind, description: description, last: store.lastSettings(for: kind), helper: helper, playerName: store.playerName, hintPrice: store.lastHintPrice)
            for option in form.unknownOptions { NSLog("The mod has a setting this app doesn't know: \(option)") }
            self.form = form
            screen = .newGame
        } catch { message = "The settings couldn't be loaded. \(error.localizedDescription)" }
    }

    func createAndPlay() async {
        guard let form, let game = await form.create(in: store) else { return }
        games = store.games()
        if game.needsRoom {
            openRoom(game)
            return await makeRoom(game)
        }
        screen = .start
        await sequence.play(game)
    }

    // MARK: Rooms this app makes

    func openRoom(_ g: Game) { roomGame = g; roomProblem = nil; screen = .room }

    func makeRoom(_ g: Game) async { await finish(g) { try await self.store.finishMaking(g) } }
    func useRoom(_ link: String, for g: Game) async { await finish(g, isUpload: false) { try await self.store.useRoom(link, for: g) } }

    private func finish(_ g: Game, isUpload: Bool = true, _ work: () async throws -> Game) async {
        guard !isMakingRoom else { return }
        isMakingRoom = isUpload
        defer { isMakingRoom = false }
        do {
            let made = try await work()
            if roomGame?.id == g.id { roomGame = made }
            await refresh()
        } catch { if isUpload { roomProblem = error.localizedDescription } else { message = error.localizedDescription } }
    }

    /// The copy for uploading by hand has no spoiler log. The run's own file does.
    func showUploadFile(_ g: Game) {
        let file = g.folder.appending(path: "Game to upload.zip")
        guard FileManager.default.fileExists(atPath: file.path) else { message = "Press Try again first. The file is made then."; return }
        NSWorkspace.shared.activateFileViewerSelecting([file])
    }

    func openInBrowser(_ g: Game) {
        guard let owner = store.ownerPage, let room = g.room.flatMap({ URL(string: $0.link) }) else { return }
        NSWorkspace.shared.open(owner)
        Task {  // the browser has to be signed in before it opens the room
            try? await Task.sleep(for: .seconds(3))
            NSWorkspace.shared.open(room)
        }
    }

    func startOver(_ g: Game) async {
        do {
            let new = try await store.startOver(g)
            games = store.games()
            openRoom(new)
            await makeRoom(new)
        } catch { message = error.localizedDescription }
    }

    private static let settingsFiles = ["yaml", "yml"].compactMap { UTType(filenameExtension: $0) }

    func addFriends() async {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = Self.settingsFiles
        panel.allowsMultipleSelection = true
        panel.message = "Choose your friends' Archipelago settings files."
        guard panel.runModal() == .OK, let setup = form?.setup else { return }
        for f in panel.urls {
            await setup.add(f)
            if setup.refusal != nil { return }
        }
    }

    func saveSettingsFile() async {
        guard let form else { return }
        let panel = NSSavePanel(), player = form.setup.player
        panel.allowedContentTypes = Array(Self.settingsFiles.prefix(1))
        panel.nameFieldStringValue = "\(player.name).yaml"
        panel.message = "Send this file to the friend who is creating the room."
        guard panel.runModal() == .OK, let url = panel.url else { return }
        do {
            try await helper.export(form.settings, game: form.game, player: player, to: url)
            store.rememberName(player.name)
        } catch { message = "The file couldn't be saved. \(error.localizedDescription)" }
    }

    func play(_ g: Game) async {
        if g.needsRoom { return openRoom(g) }
        if g.lastPlayed == nil, let text = shared[g.id]?.warning { warning = (g, text); return }
        await sequence.play(g)
    }

    func tryAgain() async {
        guard let g = sequence.game else { return }
        sequence.cancel()
        await sequence.play(g)
    }

    /// Follows whichever run is being played.
    func updateFeed() async {
        guard let g = sequence.game, isPlaying else { feedGame = nil; feed.clear(); hints.clear(); guide = nil; return }
        if feedGame != g.id {
            feedGame = g.id
            feed.clear()
            hints.clear()
            guide = nil
            Task { await loadHintList(g); await loadGuide(g) }
            await loadReceived(g)
        }
        feed.read(sequence.log(for: .server), player: g.player, serverIsRunning: sequence.parts[.server] == .running, shared: g.isShared)
        await readHints(g)
    }

    private func readHints(_ g: Game) async {
        let hears = await services.hearsHints()
        guard feedGame == g.id else { return }
        let log = hears && sequence.parts[.server] == .running ? try? Data(contentsOf: services.hintLog(shared: g.isShared)) : nil
        hints.read(String(decoding: log ?? Data(), as: UTF8.self))
    }

    /// Only whoever created a shared run has its file.
    private func file(of g: Game) -> URL? {
        (g.room?.mine ?? true) && FileManager.default.fileExists(atPath: g.gameFile.path) ? g.gameFile : nil
    }

    private func loadGuide(_ g: Game) async {
        guideFailed = false
        let l = try? await helper.guide(to: g.kind, run: file(of: g), slot: g.room?.slot ?? 1)
        if feedGame == g.id { guide = l; guideFailed = l == nil }
    }

    func retryGuide() async {
        guard let g = sequence.game, feedGame == g.id, guide == nil else { return }
        await loadGuide(g)
    }

    private static func count(_ items: [LogItem]) -> [String: Int] { Dictionary(items.map { ($0.item, 1) }, uniquingKeysWith: +) }
    /// Copies of each item received in the run being played.
    var have: [String: Int] { Self.count(feed.items) }

    func openGuide(_ kind: GameKind, run g: Game? = nil, item: Int? = nil) async {
        do {
            if let g, feedGame == g.id, let guide {
                guidePage = GuidePage(kind: kind, run: g, guide: guide, have: have, chosen: item)
                return
            }
            let l = try await helper.guide(to: kind, run: g.flatMap(file), slot: g?.room?.slot ?? 1)
            var has: [String: Int] = [:]
            if let g { has = Self.count(feedGame == g.id ? feed.items : g.isShared ? shared[g.id]?.received.items ?? [] : try await helper.received(in: g.gameFile, game: kind).items) }
            guidePage = GuidePage(kind: kind, run: g, guide: l, have: has, chosen: item)
        } catch { message = "The item guide couldn't be opened. \(error.localizedDescription)" }
    }

    private func loadHintList(_ g: Game) async {
        let l = try? await helper.hintItems(in: file(of: g), game: g.kind, slot: g.room?.slot ?? 1)
        if feedGame == g.id { hints.setList(l) }
    }

    func askHint(_ item: HintItem) async {
        guard let g = sequence.game else { return }
        await hints.ask(item) { await services.askHint(item.id) }
        while hints.asking != nil, feedGame == g.id {
            try? await Task.sleep(for: .milliseconds(200))
            if feedGame == g.id { await readHints(g) }
        }
    }

    /// For a solo run, whether it is being played or not.
    func setHintPrice(_ g: Game, to percent: Int) async {
        attempt { try store.setHintPrice(g, to: percent) }
        if sequence.game?.id == g.id { await sequence.setHintPrice(percent) }
    }

    func restartHints() async {
        await services.restartHints()
        await retryHintList()
    }

    func retryHintList() async {
        guard let g = sequence.game, feedGame == g.id, hints.list == nil else { return }
        await loadHintList(g)
    }

    private func loadReceived(_ g: Game) async {
        if g.isShared {
            if let s = shared[g.id] { feed.setSaved(s.received) }
            Task { await updateShared(g) }  // the website can be slow
            return
        }
        let r = try? await helper.received(in: g.gameFile, game: g.kind)
        if let r, feedGame == g.id { feed.setSaved(r) }
    }

    func updatePlayingProgress() async {
        if let g = sequence.game, feedGame == g.id { await loadReceived(g) }
        if let g = sequence.game, !g.isShared, let p = try? await helper.progress(of: g.gameFile, game: g.kind) { progress[g.id] = p }
    }

    func saveAndStop() async -> StopResult {
        let game = sequence.game
        let result = await sequence.saveAndStop()
        switch result {
        case .gameOpen: message = "Quit \(sequence.definition.title) first, so your last checks are saved."
        case .stopped:
            if let game {
                askedWebsite[game.id] = nil
                let waiting = store.unsent(of: game)
                if waiting > 0 { message = "\(Self.checks(waiting)) couldn't be sent to the room yet. They're kept, and sent the next time you open this run." }
            }
            await refresh()
        case .failed: message = sequence.stopProblem
        }
        return result
    }

    static func checks(_ n: Int, more: Bool = false) -> String { "\(n) \(more ? "more " : "")check\(n == 1 ? "" : "s")" }

    func rename(_ g: Game, to name: String) { attempt { try store.rename(g, to: name) } }
    func delete(_ g: Game) { attempt { try store.delete(g) } }

    func openSpoilerLog(_ g: Game) async {
        do {
            spoiler = (g, try await helper.spoiler(in: g.gameFile, game: g.kind, slot: g.room?.slot ?? 1))
            if !isPlaying { screen = .spoiler }
        } catch { message = "The spoiler log couldn't be opened. \(error.localizedDescription)" }
    }

    /// The log as Archipelago wrote it.
    func showSpoilerText(_ g: Game) {
        attempt {
            let url = FileManager.default.temporaryDirectory.appending(path: "Spoiler log \(g.id.uuidString.prefix(8)).txt")
            try store.spoilerLog(for: g).write(to: url, atomically: true, encoding: .utf8)
            open(url)
        }
    }

    func showLog(_ p: Part) { open(sequence.log(for: p)) }

    private func open(_ url: URL) {
        guard FileManager.default.fileExists(atPath: url.path) else { message = "There's no log yet."; return }
        NSWorkspace.shared.open([url], withApplicationAt: URL(filePath: "/System/Applications/TextEdit.app"),
                                configuration: .init(), completionHandler: nil)
    }

    private func attempt(_ work: () throws -> Void) {
        do { try work() } catch { message = error.localizedDescription }
        games = store.games()
    }
}
