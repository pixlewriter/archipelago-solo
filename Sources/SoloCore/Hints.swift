import Foundation
import Observation

/// Something the player can ask a hint for.
public struct HintItem: Codable, Equatable, Sendable, Identifiable {
    public let id: Int
    public let name, group: String
    /// Copies in the run. Nil when only its creator knows.
    public let count: Int?
    public init(id: Int, name: String, group: String, count: Int?) { self.id = id; self.name = name; self.group = group; self.count = count }

    public func title(in game: GameKind) -> String { LogItem(item: name, source: "").title(in: game) }
}

/// Where one item is.
public struct Hint: Codable, Equatable, Hashable, Sendable {
    /// The item's number. Several hints can have the same one.
    public let id: Int
    public let item, place, from, to: String
    /// The item is this player's.
    public let mine, found: Bool
    public let kind: String
    public init(id: Int, item: String, place: String, from: String, to: String, mine: Bool, found: Bool, kind: String) {
        self.id = id; self.item = item; self.place = place; self.from = from; self.to = to; self.mine = mine; self.found = found; self.kind = kind
    }

    public func title(in game: GameKind) -> String { mine ? LogItem(item: item, source: "").title(in: game) : item }

    /// What to do there, in words.
    public var task: String {
        for (start, words) in [("Itempickup - ", "Pick up: "), ("Disguise - ", "Wear disguise: ")] where place.hasPrefix(start) {
            return words + place.dropFirst(start.count)
        }
        return place
    }
    public func whereabouts(me: String) -> String { from == me ? task : "\(from)'s game: \(task)" }

    fileprivate var spot: [String] { [from, place, "\(id)"] }
}

/// What a hint costs, as a share of the run's checks. Archipelago counts in whole percents.
public enum HintPrice {
    public static let usual = 10
    static let choices = [0, 2, 5, 10, 20]

    /// The choices, and the run's own price if that is another one.
    public static func offered(with now: Int) -> [Int] { Set(choices + [now]).sorted() }
    /// The same sum as the game server's.
    static func cost(_ percent: Int, of total: Int) -> Int { percent == 0 ? 0 : max(1, Int(Double(percent) * 0.01 * Double(total))) }

    /// Before a run is created nobody knows how many checks it has.
    public static func label(_ percent: Int, of total: Int?) -> String {
        if percent == 0 { return "Free" }
        guard let total, total > 0 else { return "\(percent)% of checks" + (percent == usual ? " (usual)" : "") }
        let cost = cost(percent, of: total)
        return "\(percent)% \u{00B7} \(cost) check\(cost == 1 ? "" : "s")"
    }
}

/// What the player has and what the next hint costs. The server decides all of it.
public struct HintState: Codable, Equatable, Sendable {
    public let points, cost, each: Int
    /// The price as a share of the run's checks, and how many of those there are.
    public var percent, total: Int?
    /// Copies received, by item number.
    public let have: [String: Int]
    public let list: [Hint]
    public init(points: Int, cost: Int, each: Int, have: [String: Int], list: [Hint]) {
        self.points = points; self.cost = cost; self.each = each; self.have = have; self.list = list
    }

    /// Hints the player can pay for now.
    public var ready: Int { cost == 0 ? 1 : max(0, points / cost) }
    public var checksLeft: Int { ready > 0 || each <= 0 ? 0 : (cost - points + each - 1) / each }
    public var fraction: Double { cost == 0 ? 1 : min(1, max(0, Double(points) / Double(cost))) }

    public var toFind: [Hint] { list.filter { $0.mine && !$0.found } }
    public var friends: [Hint] { list.filter { !$0.mine && !$0.found } }
    public var found: [Hint] { list.filter(\.found) }

    public func openHints(_ i: HintItem) -> Int { toFind.count { $0.id == i.id } }
    private func left(_ i: HintItem) -> Int? { i.count.map { $0 - (have["\(i.id)"] ?? 0) } }
    public func needs(_ i: HintItem) -> Bool { left(i).map { $0 > 0 } ?? true }
    /// Every copy that is left has a hint already.
    public func isWaiting(_ i: HintItem) -> Bool { left(i).map { openHints(i) >= max(1, $0) } ?? false }
}

public struct HintList: Codable, Equatable, Sendable {
    public let items: [HintItem]
    /// Whether the items are the run's own, or simply all of the game's.
    public let known: Bool
    public init(items: [HintItem], known: Bool) { self.items = items; self.known = known }

    public func groups(state: HintState) -> [String] {
        let all = Set(items.filter(state.needs).map(\.group))
        return all.subtracting(["Other"]).sorted() + (all.contains("Other") ? ["Other"] : [])
    }

    public func shown(_ search: String, group: String?, state: HintState, game: GameKind) -> [HintItem] {
        let words = search.trimmingCharacters(in: .whitespaces)
        return items.map { ($0, $0.title(in: game)) }.filter { i, title in
            state.needs(i) && (group == nil || i.group == group)
                && (words.isEmpty || title.range(of: words, options: [.caseInsensitive, .diacriticInsensitive]) != nil)
        }.sorted { $0.1.localizedStandardCompare($1.1) == .orderedAscending }.map(\.0)
    }
}

/// The lines about hints in the log of whatever listens for them.
struct HintLog {
    struct Answer: Decodable, Equatable { let asked: Int, answer: String }
    /// The last line about hints. The ones before it are out of date, and a long run has many, so they aren't decoded.
    private(set) var line = ""
    private(set) var answers: [Answer] = []

    private struct Words: Decodable { var hints: HintState? }
    var state: HintState? { (try? JSONDecoder().decode(Words.self, from: Data(line.utf8)))?.hints }

    init(_ text: String) {
        guard let end = text.lastIndex(of: "\n") else { return }  // the last line may still be half written
        var last: Substring.UTF8View?
        for l in text[..<end].utf8.split(separator: UInt8(ascii: "\n")) {
            if l.starts(with: "{\"hints\"".utf8) { last = l }
            else if l.starts(with: "{\"asked\"".utf8), let a = try? JSONDecoder().decode(Answer.self, from: Data(l)) { answers.append(a) }
        }
        line = last.map { String(Substring($0)) } ?? ""
    }
}

/// Hints for the run being played: what is known, and the one request that may be waiting.
@MainActor @Observable public final class HintBoard {
    public private(set) var state: HintState?
    public private(set) var list: HintList?
    /// The items couldn't be read, so there is nothing to choose from.
    public private(set) var listFailed = false
    public private(set) var asking: HintItem?
    /// Why the last request gave no hint.
    public private(set) var notice: String?
    /// Counts up with each new hint, so the screen can close the list.
    public private(set) var successes = 0

    private var line = ""
    private var answers = 0
    private var asked = Date.distantPast
    private var before: Set<[String]> = []
    private var new: Set<[String]> = []
    private static let away = "Not connected right now. No points were used."
    private static let dropped = "The connection dropped. Check your hints before asking again."

    public init() {}

    public func clear() { line = ""; state = nil; list = nil; listFailed = false; asking = nil; notice = nil; answers = 0; before = []; new = [] }
    public func setList(_ l: HintList?) {
        if let l, list != l { list = l }
        listFailed = list == nil
    }
    public func dismissNotice() { notice = nil }
    public func isNew(_ h: Hint) -> Bool { new.contains(h.spot) }

    public func read(_ text: String, now: Date = .now) {
        let log = HintLog(text)
        if line != log.line { line = log.line; state = log.state }
        if let item = asking {
            // An answer to an earlier request can still come in.
            if let a = log.answers.dropFirst(answers).last(where: { $0.asked == item.id }) { finish(item, a.answer) }
            else if log.answers.count < answers || now.timeIntervalSince(asked) > 15 { asking = nil; notice = Self.dropped }
        }
        answers = log.answers.count
    }

    /// `send` passes the request on, and says whether there was anywhere to send it.
    public func ask(_ item: HintItem, now: Date = .now, send: () async -> Bool) async {
        guard asking == nil else { return }
        asking = item; asked = now; notice = nil
        before = Set((state?.toFind ?? []).map(\.spot))
        if await !send(), asking == item { asking = nil; notice = Self.away }
    }

    private func finish(_ item: HintItem, _ answer: String) {
        asking = nil
        switch answer {
        case "new":
            new = Set((state?.toFind ?? []).filter { $0.id == item.id }.map(\.spot)).subtracting(before)
            successes += 1
        case "nothing": notice = "That item isn't left to find in this run. No points were used."
        case "already": notice = "You already have a hint for this, and there are no more to find. No points were used."
        case "busy": notice = "Still waiting for the answer to your last request. Try again in a moment."
        case "poor":
            let more = max(1, (state?.cost ?? 0) - (state?.points ?? 0))
            notice = "You need \(more) more point\(more == 1 ? "" : "s")."
        case "away": notice = Self.away
        default: notice = Self.dropped
        }
    }
}
