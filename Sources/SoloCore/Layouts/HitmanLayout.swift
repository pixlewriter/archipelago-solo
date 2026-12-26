import Foundation

public extension SectionID {
    static let missions = SectionID("Missions"), goal = SectionID("Goal"), unlocks = SectionID("Unlocks")
    static let complications = SectionID("Complications"), gear = SectionID("Gear"), dlc = SectionID("DLC packs")
}

enum HitmanLayout {
    static let layout: GameLayout = GameLayout(
        sections: sections, labels: labels, resetHelp: "Go back to the Freelancer-style settings",
        control: control, summary: summary,
        pickableItems: { $0.filter { !$0.hasPrefix("Level - ") && $0 != "Contract Piece" } })

    private static func control(_ id: String, _ option: Description.Option, _ settings: Settings, _ d: Description) -> Control? {
        switch id {
        case "missions": return .missions
        case "starting_location":
            var included = settings["missions"]?.list ?? []
            let current = settings[id]?.string ?? "random"
            if current != "random", !included.contains(current) { included.append(current) }
            return .picker([Choice("random", "Surprise me")] + d.levels.filter { included.contains($0.key) }.map { Choice($0.key, $0.name) })
        case "goal_level":
            return .picker(d.levels.map { Choice($0.key, $0.name + ($0.group == "s2_dlc" ? " (needs DLC)" : "")) })
        case "complications_weights": return .frequency(option.choices.map { Choice($0, complicationName($0)) })
        case "disable_annoying_locations": return .switches(option.choices.map { Choice($0, layout.label($0)) })
        default: return nil
        }
    }

    private static func summary(_ settings: Settings, _ d: Description) -> String {
        let missions = settings["missions"]?.list.count ?? 0
        let final = settings["goal_level"].flatMap { v in d.levels.first { $0.key == v.string }?.name } ?? "the final mission"
        let pieces = settings["goal_required_contract_pieces"]?.int ?? 0
        let collect = "collect \(pieces) Contract \(pieces == 1 ? "Piece" : "Pieces")"
        let goal = switch settings["goal_mode"]?.string {
        case "level_completion": "finish \(final)"
        case "contract_collection": collect
        case "contract_collection_level_completion": "\(collect), then finish \(final)"
        default: "complete \(settings["goal_amount"]?.int ?? 0)"
        }
        return "\(layout.label(settings["game_difficulty"]?.string ?? "")) · \(missions) mission\(missions == 1 ? "" : "s") · \(goal) to win"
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

    private static func on(_ key: String) -> @Sendable (Settings) -> Bool { { $0[key]?.bool == true } }
    private static func goal(_ modes: String...) -> @Sendable (Settings) -> Bool { { modes.contains($0["goal_mode"]?.string ?? "") } }
    private static let hunting: @Sendable (Settings) -> Bool = {
        $0["enable_itemsanity"]?.bool == true || $0["enable_disguisesanity"]?.bool == true
    }

    static let sections: [Section] = [
        Section(.missions, [
            Row(id: "name", label: "Name"),
            Row(id: "game_difficulty", label: "Difficulty", help: "Master allows one save per mission."),
            Row(id: "random_targets", label: "Random targets", help: "Replaces each mission's usual targets."),
            Row(id: "min_number_of_targets", label: "Fewest targets per mission", visible: on("random_targets")),
            Row(id: "max_number_of_targets", label: "Most targets per mission", visible: on("random_targets")),
            Row(id: "starting_location", label: "Starting mission", help: "The first mission you can play."),
            Row(id: "missions", label: "Included missions", help: "New York and Haven Island need DLC."),
        ]),
        Section(.goal, [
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
        Section(.unlocks, [
            Row(id: "completion_checks", label: "Completing missions"),
            Row(id: "enable_target_checks", label: "Killing targets"),
            Row(id: "enable_itemsanity", label: "Picking up new items"),
            Row(id: "split_itemsanity", label: "Count items separately on each map", visible: on("enable_itemsanity")),
            Row(id: "enable_disguisesanity", label: "Wearing new disguises"),
            Row(id: "max_sanity_checks_per_level", label: "Most item and disguise checks per mission", help: "0 means no limit.", visible: hunting),
            Row(id: "rating_checks", label: "Extra unlocks for ratings", help: "On every included mission."),
            Row(id: "disable_annoying_locations", label: "Skip annoying checks", visible: hunting),
        ]),
        Section(.complications, [
            Row(id: "random_complications", label: "Random complications", help: "Extra rules for each mission."),
            Row(id: "min_number_of_complications", label: "Fewest per mission", visible: on("random_complications")),
            Row(id: "max_number_of_complications", label: "Most per mission", visible: on("random_complications")),
            Row(id: "complications_weights", label: "How often each one appears", visible: on("random_complications")),
        ]),
        Section(.gear, [
            Row(id: "include_freelancer_items", label: "Freelancer gear"),
            Row(id: "include_sniper_assassin_weapons", label: "Sniper Assassin rifles"),
            Row(id: "item_packages", label: "Item packages", help: "One slot that brings all your unlocked gear of that type."),
            Row(id: "excluded_starting_items", label: "Always start with"),
            Row(id: "excluded_items", label: "Never include"),
            Row(id: "prioritized_filler", label: "Include first", help: "Used before other gear when there isn't room for everything."),
        ]),
        Section(.dlc, note: "Turn on only the packs you own.", [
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
