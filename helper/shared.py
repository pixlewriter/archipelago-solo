"""Shared runs: looking a room up, and how everyone in it is doing."""
import json
from pathlib import Path

import website
from check_keeper import replace
from games import GAMES
from generic import Seen, load
from website import RoomGone, Unreachable, Website, room_id

SITE = website.SITE


def write(file, value):
    new = file.with_suffix(".new")
    new.write_text(json.dumps(value), encoding="utf-8")
    replace(new, file)


def read(file, default=None):
    try:
        return json.loads(file.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return default


def kind_of(world):
    """The app's own name for a game, or None when it isn't one of its games."""
    return next((k for k, g in GAMES.items() if g.WORLD == world), None)


def deaths_option(game):
    """What a game calls the setting that shares deaths between players, if it has one."""
    if not hasattr(game, "types"):  # HITMAN
        return None
    return next((k for k in ("death_link", "deathlink") if k in game.types()), None)


def ask(web, path):
    try:
        return web.data(path)
    except KeyError:
        raise RoomGone from None


def room(args):
    """Who is in the room at a link, and which of them this app can play."""
    web = Website(SITE)
    found = web.room(room_id(args["link"], SITE))
    slots = {}
    if any(kind_of(p["game"]) in ("terraria", "stardew") for p in found["players"]):
        slots = {d["player"]: d["slot_data"] for d in ask(web, f"slot_data_tracker/{found['tracker']}")}
    for slot, p in enumerate(found["players"], 1):
        p["kind"] = kind_of(p["game"])
        p["blocked"] = GAMES[p["kind"]].blocked(slots.get(slot) or {}) if p["kind"] else None
    return {k: found[k] for k in ("room", "tracker", "players")}


def facts(web, folder, info):
    """What never changes in a room, asked for once: sizes, this player's data, and names of items and places."""
    known = read(folder / "names.json")
    if known:
        return known
    fixed = ask(web, f"static_tracker/{info['tracker']}")
    slots = {d["player"]: d["slot_data"] for d in ask(web, f"slot_data_tracker/{info['tracker']}")}
    names = {}
    for game, p in fixed["datapackage"].items():
        try:
            whole = web.data(f"datapackage/{p['checksum']}")
        except KeyError:
            continue
        names[game] = {"items": {v: k for k, v in whole["item_name_to_id"].items()}, "places": {v: k for k, v in whole["location_name_to_id"].items()}}
    write(folder / "names.json", {
        "slot_data": slots.get(info["slot"]) or {}, "totals": {t["player"]: t["total_locations"] for t in fixed["player_locations_total"]},
        "checksums": {g: p["checksum"] for g, p in fixed["datapackage"].items()}, "names": names})
    return read(folder / "names.json")  # numbers used as names are text from here on, as they will be next time


def shared(args):
    """How everyone is doing. Without the website, the last answer."""
    folder = Path(args["run_dir"])
    try:
        now = current(args.get("game", "hitman"), folder, read(folder / "room.json"))
    except (Unreachable, RoomGone) as e:
        last = read(folder / "shared.json")
        if last is None:
            raise
        return last | {"old": True, "gone": isinstance(e, RoomGone)}
    write(folder / "shared.json", now)
    return now


def missing(args):
    """This player's places not checked yet, by name. Answered from the run's folder alone, so it can be asked often."""
    folder = Path(args["run_dir"])
    info, kept = read(folder / "room.json"), read(folder / "unsent.json", {})
    left = set(read(folder / "places.json", [])) - set(kept.get("sent", ())) - set(kept.get("waiting", ()))
    load()
    from worlds import network_data_package
    names = network_data_package["games"].get(info["players"][info["slot"] - 1]["game"], {}).get("location_name_to_id", {})
    return {"names": sorted(n for n, i in names.items() if i in left),
            "difficulty": (read(folder / "names.json", {}).get("slot_data") or {}).get("difficulty", "")}


def current(kind, folder, info):
    web = Website(SITE)
    try:
        known = facts(web, folder, info)
        live = ask(web, f"tracker/{info['tracker']}")
        me, totals, names = info["slot"], known["totals"], known["names"]
        done = {d["player"]: len(d["locations"]) for d in live["player_checks_done"]}
        complete = {d["player"]: d["status"] == 30 for d in live["player_status"]}
        got = next((d["items"] for d in live["player_items_received"] if d["player"] == me), [])
    except (KeyError, TypeError, AttributeError):
        raise Unreachable from None
    game, world = GAMES[kind], info["players"][me - 1]["game"]

    def name(world, what, number, other):
        return names.get(world, {}).get(what, {}).get(str(number), f"{other} {number}")
    items, kinds = [{"item": name(world, "items", i, "Item"), "source": "Starting item", "kind": ""} for i in read(folder / "starting.json", [])], {}
    for item, place, finder, flags in got:
        title = name(world, "items", item, "Item")
        kind_word = "trap" if flags & 4 else "key" if flags & 1 else "useful" if flags & 2 else ""
        if kind_word:
            kinds[title] = kind_word
        if place < 0 or not 0 < finder <= len(info["players"]):
            source = "Sent by the server"
        else:
            source = name(info["players"][finder - 1]["game"], "places", place, "Place")
            source = source if finder == me else f"From {info['players'][finder - 1]['name']}: {source}"
        items.append({"item": title, "source": source, "kind": kind_word})
    checks, total = done.get(me, 0), totals.get(str(me), 0)
    load()
    from worlds import network_data_package
    here = network_data_package["games"].get(world, {}).get("checksum")
    return {
        "found": sorted(next((d["locations"] for d in live["player_checks_done"] if d["player"] == me), [])),
        "progress": game.progress(known["slot_data"], Seen([i[0] for i in got], complete.get(me, False), checks, total)) | {"checks": checks, "total": total},
        "players": [{"name": p["name"], "game": p["game"], "done": done.get(n, 0), "total": totals.get(str(n), 0), "complete": complete.get(n, False)}
                    for n, p in enumerate(info["players"], 1)],
        "received": {"items": items, "kinds": kinds}, "old": False, "gone": False,
        "warning": None if here == known["checksums"].get(world) else
        f"Your {world} add-on isn't the same version as this room's. Some items or places may be missing."}


COMMANDS = {"room": room, "shared": shared}
