import Foundation

enum TerrariaLayout {
    static let layout: GameLayout = GameLayout(sections: sections, hasMore: true, labels: [
        "mechanical_bosses": "Mechanical bosses", "empress_of_light": "Empress of Light", "lunatic_cultist": "Lunatic Cultist",
        "moon_lord": "Moon Lord", "zenith": "Craft the Zenith",
    ], summary: { s, _ in
        let goal = s["goal"]?.string ?? ""
        return goal == "zenith" ? "Craft the Zenith to win" : "Beat \(goal == "mechanical_bosses" ? "the mechanical bosses" : layout.label(goal)) to win"
    })

    private static let sections: [Section] = [
        Section(SectionID("Goal"), [
            Row(id: "name", label: "Name"),
            Row(id: "goal", label: "How to win", help: "Nothing after the goal is included."),
        ]),
        Section(SectionID("Checks"), [
            Row(id: "early_achievements", label: "Early achievements", help: "Before Hardmode."),
            Row(id: "normal_achievements", label: "Normal achievements"),
            Row(id: "grindy_achievements", label: "Grindy achievements"),
            Row(id: "fishing_achievements", label: "Fishing quests"),
            Row(id: "fill_extra_checks_with", label: "Fill extra checks with"),
        ]),
        Section(SectionID("Mods"), [
            Row(id: "mod_recipe_browser", label: "Recipe Browser"),
            Row(id: "mod_boss_checklist", label: "Boss Checklist"),
            Row(id: "mod_magic_storage", label: "Magic Storage"),
            Row(id: "mod_ore_excavator", label: "Ore Excavator"),
        ]),
    ]
}
