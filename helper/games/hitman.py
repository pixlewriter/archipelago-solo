"""HITMAN World of Assassination: its settings, conflicts and progress."""
import sys

from generic import check, describe_option, load

WORLD = "HITMAN World of Assassination"

GROUPS = {"included_s1_locations": "s1", "included_s2_locations": "s2",
          "included_s2_dlc_locations": "s2_dlc", "included_s3_locations": "s3"}
SLOT = "Agent47"
DIFFICULTIES = {"easy": "casual", "normal": "professional", "hard": "master"}
RATINGS = ["sa", "so", "saso", "sna"]
SPECIAL_NAMES = {"ica_facility": "ICA Facility", "hawkes_bay": "Hawke's Bay", "isle_of_sgail": "Isle of Sgàil"}

# Mod options the app never shows. They stay at the mod's own defaults,
# except game_version, which to_yaml_options always sets.
HIDDEN = {"game_version", "include_h1goty_items", "include_requiempack_items",
          "include_h2_silver_items", "include_h2_gold_items", "include_h2_legacy_items"}
FINAL_MISSION_GOALS = ("level_completion", "contract_collection_level_completion")


def mod_options():
    load()
    from Options import PerGameCommonOptions
    from worlds.hitman_woa.options import HitmanOptions
    common = set(PerGameCommonOptions.type_hints) | {"start_inventory_from_pool"}
    return {k: t for k, t in HitmanOptions.type_hints.items() if k not in common}


def levels():
    options = mod_options()
    return [{"key": k, "name": SPECIAL_NAMES.get(k, k.replace("_", " ").title()), "group": g}
            for opt, g in GROUPS.items() for k in options[opt].valid_keys]


def describe():
    options, keys = {}, [l["key"] for l in levels()]
    for key, t in mod_options().items():
        if key in HIDDEN or key in GROUPS or key.startswith("levels_with_check_for_") or key == "starting_location":
            continue
        try:
            options[key] = describe_option(t)
        except TypeError as e:
            print(f"Left out option {key}: {e}", file=sys.stderr)
    blank = {"choices": [], "min": 0, "max": 0}
    options["missions"] = blank | {"kind": "set", "choices": keys, "default": DEFAULTS["missions"]}
    options["starting_location"] = blank | {"kind": "choice", "choices": ["random"] + keys, "default": "random"}
    options["completion_checks"] = blank | {"kind": "toggle", "default": True}
    options["rating_checks"] = blank | {"kind": "set", "choices": RATINGS, "default": []}
    from worlds.AutoWorld import AutoWorldRegister
    return {"options": options, "levels": levels(), "defaults": DEFAULTS,
            "items": sorted(AutoWorldRegister.world_types[WORLD].item_names)}


def starting_choices(s):
    final = s.get("goal_level") if s.get("goal_mode") in FINAL_MISSION_GOALS else None
    return [m for m in s["missions"] if m != final]


def to_yaml_options(s):
    out = {k: v for k, v in s.items() if k not in ("missions", "completion_checks", "rating_checks")}
    out["game_version"] = "hitman_world_of_assassination"
    by_group = {l["key"]: l["group"] for l in levels()}
    for option, group in GROUPS.items():
        out[option] = [m for m in s["missions"] if by_group.get(m) == group]
    out["levels_with_check_for_completion"] = ["all"] if s["completion_checks"] else []
    for r in RATINGS:
        out[f"levels_with_check_for_{r}"] = ["all"] if r in s["rating_checks"] else []
    if s["starting_location"] == "random":
        out["starting_location"] = {m: 1 for m in starting_choices(s)}
    return out


def player(s):
    return {"name": SLOT, "game": WORLD, WORLD: to_yaml_options(s)}


def enough_missions(s):
    if s["goal_mode"] == "number_of_completions":
        need, missions = s["goal_amount"], s["missions"]
        possible = len([m for m in missions if not (s["goal_rating"] == "sniper_assassin" and m == "carpathian_mountains")])
        if need > len(missions):
            yield "Goal", f"You need {need} missions to win, but only {len(missions)} are included."
        elif need > possible:
            yield "Goal", f"You need {need} missions to win, but only {possible} can be finished with that rating."


def final_mission(s):
    if s["goal_mode"] in FINAL_MISSION_GOALS and s["goal_level"] == s["starting_location"]:
        yield "Goal", "The final mission can't also be the starting mission."


def final_rating(s):
    if s["goal_mode"] in FINAL_MISSION_GOALS and s["goal_level"] == "carpathian_mountains" and s["goal_rating"] == "sniper_assassin":
        yield "Goal", "Carpathian Mountains can't be finished with Sniper Assassin."


def start_included(s):
    if s["starting_location"] != "random" and s["starting_location"] not in s["missions"]:
        yield "Missions", "The starting mission isn't one of your included missions."


def targets(s):
    if s["random_targets"] and s["min_number_of_targets"] > s["max_number_of_targets"]:
        yield "Missions", "The fewest targets can't be more than the most."


def complication_range(s):
    if s["random_complications"] and s["min_number_of_complications"] > s["max_number_of_complications"]:
        yield "Complications", "The fewest complications can't be more than the most."


def enough_complications(s):
    if s["random_complications"]:
        most = s["max_number_of_complications"]
        if sum(1 for w in s["complications_weights"].values() if w > 0) < most:
            yield "Complications", f"Allow at least {most} {'complication' if most == 1 else 'complications'}, or turn them off."


RULES = (enough_missions, final_mission, final_rating, start_included, targets, complication_range, enough_complications)


def validate(s):
    if len(s["missions"]) < 2:
        return [{"section": "Missions", "message": "Include at least two missions."}]
    return check(RULES, s)


def contract_piece_id():
    load()
    from worlds.AutoWorld import AutoWorldRegister
    return AutoWorldRegister.world_types[WORLD].item_name_to_id["Contract Piece"]


def blocked(slot):
    return None


def progress(slot, seen):
    piece = contract_piece_id()
    mode = slot["goal_mode_name"]
    needed = {"level_completion": 1, "number_of_completions": slot["goal_amount"]}.get(
        mode, slot["goal_required_contract_pieces"])
    pieces = seen.received.count(piece)
    done = int(seen.complete) if mode == "level_completion" else min(pieces, needed)
    difficulty = DIFFICULTIES.get(slot.get("difficulty"), "professional")
    return {"goal_mode": mode, "done": done, "needed": needed, "complete": seen.complete,
            "difficulty": difficulty, "detail": difficulty}


# The Freelancer-style run, on Professional.
DEFAULTS = {
    "missions": ["ica_facility", "paris", "sapienza", "marrakesh", "bangkok", "colorado", "hokkaido",
                 "hawkes_bay", "miami", "santa_fortuna", "mumbai", "whittleton_creek", "isle_of_sgail",
                 "dubai", "dartmoor", "berlin", "chongqing", "mendoza", "carpathian_mountains", "ambrose_island"],
    "starting_location": "random",
    "completion_checks": True,
    "rating_checks": [],
    "game_difficulty": "professional",
    "random_targets": True, "min_number_of_targets": 1, "max_number_of_targets": 3,
    "random_complications": True, "min_number_of_complications": 1, "max_number_of_complications": 2,
    "complications_weights": {
        "No Agility": 1, "No Disguises": 1, "Do Not get Spotted": 1,
        "No Non-Target Civilian Kills or Pacifications": 1, "Target Only": 1, "5 min Timer": 0,
        "No Surveillance Recordings": 1, "No Bodies Found": 1, "Headshots Only": 1, "Perfect Shooter": 0,
        "One Disguise Change": 1, "One Pacification": 1, "If Recorded by Camera, finish in 2 min": 0,
        "No Civilian Casualties": 0, "No Balistic Kills": 0, "3 min Timer": 0, "No Pacifications": 1,
        "Defuse Combat Situations": 0, "Accident Kills Only": 0, "No Lethal Poison Kills": 1},
    "goal_mode": "number_of_completions", "goal_amount": 10, "goal_rating": "any",
    "goal_level": "carpathian_mountains", "goal_required_contract_pieces": 5,
    "goal_additional_contract_pieces": 5, "remove_goal_level_locations": "keep",
    "enable_target_checks": True, "enable_itemsanity": True, "split_itemsanity": False,
    "enable_disguisesanity": True, "max_sanity_checks_per_level": 15,
    "disable_annoying_locations": {
        "skip_locations_with_wait_time": 1, "skip_locations_with_extra_steps": 1,
        "skip_locations_carried_by_npcs": 1, "skip_locations_requiring_other_items": 1,
        "skip_buried_locations": 1},
    "item_packages": "off", "excluded_items": [], "excluded_starting_items": [], "prioritized_filler": [],
    "include_freelancer_items": True, "include_sniper_assassin_weapons": False,
    "include_deluxe_items": False, "include_h2_expansion_items": False, "include_sins_items": False,
    "include_street_art_items": False, "include_makeshift_items": False, "include_trinity_items": False,
    "include_splitter_items": False, "include_disruptor_items": False, "include_undying_items": False,
    "include_drop_items": False, "include_banker_items": False, "include_bruce_lee_items": False,
    "include_eminem_items": False, "include_jovovich_items": False,
}


HINT_GROUPS = {"Level": "Missions", "Suit": "Outfits", "Starting Location": "Places", "Agency Pickup": "Places", "Hidden Stash": "Places"}


def hint_group(name, groups):
    kind, dash, _ = name.partition(" - ")
    return HINT_GROUPS.get(kind, "Gear") if dash else "Other"
