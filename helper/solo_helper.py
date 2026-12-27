"""Answers the app's questions about Archipelago settings and games.

Reads one JSON request per line and writes one JSON reply per line.
The installed Archipelago games decide which options and values exist.
"""
import argparse, collections, contextlib, json, os, re, sys, zipfile, zlib
from pathlib import Path

import creating, shared
from games import GAMES
from creating import failure_reason, generate  # noqa: F401
from generic import ARCHIPELAGO, Seen, load  # noqa: F401
from guides import GUIDES, balatro


def game_module(args):
    name = args.get("game", "hitman")
    if name not in GAMES:
        raise ValueError(f"Unknown game: {name}")
    return GAMES[name]


def describe(args):
    game = game_module(args)
    return game.describe() | {"shared_deaths": shared.deaths_option(game) is not None}


def validate(args):
    return {"problems": game_module(args).validate(args["settings"])}


class DamagedGame(ValueError):
    """The game's own files can't be read, as opposed to any other problem."""


def open_run(args):
    """The run as it was created, and its save, or None before the first one."""
    game = game_module(args)
    load()
    from Utils import restricted_loads
    from worlds.AutoWorld import AutoWorldRegister
    if game.WORLD not in AutoWorldRegister.world_types:  # not the run's fault
        raise ValueError(f"Archipelago's part for {game.WORLD} isn't installed.")
    file = Path(args["game_file"])
    with damage():
        with zipfile.ZipFile(file) as z:
            data = z.read(next(n for n in z.namelist() if n.endswith(".archipelago")))
        made = restricted_loads(zlib.decompress(data[1:]))
        save_file = file.with_suffix(".apsave")
        save = restricted_loads(zlib.decompress(save_file.read_bytes())) if save_file.exists() else None
    return game, AutoWorldRegister.world_types[game.WORLD], made, save


@contextlib.contextmanager
def damage():
    try:
        yield
    except Exception as e:
        raise DamagedGame(f"This game's files couldn't be read ({type(e).__name__}).") from e


def progress(args):
    game, _, made, save = open_run(args)
    with damage():
        checks = len(save["location_checks"].get((0, 1), ())) if save else 0
        total = len(made["locations"][1])
        received = [i.item for i in save["received_items"].get((0, 1, True), [])] if save else []
        complete = bool(save) and save["client_game_state"].get((0, 1)) == 30
        return game.progress(made["slot_data"][1], Seen(received, complete, checks, total)) | {"checks": checks, "total": total}


def kind_word(flags):
    return "trap" if flags & 4 else "key" if flags & 1 else "useful" if flags & 2 else ""


def kinds_of(world, made):
    """The kind of each item in the run that has one, by name."""
    kinds = {}
    for item, player, flags in made["locations"][1].values():
        if player == 1 and (kind := kind_word(flags)):
            kinds[world.item_id_to_name.get(item, f"Item {item}")] = kind
    return kinds


def received(args):
    """Every item the player has been given, oldest first, and the kind of each item in the run."""
    _, world, made, save = open_run(args)
    kinds = kinds_of(world, made)

    def entry(item, source):
        name = world.item_id_to_name.get(item, f"Item {item}")
        return {"item": name, "source": source, "kind": kinds.get(name, "")}
    with damage():
        got = save["received_items"].get((0, 1, True), []) if save else []
        return {"kinds": kinds, "items": [entry(i, "Starting item") for i in made["precollected_items"].get(1, [])] + [
            entry(i.item, world.location_id_to_name.get(i.location, "Sent by the server")) for i in got]}


def hint_items(args):
    """What this player can ask a hint for. Without the run's file, which only its creator has, that is every item of the game."""
    if args.get("game_file"):
        game, world, made, _ = open_run(args)
        me = args.get("slot") or 1
        with damage():
            mine = {me} | {n for n, s in made["slot_info"].items() if me in s.group_members}
            counts = collections.Counter(item for places in made["locations"].values() for item, owner, flags in places.values()
                                         if owner in mine and not flags & 4)
    else:
        game = game_module(args)
        load()
        from worlds.AutoWorld import AutoWorldRegister
        world = AutoWorldRegister.world_types[game.WORLD]
        counts = dict.fromkeys(world.item_id_to_name)
    groups = collections.defaultdict(set)
    for g, names in world.item_name_groups.items():
        for n in names:
            groups[n].add(g)
    items = []
    for i, count in counts.items():
        name = world.item_id_to_name.get(i, f"Item {i}")
        group = game.hint_group(name, groups[name])
        if group or count:
            items.append({"id": i, "name": name, "group": group or "Other", "count": count})
    return {"items": sorted(items, key=lambda x: x["name"].casefold()), "known": bool(args.get("game_file"))}


def missing(args):
    """Every place not checked yet, by name."""
    if args.get("run_dir"):
        return shared.missing(args)
    _, world, made, save = open_run(args)
    with damage():
        done = save["location_checks"].get((0, 1), ()) if save else ()
        return {"names": sorted(world.location_id_to_name[i] for i in made["locations"][1] if i not in done),
                "difficulty": made["slot_data"][1].get("difficulty", "")}


# These say nothing about a run for one person.
UNSHOWN = {"Filling Algorithm", "Players", "Plando Options", "Game", "Location Count", "Progression Balancing"}


def read_spoiler(text, places):
    """What only the text log has: the settings, the order that finishes the run, and any parts of a game's own."""
    settings, more, steps, part = [], [], [], None
    for line in text.splitlines()[1:]:
        title = re.fullmatch(r"(\S.*?)(?: \([^()]*\))?:", line)
        if part is None and not line and settings:  # there is also an empty line before the settings
            part = ""
        if part is None:
            name, colon, value = line.partition(":")
            if colon:
                settings.append({"name": name, "value": value.strip()})
        elif title and title[1] in ("Starting Items", "Locations", "Playthrough", "Paths"):
            part = title[1]
        elif part == "Playthrough":
            if line.endswith(": {"):
                steps.append([])
            elif line.startswith("  ") and line.strip():
                steps[-1].append(split_entry(line[2:], places))
        elif part in ("", "own"):
            if title and not line[0].isspace():
                part = "own"
                more.append({"title": title[1], "lines": []})
            elif part == "own" and line:
                more[-1]["lines"].append(line.removeprefix("\t"))
    return {"settings": [s for s in settings if s["value"] and s["name"] not in UNSHOWN], "more": more,
            "steps": [s for s in steps if s]}


def split_entry(line, places):
    """"place: item", where either may have ": " in its own name. Items the run starts with have no place."""
    cuts = [m.start() for m in re.finditer(": ", line)]
    for at in cuts:
        if line[:at] in places:
            return line[:at], line[at + 2:]
    return (line[:cuts[0]], line[cuts[0] + 2:]) if cuts else ("", line)


def one_player(text, slot, names):
    """The log as it would be for one of several players: their settings and parts, and everything that is about everyone."""
    numbers, whose, lines = {name: n for n, name in names.items()}, None, text.splitlines()
    out, everyone = lines[:1], False
    for line in lines[1:]:
        if m := re.match(r"Player (\d+): ", line):
            whose = int(m[1])
            continue
        if re.fullmatch(r"(Starting Items|Locations|Playthrough|Paths):", line):
            whose, everyone = slot, True
        elif not everyone and (m := re.fullmatch(r"\S.*? \((.*)\):", line)) and m[1] in numbers:
            whose = numbers[m[1]]
        if whose == slot:
            out.append(line)
    return "\n".join(out)


def spoiler(args):
    """Everything in the run: what each place gives, whether it was checked, and an order that finishes it."""
    _, world, made, save = open_run(args)
    me = args.get("slot") or 1
    with damage():
        mine = made["locations"][me]
        done = save["location_checks"].get((0, me), ()) if save else (shared.read(Path(args["game_file"]).with_name("shared.json")) or {}).get("found", ())
        names = {n: s.name for n, s in made["slot_info"].items()}
        words = Words(made)

        def item(number, owner):
            return words.item(owner, number) + ("" if owner == me else f" (for {names[owner]})")
        kinds = {item(v[0], v[1]): kind_word(v[2]) for places in made["locations"].values() for v in places.values() if kind_word(v[2])}
        items = {words.place(me, i): item(v[0], v[1]) for i, v in mine.items()}
        found = {words.place(me, i) for i in done if i in mine}
        starting = [words.item(me, i) for i in made["precollected_items"].get(me, [])]
        with zipfile.ZipFile(args["game_file"]) as z:
            name = next((n for n in z.namelist() if n.endswith("Spoiler.txt")), None)
            text = z.read(name).decode("utf-8-sig") if name else ""
        if len(names) == 1:
            log = read_spoiler(text, items.keys())
            order = {line: n for n, line in enumerate(text.splitlines())}
            line_of = {p: f"{p}: {items[p]}" for p in items}
        else:
            log = read_spoiler(one_player(text, me, names), ())
            # Every line of the log names its players, so whole lines are looked up instead of taken apart.
            entries = {f"{words.place(p, i)} ({names[p]}): {words.item(v[1], v[0])} ({names[v[1]]})":
                       (words.place(p, i) + ("" if p == me else f" ({names[p]})"), item(v[0], v[1]))
                       for p, places in made["locations"].items() for i, v in places.items()}
            line_of = {place: line for line, (place, _) in entries.items()}
            order = {line: n for n, line in enumerate(text.splitlines())}

            def entry(line):
                if line in entries:
                    return entries[line]
                for n, who in names.items():  # what someone starts with, or a place that isn't a check
                    line = line.replace(f" ({who})", "" if n == me else f" (for {who})" if ": " not in line else f" ({who})")
                return split_entry(line, ())
            log["steps"] = [[entry(": ".join(filter(None, e))) for e in step] for step in log["steps"]]
        places = sorted(items, key=lambda p: order.get(line_of[p], len(order)))
        return log | {
            "starting": starting,
            "places": [{"place": p, "item": items[p], "kind": kinds.get(items[p], ""), "found": p in found} for p in places],
            "steps": [[{"place": p, "item": i, "kind": kinds.get(i, "key")} for p, i in step] for step in log["steps"]]}


def guide(args):
    """What every item of a game does. With a run, also how many of each there are and only the steps it has."""
    name = args["game"]
    if args.get("game_file"):
        game, world, made, _ = open_run(args)
        me = args.get("slot") or 1
        with damage():
            slot = made["slot_data"][me]
            mine = {me} | {n for n, s in made["slot_info"].items() if me in s.group_members}
            count = collections.Counter(v[0] for places in made["locations"].values() for v in places.values() if v[1] in mine)
            count.update(made["precollected_items"].get(me, ()))
    else:
        game, slot, count = game_module(args), None, None
        load()
        from worlds.AutoWorld import AutoWorldRegister
        world = AutoWorldRegister.world_types[game.WORLD]
    if name == "balatro":
        balatro.use(args.get("balatro"))
    groups, items = collections.defaultdict(set), []
    for group, names in world.item_name_groups.items():
        for n in names:
            groups[n].add(group)
    left_out = set(GUIDES[name].left_out(world))
    for n, number in world.item_name_to_id.items():
        if n in left_out:
            continue
        total = count[number] if count is not None else None
        text, steps = GUIDES[name].describe(n, groups[n], slot)
        items.append({"id": number, "name": n, "group": game.hint_group(n, groups[n]) or "Traps", "text": text,
                      "steps": steps[:total] if total else steps, "total": total})
    return {"items": sorted(items, key=lambda i: i["name"].casefold())}


class Words:
    """What items and places are called, in everyone's game."""

    def __init__(self, made):
        from worlds import network_data_package
        self.of = {}
        packages = {s.game: made["datapackage"].get(s.game, {}) for s in made["slot_info"].values()}
        by_game = {}
        for game, p in packages.items():
            if "item_name_to_id" not in p:
                p = network_data_package["games"].get(game, {})
            by_game[game] = [{v: k for k, v in p.get(key, {}).items()} for key in ("item_name_to_id", "location_name_to_id")]
        for n, s in made["slot_info"].items():
            self.of[n] = by_game[s.game]

    def item(self, player, number): return self.of[player][0].get(number, f"Item {number}")
    def place(self, player, number): return self.of[player][1].get(number, f"Place {number}")


COMMANDS = {"spoiler": spoiler, "describe": describe, "validate": validate, "progress": progress, "received": received,
            "missing": missing, "hint_items": hint_items, "guide": guide} | shared.COMMANDS | creating.COMMANDS


def main():
    options = argparse.ArgumentParser()
    options.add_argument("--site", default=shared.SITE)  # for tests
    shared.SITE = options.parse_args().site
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
            reply = {"id": request_id, "ok": False, "error": str(e) or type(e).__name__,
                     "damaged": isinstance(e, DamagedGame)}
        replies.write(json.dumps(reply) + "\n")


if __name__ == "__main__":
    main()
