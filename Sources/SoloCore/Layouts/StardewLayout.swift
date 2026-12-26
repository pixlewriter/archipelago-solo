import Foundation

enum StardewLayout {
    static let layout: GameLayout = GameLayout(sections: sections, hasMore: true, labels: [
        "random": "Surprise me", "community_center": "Community Center", "grandpa_evaluation": "Grandpa's evaluation",
        "bottom_of_the_mines": "Bottom of the Mines", "npcs": "Villagers", "starting_npcs": "Starting villagers",
        "board_qi": "Board and Mr. Qi", "board_qi_short": "Board and Mr. Qi, shorter", "board_qi_very_short": "Board and Mr. Qi, much shorter",
        "legend": "Catch the Legend", "allsanity": "Every check", "full_house": "Full house",
    ], summary: { s, _ in "Goal: \(layout.label(s["goal"]?.string ?? ""))" })

    private static let sections: [Section] = [
        Section(SectionID("Goal"), [
            Row(id: "name", label: "Name"),
            Row(id: "goal", label: "How to win"),
            Row(id: "farm_type", label: "Farm type"),
            Row(id: "exclude_ginger_island", label: "Leave out Ginger Island"),
        ]),
        Section(SectionID("Bundles"), [
            Row(id: "bundle_randomization", label: "Bundles"),
            Row(id: "bundle_price", label: "Bundle price"),
            Row(id: "bundle_per_room", label: "Bundles per room"),
        ]),
        Section(SectionID("Unlocks"), [
            Row(id: "season_randomization", label: "Seasons"),
            Row(id: "tool_progression", label: "Tools"),
            Row(id: "backpack_progression", label: "Backpack"),
            Row(id: "skill_progression", label: "Skills"),
            Row(id: "building_progression", label: "Buildings"),
            Row(id: "elevator_progression", label: "Mine elevator"),
            Row(id: "cropsanity", label: "Crops"),
        ]),
        Section(SectionID("Checks"), [
            Row(id: "fishsanity", label: "Fish"),
            Row(id: "museumsanity", label: "Museum"),
            Row(id: "friendsanity", label: "Friendship"),
            Row(id: "monstersanity", label: "Monsters"),
            Row(id: "cooksanity", label: "Cooking"),
            Row(id: "quest_locations", label: "Quests"),
            Row(id: "special_order_locations", label: "Special orders"),
            Row(id: "festival_locations", label: "Festivals"),
            Row(id: "arcade_machine_locations", label: "Arcade machines"),
        ]),
        Section(SectionID("Speed and money"), [
            Row(id: "starting_money", label: "Starting gold"),
            Row(id: "profit_margin", label: "Profit", help: "100 is the usual amount."),
            Row(id: "experience_multiplier", label: "Experience", help: "100 is the usual speed."),
            Row(id: "friendship_multiplier", label: "Friendship", help: "100 is the usual speed."),
            Row(id: "quick_start", label: "Quick start", help: "A few items to help you begin."),
        ]),
        Section(SectionID("Extras"), [
            Row(id: "trap_difficulty", label: "Traps"),
            Row(id: "movement_buff_number", label: "Speed boosts to find"),
            Row(id: "entrance_randomization", label: "Shuffle entrances"),
        ]),
    ]
}
