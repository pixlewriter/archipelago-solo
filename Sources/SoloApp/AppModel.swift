import AppKit
import Observation
import SoloCore

/// Joins the parts together and decides which screen shows.
@MainActor @Observable final class AppModel {
    enum Screen { case start, picker, newGame }

    var screen = Screen.start
    private(set) var games: [Game] = []
    private(set) var progress: [UUID: SoloCore.Progress] = [:]
    private(set) var form: SettingsForm?
    private(set) var isReady = false
    /// Games that can't be played yet, and what is missing.
    private(set) var unavailable: [GameKind: String] = [:]
    /// The old launcher's server is still running, so its game can't be copied yet.
    private(set) var importIsWaiting = false
    var message: String?

    let sequence: LaunchSequence
    let store: GameStore
    private let helper: Helper
    private let services: Services
    /// The old launcher's run, copied once. Nil for test copies of the app.
    private let oldRun: URL?

    init(helper: Helper, services: Services, store: GameStore, oldRun: URL?) {
        self.helper = helper; self.services = services; self.store = store; self.oldRun = oldRun
        sequence = LaunchSequence(services: services, store: store)
    }

    static func live() -> AppModel {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let folder = home.appending(path: "HITMAN-Archipelago")
        let storage = AppStorage.of(app: Bundle.main.bundleURL, home: home)
        let resources = Bundle.main.resourceURL ?? Bundle.main.bundleURL
        let config = MacConfig.live(resources: resources, logs: storage.support.appending(path: "Logs"))
        let services = MacServices(config: config)  // also makes the log folder
        let helper = HelperClient(python: home.appending(path: "Archipelago/venv/bin/python"),
                                  script: resources.appending(path: "solo_helper.py"),
                                  log: config.logs.appending(path: "helper.log"))
        return AppModel(helper: helper, services: services,
                        store: GameStore(root: storage.runs, support: storage.support, helper: helper),
                        oldRun: storage.isReal ? folder.appending(path: "Solo Run/Game") : nil)
    }

    var isPlaying: Bool { [.starting, .playing, .stopping].contains(sequence.phase) }

    func begin() async {
        await refresh()
        isReady = true
        if games.isEmpty && !importIsWaiting { await openPicker() }
        while !Task.isCancelled {
            try? await Task.sleep(for: .seconds(2))
            await sequence.poll()
        }
    }

    func refresh() async {
        await importOldRun()
        games = store.games()
        for g in games { progress[g.id] = try? await store.progress(of: g) }
        games = store.games()  // some may have turned out to be damaged
    }

    private func importOldRun() async {
        guard let oldRun else { return }
        let serverRunning = await services.leftovers().contains { $0.part == .server }
        do {
            _ = try store.importExisting(from: oldRun, serverRunning: serverRunning)
            importIsWaiting = serverRunning && store.canImport(from: oldRun)
        } catch { message = "Your current run couldn't be copied. \(error.localizedDescription)" }
    }

    func openPicker() async {
        for k in GameKind.allCases { unavailable[k] = await services.missing(k) }
        screen = .picker
    }

    func openNewGame(_ kind: GameKind) async {
        do {
            let description = try await helper.describe(kind)
            let form = SettingsForm(game: kind, description: description, last: store.lastSettings(for: kind), helper: helper)
            for option in form.unknownOptions { NSLog("The mod has a setting this app doesn't know: \(option)") }
            self.form = form
            screen = .newGame
        } catch { message = "The settings couldn't be loaded. \(error.localizedDescription)" }
    }

    func createAndPlay() async {
        guard let form, let game = await form.create(in: store) else { return }
        games = store.games()
        screen = .start
        await sequence.play(game)
    }

    func play(_ g: Game) async { await sequence.play(g) }

    func tryAgain() async {
        guard let g = sequence.game else { return }
        sequence.cancel()
        await sequence.play(g)
    }

    func updatePlayingProgress() async {
        if let g = sequence.game, let p = try? await helper.progress(of: g.gameFile, game: g.kind) { progress[g.id] = p }
    }

    func saveAndStop() async -> StopResult {
        let result = await sequence.saveAndStop()
        switch result {
        case .gameOpen: message = "Quit \(sequence.definition.title) first, so your last checks are saved."
        case .stopped: await refresh()
        case .failed: message = sequence.stopProblem
        }
        return result
    }

    func rename(_ g: Game, to name: String) { attempt { try store.rename(g, to: name) } }
    func delete(_ g: Game) { attempt { try store.delete(g) } }

    func showSpoilerLog(_ g: Game) {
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
