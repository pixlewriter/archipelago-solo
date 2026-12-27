import Foundation

/// What one item does.
public struct GuideItem: Codable, Equatable, Sendable, Identifiable {
    public let id: Int
    public let name, group, text: String
    /// What each copy gives, in order. Most items have none.
    public let steps: [String]
    /// Copies in the run. Nil when there is no run to look at, or only its creator knows.
    public let total: Int?
    public init(id: Int, name: String, group: String, text: String, steps: [String], total: Int?) {
        self.id = id; self.name = name; self.group = group; self.text = text; self.steps = steps; self.total = total
    }

    public func title(in game: GameKind) -> String { LogItem(item: name, source: "").title(in: game) }

    /// How many the player has, and what the next one gives.
    public func standing(have n: Int) -> String {
        guard let total else { return n == 0 ? "You don't have this yet." : steps.isEmpty && n == 1 ? "You have this." : "You have \(n)." }
        if n == 0, total == 0 { return "This isn't in your run." }
        if n >= total { return total <= 1 ? "You have this." : "You have all \(total)." }
        let now = total == 1 ? "You don't have this yet." : n == 0 ? "You don't have any yet." : "You have \(n) of \(total)."
        return n < steps.count ? "\(now) Next: \(steps[n])." : now
    }
}

public struct ItemGuide: Codable, Equatable, Sendable {
    public let items: [GuideItem]
    public init(items: [GuideItem]) { self.items = items }

    public subscript(_ name: String) -> GuideItem? { items.first { $0.name == name } }

    public var groups: [String] {
        let last = ["Other", "Traps"], all = Set(items.map(\.group))
        return all.subtracting(last).sorted() + last.filter(all.contains)
    }

    public func shown(_ search: String, group: String?, game: GameKind) -> [GuideItem] {
        let words = search.trimmingCharacters(in: .whitespaces)
        return items.map { ($0, $0.title(in: game)) }.filter { i, title in
            (group == nil || i.group == group) && (words.isEmpty || title.range(of: words, options: [.caseInsensitive, .diacriticInsensitive]) != nil)
        }.sorted { $0.1.localizedStandardCompare($1.1) == .orderedAscending }.map(\.0)
    }
}
