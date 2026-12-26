import Foundation

enum ShapezLayout {
    static let layout: GameLayout = GameLayout(sections: sections, hasMore: true, labels: [
        "vanilla": "Usual", "mam": "Finish a later level", "even_fasterer": "Upgrade everything to a tier",
        "efficiency_iii": "Efficiency III (256 blueprints per second)",
        "minimum_mam": "Lowest for a later level", "recommended_mam": "Recommended for a later level",
        "long_game_mam": "Long game, later level", "minimum_even_fasterer": "Lowest for upgrades",
        "recommended_even_fasterer": "Recommended for upgrades", "long_play_even_fasterer": "Long game, upgrades",
        "sphere_1": "Right at the start",
    ], optionLabels: ["goal": ["vanilla": "Finish level 26"]], summary: { s, _ in
        let amount = s["goal_amount"]?.int ?? 0
        return switch s["goal"]?.string {
        case "mam": "Finish level \(amount) to win"
        case "even_fasterer": "Upgrade everything to tier \(amount) to win"
        case "efficiency_iii": "Deliver 256 blueprints per second to win"
        default: "Finish level 26 to win"
        }
    })

    private static let sections: [Section] = [
        Section(SectionID("Goal"), [
            Row(id: "name", label: "Name"),
            Row(id: "goal", label: "How to win"),
            Row(id: "goal_amount", label: "Level or tier to reach", visible: { ["mam", "even_fasterer"].contains($0["goal"]?.string ?? "") }),
        ]),
        Section(SectionID("Requirements"), [
            Row(id: "randomize_level_requirements", label: "Random shapes for levels"),
            Row(id: "randomize_level_logic", label: "How level shapes are chosen", visible: { $0["randomize_level_requirements"]?.bool == true }),
            Row(id: "randomize_upgrade_requirements", label: "Random shapes for upgrades"),
            Row(id: "randomize_upgrade_logic", label: "How upgrade shapes are chosen", visible: { $0["randomize_upgrade_requirements"]?.bool == true }),
            Row(id: "required_shapes_multiplier", label: "How many shapes are needed", help: "10 is the usual amount, 20 is double."),
        ]),
        Section(SectionID("Checks"), [
            Row(id: "shapesanity_amount", label: "Single shapes to deliver", help: "Each one is a check."),
            Row(id: "include_achievements", label: "Achievements"),
        ]),
        Section(SectionID("Extras"), [
            Row(id: "traps_percentage", label: "Traps", help: "How many of the spare items are traps, in percent."),
            Row(id: "toolbar_shuffling", label: "Shuffle the toolbar"),
            Row(id: "lock_belt_and_extractor", label: "Start without belts and extractors", help: "Needs achievements turned on."),
            Row(id: "early_balancer_tunnel_and_trash", label: "Balancer, tunnel and trash early"),
        ]),
    ]
}
