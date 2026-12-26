import Foundation

enum BalatroLayout {
    static let layout: GameLayout = GameLayout(sections: sections, hasMore: true, labels: [
        "beat_decks": "Win with different decks", "unlock_jokers": "Unlock jokers", "beat_ante": "Beat an ante",
        "beat_decks_on_stake": "Win with different decks on a stake", "win_with_jokers_on_stake": "Win with jokers on a stake",
        "beat_unique_decks": "Win with deck and stake combinations",
        "individual": "One at a time", "one_bundle": "All together",
        "unlocked": "All unlocked", "vanilla": "In the usual order", "linear": "In a random order",
        "stake_as_item": "Found as items", "stake_as_item_per_deck": "Found as items, per deck",
        "all": "All", "choose": "Choose them", "number": "A random few",
        "no_traps": "None", "low_amount": "Few", "medium_amount": "Some", "high_amount": "Many", "mayhem": "Every spare item",
    ], summary: { s, _ in
        func n(_ key: String, _ thing: String) -> String { let v = s[key]?.int ?? 0; return "\(v) \(thing)\(v == 1 ? "" : "s")" }
        let stake = s["required_stake_for_goal"]?.string ?? ""
        return switch s["goal"]?.string {
        case "unlock_jokers": "Unlock \(n("jokers_unlock_goal", "joker")) to win"
        case "beat_ante": "Beat ante \(s["ante_win_goal"]?.int ?? 0) to win"
        case "beat_decks_on_stake": "Win with \(n("decks_win_goal", "deck")) on \(stake)"
        case "win_with_jokers_on_stake": "Win with \(n("jokers_unlock_goal", "joker")) on \(stake)"
        case "beat_unique_decks": "Win with \(n("unique_deck_win_goal", "deck and stake combination"))"
        default: "Win with \(n("decks_win_goal", "deck"))"
        }
    })

    private static let sections: [Section] = [
        Section(SectionID("Goal"), [
            Row(id: "name", label: "Name"),
            Row(id: "goal", label: "How to win"),
            Row(id: "decks_win_goal", label: "Decks to win with", visible: { ["beat_decks", "beat_decks_on_stake"].contains($0["goal"]?.string ?? "") }),
            Row(id: "jokers_unlock_goal", label: "Jokers needed", visible: { ["unlock_jokers", "win_with_jokers_on_stake"].contains($0["goal"]?.string ?? "") }),
            Row(id: "ante_win_goal", label: "Ante to beat", help: "A normal game ends at ante 8.", visible: { $0["goal"]?.string == "beat_ante" }),
            Row(id: "unique_deck_win_goal", label: "Combinations to win with", visible: { $0["goal"]?.string == "beat_unique_decks" }),
            Row(id: "required_stake_for_goal", label: "Stake to win on", visible: { ["beat_decks_on_stake", "win_with_jokers_on_stake"].contains($0["goal"]?.string ?? "") }),
        ]),
        Section(SectionID("Decks and stakes"), [
            Row(id: "decks_unlocked_from_start", label: "Decks to start with"),
            Row(id: "include_decksMode", label: "Decks in the game"),
            Row(id: "include_deckNumber", label: "How many decks", visible: { $0["include_decksMode"]?.string == "number" }),
            Row(id: "include_deckChoice", label: "Which decks", visible: { $0["include_decksMode"]?.string == "choose" }),
            Row(id: "stake_unlock_mode", label: "How stakes unlock"),
            Row(id: "include_stakesMode", label: "Stakes in the game"),
            Row(id: "include_stakesNumber", label: "How many stakes", visible: { $0["include_stakesMode"]?.string == "number" }),
            Row(id: "include_stakesList", label: "Which stakes", visible: { $0["include_stakesMode"]?.string == "choose" }),
        ]),
        Section(SectionID("Unlocks"), [
            Row(id: "joker_bundles", label: "Jokers in bundles", help: "Unlocks several jokers at once."),
            Row(id: "joker_bundle_size", label: "Jokers in each bundle", visible: { $0["joker_bundles"]?.bool == true }),
            Row(id: "tarot_bundle", label: "Tarot cards"),
            Row(id: "planet_bundle", label: "Planet cards"),
            Row(id: "spectral_bundle", label: "Spectral cards"),
            Row(id: "remove_or_debuff_jokers", label: "Hide locked jokers", help: "Otherwise they appear but do nothing."),
            Row(id: "remove_or_debuff_consumables", label: "Hide locked cards", help: "Otherwise they appear but do nothing."),
        ]),
        Section(SectionID("Shop"), [
            Row(id: "shop_items", label: "Items to buy at each stake"),
            Row(id: "minimum_price", label: "Lowest price"),
            Row(id: "maximum_price", label: "Highest price"),
        ]),
        Section(SectionID("Traps"), [
            Row(id: "trap_amount", label: "Traps"),
        ]),
    ]
}
