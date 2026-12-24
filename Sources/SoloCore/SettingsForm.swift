import Foundation
import Observation

public enum SectionID: String, CaseIterable, Identifiable, Sendable {
    case missions = "Missions", goal = "Goal", unlocks = "Unlocks", complications = "Complications", gear = "Gear", dlc = "DLC packs"
    public var id: String { rawValue }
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

@MainActor @Observable public final class SettingsForm {
    public var name = "My new run"
    public var settings: Settings { didSet { if settings != oldValue { creationError = nil; check() } } }
    public private(set) var problems: [Problem] = []
    public private(set) var isChecking = false
    public private(set) var isCreating = false
    public private(set) var creationError: String?
    public let unknownOptions: [String]
    public let pickableItems: [String]
    public let levels: [Description.Level]

    private let description: Description
    private let helper: Helper
    @ObservationIgnored private var revision = 0

    public init(description: Description, last: Settings?, helper: Helper) {
        self.description = description
        self.helper = helper
        levels = description.levels
        pickableItems = description.items.filter { !$0.hasPrefix("Level - ") && $0 != "Contract Piece" }
        let known = Set(Self.layout.flatMap { $0.1.map(\.id) })
        unknownOptions = description.options.keys.filter { !known.contains($0) }.sorted()
        settings = Self.cleaned(last ?? [:], description: description, known: known)
        check()
    }

    public var canPlay: Bool { problems.isEmpty && !isChecking }

    public func reset() {
        settings = Self.cleaned([:], description: description, known: Set(settings.keys))
    }

    public func problems(in section: SectionID) -> [Problem] { problems.filter { $0.section == section.rawValue } }

    /// Creates the game, or returns nil and sets `creationError`. A second press while creating does nothing.
    public func create(in store: GameStore) async -> Game? {
        guard canPlay, !isCreating else { return nil }
        isCreating = true
        creationError = nil
        defer { isCreating = false }
        do { return try await store.create(name: name, settings: settings) } catch {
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
            do { found = try await helper.validate(checked) } catch {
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
            case ("range", .int(let v)?) where v >= option.min && v <= option.max: out[key] = .int(v)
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

    func allFields(in section: SectionID) -> [Field] {
        let rows = Self.layout.first { $0.0 == section }?.1 ?? []
        return rows.compactMap { row in
            if row.id == "name" { return Field(id: "name", label: row.label, help: nil, control: .text, visible: row.visible) }
            guard let option = description.options[row.id] else { return nil }
            return Field(id: row.id, label: row.label, help: row.help, control: control(row.id, option), visible: row.visible)
        }
    }

    private func control(_ id: String, _ option: Description.Option) -> Control {
        func choices(_ label: (String) -> String) -> [Choice] { option.choices.map { Choice($0, label($0)) } }
        switch id {
        case "missions": return .missions
        case "starting_location":
            var included = settings["missions"]?.list ?? []
            let current = settings[id]?.string ?? "random"
            if current != "random", !included.contains(current) { included.append(current) }
            return .picker([Choice("random", "Surprise me")] + levels.filter { included.contains($0.key) }.map { Choice($0.key, $0.name) })
        case "goal_level":
            return .picker(levels.map { Choice($0.key, $0.name + ($0.group == "s2_dlc" ? " (needs DLC)" : "")) })
        case "complications_weights": return .frequency(choices(Self.complicationName))
        case "disable_annoying_locations": return .switches(choices(Self.label))
        default: break
        }
        switch option.kind {
        case "toggle": return .toggle
        case "range": return .number(option.min...option.max)
        case "items": return .items
        case "set": return .set(choices(Self.label))
        case "counter": return .switches(choices(Self.label))
        default: return .picker(choices(Self.label))
        }
    }

    public var summary: String {
        let missions = settings["missions"]?.list.count ?? 0
        let final = settings["goal_level"].flatMap { v in levels.first { $0.key == v.string }?.name } ?? "the final mission"
        let pieces = settings["goal_required_contract_pieces"]?.int ?? 0
        let collect = "collect \(pieces) Contract \(pieces == 1 ? "Piece" : "Pieces")"
        let goal = switch settings["goal_mode"]?.string {
        case "level_completion": "finish \(final)"
        case "contract_collection": collect
        case "contract_collection_level_completion": "\(collect), then finish \(final)"
        default: "complete \(settings["goal_amount"]?.int ?? 0)"
        }
        return "\(Self.label(settings["game_difficulty"]?.string ?? "")) · \(missions) mission\(missions == 1 ? "" : "s") · \(goal) to win"
    }

    public static func label(_ value: String) -> String {
        labels[value] ?? value.replacingOccurrences(of: "_", with: " ").capitalizedFirst
    }

    private static func complicationName(_ key: String) -> String {
        switch key {
        case "Do Not get Spotted": "Do Not Get Spotted"
        case "No Balistic Kills": "No Ballistic Kills"
        case "5 min Timer": "5-Minute Timer"
        case "3 min Timer": "3-Minute Timer"
        case "If Recorded by Camera, finish in 2 min": "If Recorded by a Camera, Finish in 2 Minutes"
        default: key
        }
    }

    private static let labels: [String: String] = [
        "level_completion": "Finish one final mission",
        "contract_collection": "Collect Contract Pieces",
        "contract_collection_level_completion": "Collect Contract Pieces, then finish a final mission",
        "number_of_completions": "Complete a number of missions",
        "silent_assassin": "Silent Assassin", "suit_only": "Suit Only",
        "silent_assassin_suit_only": "Silent Assassin, Suit Only", "sniper_assassin": "Sniper Assassin",
        "sa": "Silent Assassin", "so": "Suit Only", "saso": "Silent Assassin, Suit Only", "sna": "Sniper Assassin",
        "off": "Off", "in_inventory": "Have them from the start", "in_itempool": "Find them as unlocks",
        "keep": "Count as normal", "exclude": "Only give extras", "remove": "Leave out",
        "skip_locations_with_wait_time": "Waiting for someone to do something",
        "skip_locations_with_extra_steps": "Several steps to get the item",
        "skip_locations_carried_by_npcs": "Items carried by other people",
        "skip_locations_requiring_other_items": "Items that need another item first",
        "skip_buried_locations": "Buried items",
    ]

    // MARK: Layout

    private struct Row: Sendable {
        let id, label: String
        var help: String?
        var visible: @Sendable (Settings) -> Bool = { _ in true }
    }

    private static func on(_ key: String) -> @Sendable (Settings) -> Bool { { $0[key]?.bool == true } }
    private static func goal(_ modes: String...) -> @Sendable (Settings) -> Bool { { modes.contains($0["goal_mode"]?.string ?? "") } }
    private static let hunting: @Sendable (Settings) -> Bool = {
        $0["enable_itemsanity"]?.bool == true || $0["enable_disguisesanity"]?.bool == true
    }

    private static let layout: [(SectionID, [Row])] = [
        (.missions, [
            Row(id: "name", label: "Name"),
            Row(id: "game_difficulty", label: "Difficulty", help: "Master allows one save per mission."),
            Row(id: "random_targets", label: "Random targets", help: "Replaces each mission's usual targets."),
            Row(id: "min_number_of_targets", label: "Fewest targets per mission", visible: on("random_targets")),
            Row(id: "max_number_of_targets", label: "Most targets per mission", visible: on("random_targets")),
            Row(id: "starting_location", label: "Starting mission", help: "The first mission you can play."),
            Row(id: "missions", label: "Included missions", help: "New York and Haven Island need DLC."),
        ]),
        (.goal, [
            Row(id: "goal_mode", label: "How to win"),
            Row(id: "goal_amount", label: "Missions to complete", visible: goal("number_of_completions")),
            Row(id: "goal_required_contract_pieces", label: "Contract Pieces needed",
                visible: goal("contract_collection", "contract_collection_level_completion")),
            Row(id: "goal_additional_contract_pieces", label: "Spare Contract Pieces", help: "Extra pieces, so you don't have to find every one.",
                visible: goal("contract_collection", "contract_collection_level_completion")),
            Row(id: "goal_level", label: "Final mission", visible: goal("level_completion", "contract_collection_level_completion")),
            Row(id: "goal_rating", label: "Rating needed",
                visible: goal("level_completion", "contract_collection_level_completion", "number_of_completions")),
            Row(id: "remove_goal_level_locations", label: "Item and disguise checks in the final mission",
                visible: goal("level_completion", "contract_collection_level_completion")),
        ]),
        (.unlocks, [
            Row(id: "completion_checks", label: "Completing missions"),
            Row(id: "enable_target_checks", label: "Killing targets"),
            Row(id: "enable_itemsanity", label: "Picking up new items"),
            Row(id: "split_itemsanity", label: "Count items separately on each map", visible: on("enable_itemsanity")),
            Row(id: "enable_disguisesanity", label: "Wearing new disguises"),
            Row(id: "max_sanity_checks_per_level", label: "Most item and disguise checks per mission", help: "0 means no limit.", visible: hunting),
            Row(id: "rating_checks", label: "Extra unlocks for ratings", help: "On every included mission."),
            Row(id: "disable_annoying_locations", label: "Skip annoying checks", visible: hunting),
        ]),
        (.complications, [
            Row(id: "random_complications", label: "Random complications", help: "Extra rules for each mission."),
            Row(id: "min_number_of_complications", label: "Fewest per mission", visible: on("random_complications")),
            Row(id: "max_number_of_complications", label: "Most per mission", visible: on("random_complications")),
            Row(id: "complications_weights", label: "How often each one appears", visible: on("random_complications")),
        ]),
        (.gear, [
            Row(id: "include_freelancer_items", label: "Freelancer gear"),
            Row(id: "include_sniper_assassin_weapons", label: "Sniper Assassin rifles"),
            Row(id: "item_packages", label: "Item packages", help: "One slot that brings all your unlocked gear of that type."),
            Row(id: "excluded_starting_items", label: "Always start with"),
            Row(id: "excluded_items", label: "Never include"),
            Row(id: "prioritized_filler", label: "Include first", help: "Used before other gear when there isn't room for everything."),
        ]),
        (.dlc, [
            Row(id: "include_deluxe_items", label: "Deluxe Pack"),
            Row(id: "include_h2_expansion_items", label: "HITMAN 2 Expansion Pack"),
            Row(id: "include_sins_items", label: "Seven Deadly Sins"),
            Row(id: "include_street_art_items", label: "Street Art Pack"),
            Row(id: "include_makeshift_items", label: "Makeshift Pack"),
            Row(id: "include_trinity_items", label: "Trinity Pack"),
            Row(id: "include_splitter_items", label: "Splitter Pack"),
            Row(id: "include_disruptor_items", label: "Disruptor Pack"),
            Row(id: "include_undying_items", label: "Undying Pack"),
            Row(id: "include_drop_items", label: "Drop Pack"),
            Row(id: "include_banker_items", label: "Banker Pack"),
            Row(id: "include_bruce_lee_items", label: "Bruce Lee Pack"),
            Row(id: "include_eminem_items", label: "Eminem vs. Slim Shady Pack"),
            Row(id: "include_jovovich_items", label: "Patient Zero Requiem Pack"),
        ]),
    ]
}

private extension String {
    var capitalizedFirst: String { prefix(1).uppercased() + dropFirst() }
}
