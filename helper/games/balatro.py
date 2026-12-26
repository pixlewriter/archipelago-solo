from generic import World

DECK_GOALS = ("beat_decks", "beat_decks_on_stake")
STAKE_GOALS = ("beat_decks_on_stake", "win_with_jokers_on_stake")


def included(mode, chosen, number, everything):
    return {"all": everything, "choose": len(chosen), "number": number}[mode]


def decks(s):
    return included(s["include_decksMode"], s["include_deckChoice"], s["include_deckNumber"], 15)


def stakes(s):
    return included(s["include_stakesMode"], s["include_stakesList"], s["include_stakesNumber"], 8)


def some_decks(s):
    if not decks(s):
        yield "Decks and stakes", "Choose at least one deck."


def some_stakes(s):
    if not stakes(s):
        yield "Decks and stakes", "Choose at least one stake."


def enough_decks(s):
    n = decks(s)
    if n and s["goal"] in DECK_GOALS and s["decks_win_goal"] > n:
        yield "Goal", f"The goal needs {s['decks_win_goal']} decks, but only {n} {'is' if n == 1 else 'are'} included."


def enough_combinations(s):
    n = decks(s) * stakes(s)
    if n and s["goal"] == "beat_unique_decks" and s["unique_deck_win_goal"] > n:
        yield "Goal", f"The goal needs {s['unique_deck_win_goal']} wins, but there are only {n} deck and stake combinations."


def goal_stake(s):
    stake = s["required_stake_for_goal"]
    if s["goal"] in STAKE_GOALS and s["include_stakesMode"] == "choose" and stakes(s) and stake not in s["include_stakesList"]:
        yield "Goal", f"{stake} isn't one of the included stakes."


def prices(s):
    if s["minimum_price"] > s["maximum_price"]:
        yield "Shop", "The lowest price is above the highest price."


CUSTOM = {f"{card}_bundle": {"custom_bundles"} for card in ("tarot", "planet", "spectral")}

def hint_group(name, groups):
    if name.endswith("Trap"):
        return None
    if "Joker" in groups:
        return "Jokers"
    if groups & {"Tarot", "Planet", "Spectral"}:
        return "Cards"
    ends = {"Stake": "Stakes", "Deck": "Decks", "Pack": "Packs"}
    return ends.get(name.split()[-1]) or ("Vouchers" if "/" in name else "Other")


game = World("Balatro", "B", rules=(some_decks, some_stakes, enough_decks, enough_combinations, goal_stake, prices), hidden_choices=CUSTOM, hint_group=hint_group, pick_one={"required_stake_for_goal"},
             hidden={"forceyaml", "filler_jokers", "custom_tarot_bundles", "custom_planet_bundles", "custom_spectral_bundles"})
