import Foundation

public enum GameKind: String, Codable, CaseIterable, Sendable, Identifiable {
    case hitman, balatro, stardew, terraria, shapez
    public var id: String { rawValue }
}

/// Something the person still has to do inside the game.
public struct Step: Equatable, Sendable {
    public let text: String
    public let copy: String?
    public init(_ text: String, copy: String? = nil) { self.text = text; self.copy = copy }
}

/// Everything needed to open one game.
public struct Run: Equatable, Sendable {
    public let game: Game
    public let settings: Settings
    /// This run's own farm, world, save or profile.
    public let saves: URL
    public let isFirstTime: Bool
    public var player: String { game.player }
}

/// What the app needs to know about a game to list, set up, start and stop it.
public struct GameDefinition: Sendable {
    public let kind: GameKind
    public let title, letter, tagline: String
    /// In the order they must start.
    public let parts: [Part]
    public var hasPopups = false
    public var layout = GameLayout(sections: [])
    public var steps: @Sendable (Run) -> [Step] = { _ in [] }
    var isFirstTime: @Sendable (URL) -> Bool = { !FileManager.default.fileExists(atPath: $0.path) }

    /// The client goes first, so its last checks reach the server. Peacock goes last.
    var stopOrder: [Part] { [Part.client, .server, .patcher, .peacock].filter(parts.contains) }

    public static func of(_ k: GameKind) -> GameDefinition { all[k]! }

    private static let all: [GameKind: GameDefinition] = Dictionary(uniqueKeysWithValues: [
        GameDefinition(kind: .hitman, title: "HITMAN", letter: "H", tagline: "Missions, targets and gear",
                       parts: [.peacock, .server, .client, .patcher, .game], hasPopups: true, layout: HitmanLayout.layout,
                       steps: { _ in [Step("Go to Campaigns, then Archipelago.")] }),
        GameDefinition(kind: .balatro, title: "Balatro", letter: "B", tagline: "Jokers, vouchers and packs", parts: [.server, .game]),
        GameDefinition(kind: .stardew, title: "Stardew Valley", letter: "S", tagline: "Tools, seasons and buildings", parts: [.server, .game],
                       layout: StardewLayout.layout),
        GameDefinition(kind: .terraria, title: "Terraria", letter: "T", tagline: "Bosses and events", parts: [.server, .game],
                       layout: TerrariaLayout.layout),
        GameDefinition(kind: .shapez, title: "shapez", letter: "Z", tagline: "Buildings and upgrades", parts: [.server, .game],
                       layout: ShapezLayout.layout),
    ].map { ($0.kind, $0) })
}
