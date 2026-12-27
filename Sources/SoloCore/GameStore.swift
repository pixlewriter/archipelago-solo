import Foundation

/// Every game has its own folder, named by an ID that never changes.
@MainActor public final class GameStore {
    let root: URL
    private let support: URL
    private let helper: Helper
    /// Asks the website. It has a helper of its own, so a slow website never holds up solo runs.
    private let web: Helper
    private let trash: (URL) throws -> Void
    private let files = FileManager.default
    /// Games whose files were found damaged when last read.
    private var damaged: Set<UUID> = []

    private struct Info: Codable { 
        var name: String; let created: Date; var lastPlayed: Date?
        /// Missing in runs made before the app knew other games. Those are HITMAN's.
        var kind: GameKind?; var player: String?
        var hintPrice: Int?
    }

    public init(root: URL, support: URL, helper: Helper, web: Helper? = nil,
                trash: @escaping (URL) throws -> Void = { try FileManager.default.trashItem(at: $0, resultingItemURL: nil) }) {
        self.root = root; self.support = support; self.helper = helper; self.web = web ?? helper; self.trash = trash
        try? files.createDirectory(at: root, withIntermediateDirectories: true)
        try? files.createDirectory(at: support, withIntermediateDirectories: true)
    }

    /// Most recently played first. Damaged games come last.
    public func games() -> [Game] {
        let folders = (try? files.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)) ?? []
        return Self.newestFirst(folders.compactMap(read))
    }

    private static func newestFirst(_ games: [Game]) -> [Game] {
        games.sorted { $0.isReadable != $1.isReadable ? $0.isReadable : $0.lastUsed > $1.lastUsed }
    }

    /// One group per game with runs. The game played most recently comes first.
    public static func grouped(_ games: [Game]) -> [(kind: GameKind, games: [Game])] {
        let groups = Dictionary(grouping: newestFirst(games), by: \.kind).map { (kind: $0.key, games: $0.value) }
        return groups.sorted {
            let a = $0.games[0], b = $1.games[0]  // the newest readable run, if there is one
            return a.isReadable != b.isReadable ? a.isReadable : a.lastUsed > b.lastUsed
        }
    }

    private func read(_ folder: URL) -> Game? {
        guard let id = UUID(uuidString: folder.lastPathComponent) else { return nil }
        let info = try? JSONDecoder().decode(Info.self, from: Data(contentsOf: infoFile(folder)))
        let gameFile = Self.newestGame(in: folder)
        // With a damaged room it is no solo run either: played as one, its checks would go nowhere.
        let hasRoom = files.fileExists(atPath: RoomInfo.file(in: folder).path)
        let room = hasRoom ? try? JSONDecoder().decode(RoomInfo.self, from: Data(contentsOf: RoomInfo.file(in: folder))) : nil
        return Game(id: id, kind: info?.kind ?? .hitman, player: info?.player ?? "Agent47", name: info?.name ?? "Unreadable game", created: info?.created ?? .distantPast,
                    lastPlayed: info?.lastPlayed, folder: root.appending(path: id.uuidString),
                    gameFile: root.appending(path: id.uuidString).appending(path: gameFile?.lastPathComponent ?? "missing.zip"),
                    isReadable: info != nil && (hasRoom ? room != nil : gameFile != nil) && !damaged.contains(id), room: room, hintPrice: info?.hintPrice)
    }

    public func create(name: String, kind: GameKind, settings: Settings, hintPrice: Int? = nil) async throws -> Game {
        let game = try await build(name: name, kind: kind, hintPrice: hintPrice) { folder in
            let made = try await self.helper.generate(settings, game: kind, into: folder)
            try JSONEncoder().encode(settings).write(to: folder.appending(path: "settings.json"))
            return made.player
        }
        remember(settings, for: kind)
        rememberHintPrice(hintPrice)
        return game
    }

    /// Fills a hidden folder first, then moves it into place, so a half-made game is never listed.
    private func build(name: String, kind: GameKind, hintPrice: Int?, fill: (URL) async throws -> String) async throws -> Game {
        let draft = root.appending(path: ".creating-\(UUID().uuidString)")
        try files.createDirectory(at: draft, withIntermediateDirectories: true)
        do {
            let player = try await fill(draft)
            return try finish(draft, name: name, kind: kind, player: player, lastPlayed: nil, hintPrice: hintPrice)
        } catch {
            try? files.removeItem(at: draft)
            throw error
        }
    }

    private func finish(_ draft: URL, name: String, kind: GameKind, player: String, lastPlayed: Date?, hintPrice: Int? = nil) throws -> Game {
        try write(Info(name: Self.clean(name), created: .now, lastPlayed: lastPlayed, kind: kind, player: player, hintPrice: hintPrice), to: draft)
        let folder = root.appending(path: UUID().uuidString)
        try files.moveItem(at: draft, to: folder)
        guard let game = read(folder), game.isReadable else { throw SoloError("The new game couldn't be saved.") }
        return game
    }

    /// Adds a run for one player in a room, or gives the one that is there already.
    public func join(_ r: RoomInfo, kind: GameKind) throws -> Game {
        if let same = games().first(where: { $0.room?.room == r.room && $0.room?.slot == r.slot }) { return same }
        let draft = root.appending(path: ".creating-\(UUID().uuidString)")
        try files.createDirectory(at: draft, withIntermediateDirectories: true)
        do {
            try JSONEncoder().encode(r).write(to: RoomInfo.file(in: draft))
            if kind == .terraria {
                let mods = Settings(uniqueKeysWithValues: TerrariaSetup.optional.keys.map { ($0, .bool(true)) })
                try JSONEncoder().encode(mods).write(to: draft.appending(path: "settings.json"))
            }
            return try finish(draft, name: r.runName, kind: kind, player: r.player, lastPlayed: nil)
        } catch {
            try? files.removeItem(at: draft)
            throw error
        }
    }

    // MARK: Creating a shared run

    private static let friendsFolder = "Friends"
    private var sessionFile: URL { support.appending(path: "website-session") }
    private var nameFile: URL { support.appending(path: "player-name") }
    public var playerName: String { (try? String(contentsOf: nameFile, encoding: .utf8)) ?? "" }
    public func rememberName(_ name: String) { try? Data(name.utf8).write(to: nameFile, options: .atomic) }

    private var hintPriceFile: URL { support.appending(path: "hint-price") }
    /// The price the last new run got.
    public var lastHintPrice: Int {
        (try? String(contentsOf: hintPriceFile, encoding: .utf8)).flatMap { Int($0) }.flatMap { (0...100).contains($0) ? $0 : nil } ?? HintPrice.usual
    }
    private func rememberHintPrice(_ p: Int?) { if let p { try? Data("\(p)".utf8).write(to: hintPriceFile, options: .atomic) } }

    /// Creates the game on this computer. Nothing is uploaded until `finishMaking`.
    public func createShared(name: String, kind: GameKind, settings: Settings, player: OwnPlayer, friends: [URL]) async throws -> Game {
        let game = try await build(name: name, kind: kind, hintPrice: player.hintPrice) { folder in
            // The friends' files are kept, for making the game again if its room ever goes away.
            let kept = folder.appending(path: Self.friendsFolder)
            try self.files.createDirectory(at: kept, withIntermediateDirectories: true)
            var copies: [URL] = []
            for (n, f) in friends.enumerated() {
                copies.append(kept.appending(path: "\(n + 1).yaml"))
                try self.files.copyItem(at: f, to: copies[n])
            }
            let made = try await self.helper.generateShared(settings, game: kind, player: player, friends: copies, into: folder)
            try JSONEncoder().encode(settings).write(to: folder.appending(path: "settings.json"))
            try JSONEncoder().encode(player).write(to: folder.appending(path: "player.json"))
            try JSONEncoder().encode(RoomInfo(room: "", tracker: "", seed: made.seed, slot: made.slot, player: player.name, mine: true, players: made.players))
                .write(to: RoomInfo.file(in: folder))
            return player.name
        }
        remember(settings, for: kind)
        rememberName(player.name)
        rememberHintPrice(player.hintPrice)
        return game
    }

    /// Uploads the game and opens its room. Trying again after a failure carries on where it stopped.
    public func finishMaking(_ g: Game) async throws -> Game {
        guard g.needsRoom else { return g }
        return try await put(web.makeRoom(run: g.folder, session: sessionFile), in: g)
    }

    /// Uses a room the person made at the website themselves.
    public func useRoom(_ link: String, for g: Game) async throws -> Game { try await put(web.useRoom(at: link, run: g.folder), in: g) }

    private func put(_ made: MadeRoom, in g: Game) throws -> Game {
        guard var info = g.room else { throw SoloError("This run isn't shared.") }
        info.room = made.room; info.tracker = made.tracker
        try JSONEncoder().encode(info).write(to: RoomInfo.file(in: g.folder), options: .atomic)
        guard let game = read(g.folder) else { throw SoloError("The room couldn't be saved.") }
        return game
    }

    /// Whether the room belongs to this app, and not to the browser it was made in.
    public func canManage(_ g: Game) -> Bool {
        struct Made: Decodable { let room: String? }
        let made = try? JSONDecoder().decode(Made.self, from: Data(contentsOf: g.folder.appending(path: "making.json")))
        return g.isShared && !g.needsRoom && made?.room == g.room?.room && session != nil
    }

    private var session: String? { (try? String(contentsOf: sessionFile, encoding: .utf8))?.trimmingCharacters(in: .whitespacesAndNewlines) }

    /// Opening this makes a browser the owner of this app's rooms.
    public var ownerPage: URL? { session.flatMap { URL(string: "https://archipelago.gg/session/\($0)") } }

    public func canStartOver(_ g: Game) -> Bool {
        g.room?.mine == true && files.fileExists(atPath: g.folder.appending(path: Self.friendsFolder).path)
    }

    /// The same players and settings in a new game. The old run stays as it is.
    public func startOver(_ g: Game) async throws -> Game {
        guard canStartOver(g) else { throw SoloError("Only the person who created this game can start it over.") }
        let old = g.folder.appending(path: Self.friendsFolder)
        let friends = try files.contentsOfDirectory(at: old, includingPropertiesForKeys: nil).filter { $0.pathExtension == "yaml" }
            .sorted { $0.lastPathComponent.localizedStandardCompare($1.lastPathComponent) == .orderedAscending }
        let settings = try JSONDecoder().decode(Settings.self, from: Data(contentsOf: g.folder.appending(path: "settings.json")))
        let player = try JSONDecoder().decode(OwnPlayer.self, from: Data(contentsOf: g.folder.appending(path: "player.json")))
        return try await createShared(name: g.name, kind: g.kind, settings: settings, player: player, friends: friends)
    }

    /// How everyone is doing, or were when the website last answered.
    public func shared(of g: Game) async throws -> SharedState { try await web.shared(run: g.folder, game: g.kind) }

    /// Checks from last time that the room hasn't confirmed.
    public func unsent(of g: Game) -> Int {
        struct Kept: Decodable { let waiting: [Int] }
        return (try? JSONDecoder().decode(Kept.self, from: Data(contentsOf: g.folder.appending(path: "unsent.json"))))?.waiting.count ?? 0
    }

    public func room(at link: String) async throws -> RoomLookup { try await web.room(at: link) }

    public func progress(of g: Game) async throws -> Progress {
        if g.isShared { return try await shared(of: g).progress }
        do {
            let p = try await helper.progress(of: g.gameFile, game: g.kind)
            damaged.remove(g.id)
            return p
        } catch let e as DamagedGame {
            damaged.insert(g.id)
            throw e
        }
    }

    /// Call before starting the game server. The server treats a damaged save as a new game and
    /// writes over it, so such a game must never start. Also backs up the progress so far.
    public func prepare(_ g: Game) async throws {
        if g.needsRoom { throw SoloError("This run's room isn't made yet.") }
        if g.isShared { return }  // its progress is in the room
        _ = try await progress(of: g)
        let save = g.gameFile.deletingPathExtension().appendingPathExtension("apsave")
        guard files.fileExists(atPath: save.path) else { return }
        try Data(contentsOf: save).write(to: g.folder.appending(path: "Progress backup.apsave"), options: .atomic)
    }

    public func rename(_ g: Game, to name: String) throws { try update(g) { $0.name = Self.clean(name) } }
    /// For a solo run, at any time. A room's price was decided when it was made.
    public func setHintPrice(_ g: Game, to percent: Int) throws {
        guard !g.isShared else { throw SoloError("The price of hints in a shared run can't be changed.") }
        try update(g) { $0.hintPrice = percent }
    }
    public func markPlayed(_ g: Game) throws { try update(g) { $0.lastPlayed = .now } }
    public func delete(_ g: Game) throws { try trash(g.folder) }

    private var importMarker: URL { support.appending(path: "imported") }

    public func canImport(from old: URL) -> Bool {
        !files.fileExists(atPath: importMarker.path) && Self.newestGame(in: old) != nil
    }

    /// Copies the newest game from the old launcher's folder, once. The originals stay.
    public func importExisting(from old: URL, serverRunning: Bool) throws -> Game? {
        guard !serverRunning, canImport(from: old), let zip = Self.newestGame(in: old) else { return nil }
        let draft = root.appending(path: ".creating-\(UUID().uuidString)")
        try files.createDirectory(at: draft, withIntermediateDirectories: true)
        do {
            try files.copyItem(at: zip, to: draft.appending(path: zip.lastPathComponent))
            let save = zip.deletingPathExtension().appendingPathExtension("apsave")
            var played: Date?
            if files.fileExists(atPath: save.path) {
                try files.copyItem(at: save, to: draft.appending(path: save.lastPathComponent))
                played = Self.modified(save)
            }
            let game = try finish(draft, name: "Freelancer-style", kind: .hitman, player: "Agent47", lastPlayed: played)
            try Data().write(to: importMarker)
            return game
        } catch {
            try? files.removeItem(at: draft)
            throw error
        }
    }

    // MARK: Runs from the HITMAN-only app

    private var migrationMarker: URL { support.appending(path: "migrated") }

    private static func runFolders(in folder: URL) -> [String] {
        ((try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []).filter { UUID(uuidString: $0) != nil }.sorted()
    }

    public func canMigrate(from oldGames: URL) -> Bool {
        !files.fileExists(atPath: migrationMarker.path) && !Self.runFolders(in: oldGames).isEmpty
    }

    /// Copies every run from the HITMAN-only app, once, and returns how many. The originals stay.
    /// The marker is written last, so a move that stopped halfway goes on where it was.
    public func migrate(from oldGames: URL, oldSupport: URL, somethingRunning: Bool) throws -> Int {
        guard !somethingRunning, canMigrate(from: oldGames) else { return 0 }
        var copied = 0
        for id in Self.runFolders(in: oldGames) {
            let target = root.appending(path: id)
            if files.fileExists(atPath: target.path) { continue }
            let draft = root.appending(path: ".creating-\(UUID().uuidString)")
            do {
                try files.copyItem(at: oldGames.appending(path: id), to: draft)
                try files.moveItem(at: draft, to: target)
            } catch {
                try? files.removeItem(at: draft)
                throw error
            }
            copied += 1
        }
        // The old launcher's run is one of these already, and the last settings are still wanted.
        for name in ["imported", "last-settings.json"] {
            let old = oldSupport.appending(path: name), new = support.appending(path: name)
            if files.fileExists(atPath: old.path), !files.fileExists(atPath: new.path) { try files.copyItem(at: old, to: new) }
        }
        try Data().write(to: migrationMarker)
        return copied
    }

    public func spoilerLog(for g: Game) throws -> String {
        let p = Process(), out = Pipe()
        p.executableURL = URL(filePath: "/usr/bin/unzip")
        p.arguments = ["-p", g.gameFile.path, "*Spoiler.txt"]
        p.standardOutput = out
        p.standardError = FileHandle.nullDevice
        try p.run()
        let data = out.fileHandleForReading.readDataToEndOfFile()
        p.waitUntilExit()
        guard p.terminationStatus == 0, !data.isEmpty else { throw SoloError("This game has no spoiler log.") }
        return String(decoding: data, as: UTF8.self)
    }

    /// HITMAN keeps the file name it had before the app knew other games.
    private func lastSettingsFile(_ k: GameKind) -> URL {
        support.appending(path: k == .hitman ? "last-settings.json" : "last-settings-\(k.rawValue).json")
    }
    public func lastSettings(for k: GameKind) -> Settings? {
        try? JSONDecoder().decode(Settings.self, from: Data(contentsOf: lastSettingsFile(k)))
    }
    public func remember(_ s: Settings, for k: GameKind) {
        try? JSONEncoder().encode(s).write(to: lastSettingsFile(k), options: .atomic)
    }

    /// Everything needed to open a game.
    func run(for g: Game) -> Run {
        let saves = g.folder.appending(path: "Saves")
        let settings = try? JSONDecoder().decode(Settings.self, from: Data(contentsOf: g.folder.appending(path: "settings.json")))
        return Run(game: g, settings: settings ?? [:], saves: saves,
                   isFirstTime: GameDefinition.of(g.kind).isFirstTime(saves))
    }

    // MARK: Files

    private func infoFile(_ folder: URL) -> URL { folder.appending(path: "game.json") }
    private func write(_ info: Info, to folder: URL) throws {
        try JSONEncoder().encode(info).write(to: infoFile(folder), options: .atomic)
    }
    private func update(_ g: Game, _ change: (inout Info) -> Void) throws {
        var info = try JSONDecoder().decode(Info.self, from: Data(contentsOf: infoFile(g.folder)))
        change(&info)
        try write(info, to: g.folder)
    }

    private static func clean(_ name: String) -> String {
        let t = name.trimmingCharacters(in: .whitespacesAndNewlines)
        return t.isEmpty ? "My new run" : t
    }
    private static func modified(_ url: URL) -> Date {
        (try? url.resourceValues(forKeys: [.contentModificationDateKey]).contentModificationDate) ?? .distantPast
    }
    private static func newestGame(in folder: URL) -> URL? {
        let all = (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil)) ?? []
        return all.filter { $0.lastPathComponent.hasPrefix("AP_") && $0.pathExtension == "zip" }
            .max { modified($0) < modified($1) }
    }
}
