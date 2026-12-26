import Foundation
import Observation

/// One item the player received, and what earned it.
public struct LogItem: Codable, Equatable, Sendable {
    public let item, source: String
    /// "key", "useful", "trap" or empty.
    public var kind = ""

    public init(item: String, source: String, kind: String = "") { self.item = item; self.source = source; self.kind = kind }

    /// HITMAN's names start with a category. The other games' read well as they are.
    public func title(in game: GameKind) -> String {
        guard game == .hitman, let dash = item.range(of: " - ") else { return item }
        let name = String(item[dash.upperBound...])
        return item.hasPrefix("Level - ") ? "New mission: \(name)" : name
    }

    public func origin(in game: GameKind) -> String {
        guard game == .hitman else { return source }
        if source.hasPrefix("From "), let colon = source.range(of: ": ") {
            return source[..<colon.upperBound] + LogItem(item: item, source: String(source[colon.upperBound...])).origin(in: game)
        }
        for (start, words) in [("Itempickup - ", "Picked up: "), ("Disguise - ", "Wore disguise: ")] where source.hasPrefix(start) {
            return words + source.dropFirst(start.count)
        }
        return source
    }
}

/// What the run's files say was received, oldest first.
public struct Received: Codable, Equatable, Sendable {
    public let items: [LogItem]
    /// The kind of every item in the run, by name.
    public let kinds: [String: String]
    public init(items: [LogItem], kinds: [String: String]) { self.items = items; self.kinds = kinds }
}

/// Reads the game server's own log. It starts empty each time the server does.
struct ServerLog {
    private(set) var connected = false
    private(set) var items: [LogItem] = []

    init(_ text: String, player: String) {
        var links = 0
        let sent = "(Team #1) \(player) sent ", to = " to \(player) ("
        for line in text.split(whereSeparator: \.isNewline) {
            if line.hasPrefix(sent) {
                // The last line may still be half written.
                guard line.hasSuffix(")"), let middle = line.range(of: to) else { continue }
                items.append(LogItem(item: String(line[line.index(line.startIndex, offsetBy: sent.count)..<middle.lowerBound]),
                                     source: String(line[middle.upperBound...].dropLast())))
            } else if line.hasPrefix("Notice (all): \(player) (Team #1) ") {
                // The item popups listen too, but as "viewing".
                if line.contains(" (Team #1) playing "), line.contains(" has joined.") { links += 1 }
                if line.contains(" (Team #1) has left the game.") { links = max(0, links - 1) }
            }
        }
        connected = links > 0
    }
}

/// Whether the game being played is connected, and everything it has received.
@MainActor @Observable public final class RunFeed {
    public private(set) var connected = false
    public private(set) var items: [LogItem] = []
    private var saved = Received(items: [], kinds: [:])
    private var live: [LogItem] = []
    /// How the connection to a shared run's room is doing. Nil in solo runs.
    public private(set) var room: RoomStatus?
    /// Checks the room hasn't confirmed yet.
    public private(set) var unsent = 0
    /// Checks can't be written to disk, so they are only kept while the relay runs.
    public private(set) var isUnsaved = false

    public init() {}

    public func clear() {
        connected = false; items = []; live = []; room = nil; unsent = 0; isUnsaved = false
        saved = Received(items: [], kinds: [:])
    }

    public func setSaved(_ r: Received) { saved = r; join() }

    public func read(_ log: URL, player: String, serverIsRunning: Bool, shared: Bool = false) {
        guard serverIsRunning, let data = try? Data(contentsOf: log) else {
            if connected { connected = false }
            return
        }
        if shared {
            let now = RelayLog(String(decoding: data, as: UTF8.self), player: player)
            if connected != now.playing { connected = now.playing }
            if room != now.room { room = now.room }
            if unsent != now.unsent { unsent = now.unsent }
            if isUnsaved != now.unsaved { isUnsaved = now.unsaved }
            if live != now.items { live = now.items; join() }
            return
        }
        let now = ServerLog(String(decoding: data, as: UTF8.self), player: player)
        if connected != now.connected { connected = now.connected }
        if live != now.items { live = now.items; join() }
    }

    /// The server saves about once a minute, so its log is ahead of the run's files.
    /// Each source gives its item only once.
    private func join() {
        if room != nil {  // the relay lists every item each time, in the room's order
            let all = live.count >= saved.items.count ? live : saved.items
            if all != items { items = all }
            return
        }
        let known = Set(saved.items.map(\.source))
        let all = saved.items + live.filter { !known.contains($0.source) }
            .map { LogItem(item: $0.item, source: $0.source, kind: saved.kinds[$0.item] ?? "") }
        if all != items { items = all }
    }
}
