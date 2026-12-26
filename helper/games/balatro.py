from generic import World

DECK_GOALS = ("beat_decks", "beat_decks_on_stake")
STAKE_GOALS = ("beat_decks_on_stake", "win_with_jokers_on_stake")


def included(mode, chosen, number, everything):
    return {"all": everything, "choose": len(chosen), "number": number}[mode]


def conflicts(s):
    decks = included(s["include_decksMode"], s["include_deckChoice"], s["include_deckNumber"], 15)
    stakes = included(s["include_stakesMode"], s["include_stakesList"], s["include_stakesNumber"], 8)
    if not decks:
        yield "Decks and stakes", "Choose at least one deck."
    if not stakes:
        yield "Decks and stakes", "Choose at least one stake."
    if decks and s["goal"] in DECK_GOALS and s["decks_win_goal"] > decks:
        yield "Goal", f"The goal needs {s['decks_win_goal']} decks, but only {decks} {'is' if decks == 1 else 'are'} included."
    if decks and stakes and s["goal"] == "beat_unique_decks" and s["unique_deck_win_goal"] > decks * stakes:
        yield "Goal", (f"The goal needs {s['unique_deck_win_goal']} wins, but there are only {decks * stakes} "
                       "deck and stake combinations.")
    stake = s["required_stake_for_goal"]
    if s["goal"] in STAKE_GOALS and s["include_stakesMode"] == "choose" and stakes and stake not in s["include_stakesList"]:
        yield "Goal", f"{stake} isn't one of the included stakes."
    if s["minimum_price"] > s["maximum_price"]:
        yield "Shop", "The lowest price is above the highest price."


CUSTOM = {f"{card}_bundle": {"custom_bundles"} for card in ("tarot", "planet", "spectral")}

game = World("Balatro", "B", conflicts=conflicts, hidden_choices=CUSTOM, pick_one={"required_stake_for_goal"},
             hidden={"forceyaml", "filler_jokers", "custom_tarot_bundles", "custom_planet_bundles", "custom_spectral_bundles"})
