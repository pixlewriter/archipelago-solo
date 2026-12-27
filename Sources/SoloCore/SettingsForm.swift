import Foundation
import Observation

public struct SectionID: Hashable, Identifiable, Sendable {
    public let rawValue: String
    public init(_ name: String) { rawValue = name }
    public var id: String { rawValue }
    public static let more = SectionID("More settings")
    public static let players = SectionID("Players")
}

public struct Choice: Equatable, Sendable, Identifiable {
    public let value, label: String
    public var id: String { value }
    init(_ value: String, _ label: String) { self.value = value; self.label = label }
}

public enum Control: Sendable {
    case text, toggle, missions, items
    case picker([Choice])
    case number(ClosedRange<Int>)
    /// A number with named amounts to pick from. Some of those may lie outside the range.
    case namedNumber(ClosedRange<Int>, [Choice])
    /// Never / Normal / Often for each choice.
    case frequency([Choice])
    /// On/off for each choice, stored as weights 1 and 0.
    case switches([Choice])
    /// Any of the choices, stored as a list.
    case set([Choice])
}

public struct Field: Identifiable, Sendable {
    public let id, label: String
    public let help: String?
    public let control: Control
    public let visible: @Sendable (Settings) -> Bool
}

/// One setting's place on the screen.
struct Row: Sendable {
    let id, label: String
    var help: String?
    var visible: @Sendable (Settings) -> Bool = { _ in true }
}

struct Section: Sendable {
    let id: SectionID
    let note: String?
    let rows: [Row]
    init(_ id: SectionID, note: String? = nil, _ rows: [Row]) { self.id = id; self.note = note; self.rows = rows }
}

/// How one game's settings are arranged and worded.
public struct GameLayout: Sendable {
    let sections: [Section]
    /// Lists every setting the sections don't name under More settings.
    var hasMore = false
    var labels: [String: String] = [:]
    /// Wording for one setting's choices, used before `labels`.
    var optionLabels: [String: [String: String]] = [:]
    public var resetHelp = "Go back to the usual settings"
    /// A special control for a setting, or nil for the usual one.
    var control: @Sendable (String, Description.Option, Settings, Description) -> Control? = { _, _, _, _ in nil }
    var summary: @Sendable (Settings, Description) -> String = { _, _ in "" }
    var pickableItems: @Sendable ([String]) -> [String] = { $0 }

    public func label(_ value: String) -> String {
        labels[value] ?? value.replacingOccurrences(of: "_", with: " ").capitalizedFirst
    }
}

private extension String {
    var capitalizedFirst: String { prefix(1).uppercased() + dropFirst() }
}

@MainActor @Observable public final class SettingsForm {
    public var name = "My new run"
    /// What a hint costs, in percent of the run's checks. Archipelago's setting, not the game's.
    public var hintPrice: Int
    public var settings: Settings { didSet { if settings != oldValue { creationError = nil; check() } } }
    public private(set) var problems: [Problem] = []
    public private(set) var isChecking = false
    public private(set) var isCreating = false
    public private(set) var creationError: String?
    public let unknownOptions: [String]
    public let pickableItems: [String]
    public let levels: [Description.Level]

    public let game: GameKind
    public var sections: [SectionID] { layout.sections.map(\.id) + (more.isEmpty ? [] : [.more]) + [.players] }
    public let setup: SharedSetup
    public var layout: GameLayout { GameDefinition.of(game).layout }

    private let more: [Row]
    private let description: Description
    private let helper: Helper
    @ObservationIgnored private var revision = 0

    public init(game: GameKind, description: Description, last: Settings?, helper: Helper, playerName: String = "", hintPrice: Int = HintPrice.usual) {
        self.hintPrice = hintPrice
        setup = SharedSetup(name: playerName, canShareDeaths: description.sharedDeaths == true, helper: helper)
        self.game = game
        self.description = description
        self.helper = helper
        levels = description.levels
        let layout = GameDefinition.of(game).layout
        pickableItems = layout.pickableItems(description.items)
        let named = Set(layout.sections.flatMap { $0.rows.map(\.id) })
        more = !layout.hasMore ? [] : description.options.filter { !named.contains($0.key) }
            .map { Row(id: $0, label: $1.label ?? layout.label($0), help: $1.help?.isEmpty == false ? $1.help : nil) }
            .sorted { $0.label.localizedStandardCompare($1.label) == .orderedAscending }
        let known = named.union(more.map(\.id))
        unknownOptions = description.options.keys.filter { !known.contains($0) }.sorted()
        settings = Self.cleaned(last ?? [:], description: description, known: known)
        check()
    }

    var player: OwnPlayer { var p = setup.player; p.hintPrice = hintPrice; return p }
    public var canPlay: Bool { problems.isEmpty && !isChecking && setupProblem == nil }
    private var setupProblem: Problem? { setup.withFriends ? setup.problem.map { Problem(section: SectionID.players.rawValue, message: $0) } : nil }

    public func reset() {
        hintPrice = HintPrice.usual
        settings = Self.cleaned([:], description: description, known: Set(settings.keys))
    }

    public func problems(in section: SectionID) -> [Problem] { (problems + [setupProblem].compactMap(\.self)).filter { $0.section == section.rawValue } }

    /// Creates the game, or returns nil and sets `creationError`. A second press while creating does nothing.
    public func create(in store: GameStore) async -> Game? {
        guard canPlay, !isCreating else { return nil }
        isCreating = true
        creationError = nil
        defer { isCreating = false }
        do {
            guard setup.withFriends else { return try await store.create(name: name, kind: game, settings: settings, hintPrice: hintPrice) }
            return try await store.createShared(name: name, kind: game, settings: settings, player: player, friends: setup.friends.map(\.file))
        } catch {
            creationError = error.localizedDescription
            return nil
        }
    }

    // MARK: Checking

    private func check() {
        revision += 1
        let mine = revision, checked = settings
        isChecking = true
        Task {
            try? await Task.sleep(for: .milliseconds(250))
            guard mine == revision else { return }
            let found: [Problem]
            do { found = try await helper.validate(checked, game: game) } catch {
                found = [Problem(section: "", message: "The settings couldn't be checked. \(error.localizedDescription)")]
            }
            guard mine == revision else { return }
            problems = found
            isChecking = false
        }
    }

    /// Keeps saved values the installed mod still accepts, and uses the default for the rest.
    private static func cleaned(_ saved: Settings, description d: Description, known: Set<String>) -> Settings {
        var out = Settings()
        let items = Set(d.items)
        for (key, option) in d.options where known.contains(key) {
            let fallback = d.defaults[key] ?? option.default
            switch (option.kind, saved[key]) {
            case ("toggle", .bool(let v)?): out[key] = .bool(v)
            case ("choice", .string(let v)?) where option.choices.contains(v): out[key] = .string(v)
            case ("range", .int(let v)?) where v >= option.min && v <= option.max || option.named?.values.contains(v) == true: out[key] = .int(v)
            case ("set", .list(let v)?): out[key] = .list(v.filter(option.choices.contains))
            case ("items", .list(let v)?): out[key] = .list(v.filter(items.contains))
            case ("counter", .weights(let v)?):
                out[key] = .weights(fallback.weights.merging(v.filter { option.choices.contains($0.key) }) { $1 })
            default: out[key] = fallback
            }
        }
        return out
    }

    // MARK: Fields

    public func fields(in section: SectionID) -> [Field] { allFields(in: section).filter { $0.visible(settings) } }

    public func note(in section: SectionID) -> String? { layout.sections.first { $0.id == section }?.note }

    func allFields(in section: SectionID) -> [Field] {
        let rows = section == .more ? more : layout.sections.first { $0.id == section }?.rows ?? []
        return rows.compactMap { row in
            if row.id == "name" { return Field(id: "name", label: row.label, help: nil, control: .text, visible: row.visible) }
            guard let option = description.options[row.id] else { return nil }
            return Field(id: row.id, label: row.label, help: row.help, control: control(row.id, option), visible: row.visible)
        }
    }

    private func control(_ id: String, _ option: Description.Option) -> Control {
        if let special = layout.control(id, option, settings, description) { return special }
        let choices = option.choices.map { Choice($0, layout.optionLabels[id]?[$0] ?? layout.label($0)) }
        switch option.kind {
        case "toggle": return .toggle
        case "range" where option.named?.isEmpty == false:
            let names = (option.named ?? [:]).sorted { ($0.value, $0.key) < ($1.value, $1.key) }
            return .namedNumber(option.min...option.max, names.map { Choice("\($0.value)", layout.label($0.key)) })
        case "range": return .number(option.min...option.max)
        case "items": return .items
        case "set": return .set(choices)
        case "counter": return .switches(choices)
        default: return .picker(choices)
        }
    }

    public var summary: String { layout.summary(settings, description) }
}
