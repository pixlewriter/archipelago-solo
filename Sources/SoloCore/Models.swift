import Foundation

/// One setting's value, in the same shape the mod uses.
public enum SettingValue: Codable, Equatable, Sendable {
    case bool(Bool), int(Int), string(String), list([String]), weights([String: Int])

    public init(from decoder: Decoder) throws {
        let c = try decoder.singleValueContainer()
        if let v = try? c.decode(Bool.self) { self = .bool(v) }
        else if let v = try? c.decode(Int.self) { self = .int(v) }
        else if let v = try? c.decode(String.self) { self = .string(v) }
        else if let v = try? c.decode([String].self) { self = .list(v) }
        else { self = .weights(try c.decode([String: Int].self)) }
    }

    public func encode(to encoder: Encoder) throws {
        var c = encoder.singleValueContainer()
        switch self {
        case .bool(let v): try c.encode(v)
        case .int(let v): try c.encode(v)
        case .string(let v): try c.encode(v)
        case .list(let v): try c.encode(v)
        case .weights(let v): try c.encode(v)
        }
    }

    public var bool: Bool { if case .bool(let v) = self { v } else { false } }
    public var int: Int { if case .int(let v) = self { v } else { 0 } }
    public var string: String { if case .string(let v) = self { v } else { "" } }
    public var list: [String] { if case .list(let v) = self { v } else { [] } }
    public var weights: [String: Int] { if case .weights(let v) = self { v } else { [:] } }
}

public typealias Settings = [String: SettingValue]

public struct Problem: Codable, Equatable, Sendable {
    public let section, message: String
    public init(section: String, message: String) { self.section = section; self.message = message }
}

public struct Progress: Codable, Equatable, Sendable {
    public let goalMode: String
    public let done, needed: Int
    public let complete: Bool
    /// A short extra fact about the run, such as its difficulty.
    public let detail: String
    public let checks, total: Int

    public init(goalMode: String, done: Int, needed: Int, complete: Bool, detail: String, checks: Int, total: Int = 0) {
        self.goalMode = goalMode; self.done = done; self.needed = needed
        self.complete = complete; self.detail = detail; self.checks = checks; self.total = total
    }

    enum CodingKeys: String, CodingKey { case goalMode = "goal_mode", done, needed, complete, detail, checks, total }
}

public extension Progress {
    var text: String {
        if complete { return "Complete" }
        if goalMode == "checks" { return "\(done) of \(needed) check\(needed == 1 ? "" : "s")" }
        let hasFinal = goalMode == "level_completion" || goalMode == "contract_collection_level_completion"
        if hasFinal && (goalMode == "level_completion" || done >= needed) { return "Final mission not finished" }
        let noun = goalMode == "number_of_completions" ? "mission" : "Contract Piece"
        return "\(done) of \(needed) \(noun)\(needed == 1 ? "" : "s")"
    }
    var fraction: Double { complete ? 1 : needed > 0 ? Double(done) / Double(needed) : 0 }
}

/// What the installed mod offers.
public struct Description: Codable, Equatable, Sendable {
    public struct Option: Codable, Equatable, Sendable {
        public let kind: String
        public let choices: [String]
        public let min, max: Int
        public let `default`: SettingValue
        /// The game's own wording, for settings the app has none for.
        public var label, help: String?
        /// Special amounts that have a name. Some lie outside the range.
        public var named: [String: Int]?
        public init(kind: String, choices: [String] = [], min: Int = 0, max: Int = 0, default: SettingValue) {
            self.kind = kind; self.choices = choices; self.min = min; self.max = max; self.default = `default`
        }
    }
    public struct Level: Codable, Equatable, Sendable { public let key, name, group: String }
    public var options: [String: Option]
    public var levels: [Level]
    public var items: [String]
    public var defaults: Settings
    /// Whether the game can share deaths between players.
    public var sharedDeaths: Bool? = nil

    enum CodingKeys: String, CodingKey { case options, levels, items, defaults, sharedDeaths = "shared_deaths" }
}

public struct Game: Identifiable, Equatable, Sendable {
    public let id: UUID
    public let kind: GameKind
    /// The name this run uses on its game server.
    public let player: String
    public var name: String
    public let created: Date
    public var lastPlayed: Date?
    public let folder, gameFile: URL
    /// False when the game's files are damaged. It is still listed, never removed.
    public var isReadable: Bool
    /// Set in a run shared with others.
    public var room: RoomInfo?
    /// What a hint costs, in percent of the checks. Nil in runs from before this could be chosen, and in other people's rooms.
    public var hintPrice: Int?
    public var isShared: Bool { room != nil }
    /// A shared run whose game is created, but not its room.
    public var needsRoom: Bool { room?.room.isEmpty == true }

    var lastUsed: Date { lastPlayed ?? created }

    public init(id: UUID, kind: GameKind, player: String, name: String, created: Date, lastPlayed: Date?, folder: URL, gameFile: URL, isReadable: Bool, room: RoomInfo? = nil, hintPrice: Int? = nil) {
        self.id = id; self.kind = kind; self.player = player; self.name = name; self.created = created; self.lastPlayed = lastPlayed
        self.folder = folder; self.gameFile = gameFile; self.isReadable = isReadable; self.room = room; self.hintPrice = hintPrice
    }
}

/// The game's own files can't be read. Starting it would replace its progress with an empty game.
public struct DamagedGame: LocalizedError, Equatable, Sendable {
    public init() {}
    public var errorDescription: String? { "This game's files can't be read, so it wasn't started. They haven't been changed." }
}

/// An error whose text is written for the person using the app.
public struct SoloError: LocalizedError, Equatable, Sendable {
    public let message: String
    public init(_ message: String) { self.message = message }
    public var errorDescription: String? { message }
}
