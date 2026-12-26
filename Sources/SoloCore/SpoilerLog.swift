import Foundation

/// Everything in a run: what each place gives, and an order that finishes it.
public struct SpoilerLog: Codable, Equatable, Sendable {
    public struct Place: Codable, Equatable, Sendable {
        public let place, item: String
        /// "key", "useful", "trap" or empty.
        public let kind: String
        public let found: Bool
        public init(place: String, item: String, kind: String, found: Bool) {
            self.place = place; self.item = item; self.kind = kind; self.found = found
        }
        public var log: LogItem { LogItem(item: item, source: place, kind: kind) }
    }
    public struct Step: Codable, Equatable, Sendable {
        /// Empty for items the run starts with.
        public let place, item, kind: String
        public init(place: String, item: String, kind: String) { self.place = place; self.item = item; self.kind = kind }
        public var log: LogItem { LogItem(item: item, source: place, kind: kind) }
    }
    public struct Setting: Codable, Equatable, Sendable {
        public let name, value: String
        public init(name: String, value: String) { self.name = name; self.value = value }
    }
    /// A part only some games have, such as Stardew Valley's bundles.
    public struct Part: Codable, Equatable, Sendable {
        public let title: String
        public let lines: [String]
        public init(title: String, lines: [String]) { self.title = title; self.lines = lines }
    }

    public let starting: [String]
    public let places: [Place]
    public let steps: [[Step]]
    public let settings: [Setting]
    public let more: [Part]

    public init(starting: [String], places: [Place], steps: [[Step]], settings: [Setting], more: [Part]) {
        self.starting = starting; self.places = places; self.steps = steps; self.settings = settings; self.more = more
    }

    /// Every word has to appear in the place or the item, as they are shown.
    public func places(matching search: String, onlyLeft: Bool, onlyKey: Bool, in game: GameKind) -> [Place] {
        let words = search.split(whereSeparator: \.isWhitespace)
        return places.filter { p in
            guard !(onlyLeft && p.found), !(onlyKey && p.kind != "key") else { return false }
            let text = "\(p.log.title(in: game)) \(p.log.origin(in: game))"
            return words.allSatisfy { text.localizedCaseInsensitiveContains($0) }
        }
    }
}
