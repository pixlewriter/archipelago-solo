import Foundation

public struct SharedPlayer: Codable, Equatable, Sendable {
    public var name, game: String
    public init(name: String, game: String) { self.name = name; self.game = game }
}

/// This app's own player in a game that is about to be created.
public struct OwnPlayer: Codable, Equatable, Sendable {
    public let name: String
    public let sharedDeaths: Bool
    /// What a hint costs everyone, in percent. Missing in runs made before this could be chosen.
    public var hintPrice: Int?
    public init(name: String, sharedDeaths: Bool, hintPrice: Int? = nil) { self.name = name; self.sharedDeaths = sharedDeaths; self.hintPrice = hintPrice }
}

public struct MadeSharedGame: Equatable, Sendable {
    public let file: URL
    public let seed: String
    public let slot: Int
    public let players: [SharedPlayer]
}

public struct MadeRoom: Codable, Equatable, Sendable { public let room, tracker: String }

/// The room a shared run belongs to, and who this app plays there. Kept in the run's folder.
public struct RoomInfo: Codable, Equatable, Sendable {
    /// Both are empty until the room is made.
    public var room, tracker: String
    /// Nil in a joined run until it has been connected once. The relay fills it in.
    public var seed: String?
    /// Counted from 1.
    public var slot: Int
    public var player: String
    /// Whether this app made the room.
    public var mine: Bool
    public var players: [SharedPlayer]

    public init(room: String, tracker: String, seed: String?, slot: Int, player: String, mine: Bool, players: [SharedPlayer]) {
        self.room = room; self.tracker = tracker; self.seed = seed; self.slot = slot
        self.player = player; self.mine = mine; self.players = players
    }

    public var link: String { "https://archipelago.gg/room/\(room)" }
    public var others: [SharedPlayer] { players.enumerated().filter { $0.offset != slot - 1 }.map(\.element) }

    static func file(in run: URL) -> URL { run.appending(path: "room.json") }

    /// "With Sam", or "With Sam and 3 others".
    var runName: String {
        switch others.count {
        case 0: "Shared run"
        case 1: "With \(others[0].name)"
        case 2: "With \(others[0].name) and \(others[1].name)"
        default: "With \(others[0].name) and \(others.count - 1) others"
        }
    }
}

/// What the website says about a room before joining it.
public struct RoomLookup: Codable, Equatable, Sendable {
    public struct Player: Codable, Equatable, Sendable {
        public let name, game: String
        /// Nil when the game isn't one of the app's.
        public let kind: GameKind?
        /// Why the app can't set this player's game up, if it can't.
        public let blocked: String?
        public init(name: String, game: String, kind: GameKind?, blocked: String? = nil) {
            self.name = name; self.game = game; self.kind = kind; self.blocked = blocked
        }
    }
    public let room, tracker: String
    public let players: [Player]
    public init(room: String, tracker: String, players: [Player]) { self.room = room; self.tracker = tracker; self.players = players }

    public func info(playing n: Int) -> RoomInfo {
        RoomInfo(room: room, tracker: tracker, seed: nil, slot: n + 1, player: players[n].name, mine: false,
                 players: players.map { SharedPlayer(name: $0.name, game: $0.game) })
    }
}

public struct PlayerProgress: Codable, Equatable, Sendable {
    public let name, game: String
    public let done, total: Int
    public let complete: Bool
    public init(name: String, game: String, done: Int, total: Int, complete: Bool) {
        self.name = name; self.game = game; self.done = done; self.total = total; self.complete = complete
    }
}

/// How everyone in a room is doing.
public struct SharedState: Codable, Equatable, Sendable {
    public let progress: Progress
    public let players: [PlayerProgress]
    public let received: Received
    /// Something to know before playing, such as another version of the game's add-on.
    public let warning: String?
    /// The website couldn't be asked, so this is its last answer.
    public let old: Bool
    public let gone: Bool
    public init(progress: Progress, players: [PlayerProgress], received: Received, warning: String? = nil, old: Bool = false, gone: Bool = false) {
        self.progress = progress; self.players = players; self.received = received; self.warning = warning; self.old = old; self.gone = gone
    }
}

public enum RoomStatus: String, Codable, Sendable {
    case connecting, connected, reconnecting, wrongRoom = "wrong room", gone, password

    /// Why a room can't be used, when it can't.
    public var problem: String? {
        switch self {
        case .connecting, .connected, .reconnecting: nil
        case .wrongRoom: "The room at this link doesn't match this run, so nothing was sent to it."
        case .gone: "This room no longer exists."
        case .password: "Rooms with a password aren't supported yet."
        }
    }
}

/// Reads what the relay wrote. It starts empty each time the relay does.
struct RelayLog {
    private(set) var room: RoomStatus?
    private(set) var playing = false
    private(set) var unsent = 0
    private(set) var unsaved = false
    private(set) var items: [LogItem] = []
    /// Why the room couldn't be reached on the last try.
    private(set) var trouble: String?

    private struct Line: Decodable {
        var room: RoomStatus?, game: Bool?, unsent: Int?, unsaved: Bool?, trouble: String?
        var item, place, from, kind: String?
    }

    init(_ text: String, player: String) {
        // The last line may still be half written.
        guard let end = text.lastIndex(of: "\n") else { return }
        for line in text[..<end].utf8.split(separator: UInt8(ascii: "\n")) {
            // Lines about hints are long, and aren't for this.
            guard line.first == UInt8(ascii: "{"), !line.starts(with: "{\"hints\"".utf8), let l = try? JSONDecoder().decode(Line.self, from: Data(line)) else { continue }
            if let r = l.room { room = r }
            if let g = l.game { playing = g }
            if let u = l.unsent { unsent = u }
            if let u = l.unsaved { unsaved = u }
            if let t = l.trouble { trouble = t }
            if let item = l.item, let place = l.place {
                let source = ["", player].contains(l.from ?? "") ? place : "From \(l.from!): \(place)"
                items.append(LogItem(item: item, source: source, kind: l.kind ?? ""))
            }
        }
    }
}
