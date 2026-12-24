"""Answers the app's questions about HITMAN Archipelago settings and games.

Reads one JSON request per line and writes one JSON reply per line.
The installed HITMAN mod decides which options and values exist.
"""
import json, os, sys
from pathlib import Path

ARCHIPELAGO = Path(os.environ.get("ARCHIPELAGO_DIR", "~/Archipelago")).expanduser()
GAME = "HITMAN World of Assassination"

GROUPS = {"included_s1_locations": "s1", "included_s2_locations": "s2",
          "included_s2_dlc_locations": "s2_dlc", "included_s3_locations": "s3"}
RATINGS = ["sa", "so", "saso", "sna"]
SPECIAL_NAMES = {"ica_facility": "ICA Facility", "hawkes_bay": "Hawke's Bay", "isle_of_sgail": "Isle of Sgàil"}

# Mod options the app never shows. They stay at the mod's own defaults,
# except game_version, which to_yaml_options always sets.
HIDDEN = {"game_version", "include_h1goty_items", "include_requiempack_items",
          "include_h2_silver_items", "include_h2_gold_items", "include_h2_legacy_items"}
FINAL_MISSION_GOALS = ("level_completion", "contract_collection_level_completion")


def load():
    """Import Archipelago once. It takes about a second and prints to stdout."""
    if load.done:
        return
    sys.path.insert(0, str(ARCHIPELAGO))
    os.chdir(ARCHIPELAGO)
    import ModuleUpdate
    ModuleUpdate.update_ran = True
    import worlds  # noqa: F401
    load.done = True


load.done = False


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


def describe_option(t):
    from Options import Choice, ItemSet, OptionCounter, OptionSet, Range, Toggle
    out = {"kind": "", "choices": [], "min": 0, "max": 0, "default": t.default}
    if issubclass(t, Toggle):
        out |= kind_of("toggle", bool(t.default))
    elif issubclass(t, Choice):
        out |= kind_of("choice", t.name_lookup[t.default]) | {"choices": list(t.options)}
    elif issubclass(t, Range):
        out |= {"kind": "range", "min": t.range_start, "max": t.range_end}
    elif issubclass(t, OptionCounter):
        out |= kind_of("counter", dict(t.default)) | {"choices": list(t.valid_keys)}
    elif issubclass(t, ItemSet):
        out |= kind_of("items", sorted(t.default))
    elif issubclass(t, OptionSet):
        out |= kind_of("set", sorted(t.default)) | {"choices": list(t.valid_keys)}
    else:
        raise TypeError(f"unsupported option type {t.__name__}")
    return out


def kind_of(kind, default):
    return {"kind": kind, "default": default}


def describe(args):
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
            "items": sorted(AutoWorldRegister.world_types[GAME].item_names)}


def starting_choices(s):
    final = s["goal_level"] if s["goal_mode"] in FINAL_MISSION_GOALS else None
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


def validate(args):
    s = args["settings"]
    problems = []

    def add(section, message):
        problems.append({"section": section, "message": message})

    missions = s["missions"]
    if len(missions) < 2:
        add("Missions", "Include at least two missions.")
        return {"problems": problems}

    if s["goal_mode"] == "number_of_completions":
        need, sniper = s["goal_amount"], s["goal_rating"] == "sniper_assassin"
        possible = len([m for m in missions if not (sniper and m == "carpathian_mountains")])
        if need > len(missions):
            add("Goal", f"You need {need} missions to win, but only {len(missions)} are included.")
        elif need > possible:
            add("Goal", f"You need {need} missions to win, but only {possible} can be finished with that rating.")
    if s["goal_mode"] in FINAL_MISSION_GOALS:
        if s["goal_level"] == s["starting_location"]:
            add("Goal", "The final mission can't also be the starting mission.")
        if s["goal_level"] == "carpathian_mountains" and s["goal_rating"] == "sniper_assassin":
            add("Goal", "Carpathian Mountains can't be finished with Sniper Assassin.")

    if s["starting_location"] != "random" and s["starting_location"] not in missions:
        add("Missions", "The starting mission isn't one of your included missions.")
    if s["random_targets"] and s["min_number_of_targets"] > s["max_number_of_targets"]:
        add("Missions", "The fewest targets can't be more than the most.")
    if s["random_complications"]:
        most = s["max_number_of_complications"]
        if s["min_number_of_complications"] > most:
            add("Complications", "The fewest complications can't be more than the most.")
        if sum(1 for w in s["complications_weights"].values() if w > 0) < most:
            noun = "complication" if most == 1 else "complications"
            add("Complications", f"Allow at least {most} {noun}, or turn them off.")
    return {"problems": problems}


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

COMMANDS = {"describe": describe, "validate": validate}


def main():
    replies = os.fdopen(os.dup(1), "w", buffering=1)
    os.dup2(2, 1)  # anything Archipelago prints goes to the log, not into the replies
    for line in sys.stdin:
        request_id = None
        try:
            request = json.loads(line)
            request_id = request["id"]
            command = COMMANDS.get(request["cmd"])
            if command is None:
                raise ValueError(f"Unknown request: {request['cmd']}")
            reply = {"id": request_id, "ok": True, "result": command(request.get("args") or {})}
        except Exception as e:
            reply = {"id": request_id, "ok": False, "error": str(e) or type(e).__name__}
        replies.write(json.dumps(reply) + "\n")


if __name__ == "__main__":
    main()
