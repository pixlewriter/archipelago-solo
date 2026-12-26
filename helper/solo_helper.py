"""Answers the app's questions about Archipelago settings and games.

Reads one JSON request per line and writes one JSON reply per line.
The installed Archipelago games decide which options and values exist.
"""
import argparse, contextlib, json, os, re, shutil, subprocess, sys, tempfile, zipfile, zlib
from pathlib import Path

import shared
from games import GAMES
from generic import ARCHIPELAGO, Seen, load


def game_module(args):
    name = args.get("game", "hitman")
    if name not in GAMES:
        raise ValueError(f"Unknown game: {name}")
    return GAMES[name]


def describe(args):
    return game_module(args).describe()


def validate(args):
    return {"problems": game_module(args).validate(args["settings"])}


def failure_reason(output):
    """The last error line, without the exception's name or the traceback."""
    # Archipelago then waits for Enter, which adds an EOFError of its own.
    errors = [l for l in output.splitlines() if l and not l[0].isspace()
              and ("Error: " in l or "Exception: " in l) and not l.startswith("EOFError")]
    if not errors:
        return "Archipelago couldn't create this game."
    return re.sub(r"^[BSTZ]-\w{8}: ", "", errors[-1].split(": ", 1)[1].strip())


def generate(args):
    import yaml
    out_dir = Path(args["out_dir"])
    player = game_module(args).player(args["settings"])
    with tempfile.TemporaryDirectory(prefix="archipelago-solo-") as tmp:
        players, made = Path(tmp) / "players", Path(tmp) / "made"
        players.mkdir()
        made.mkdir()
        (players / f"{player['name']}.yaml").write_text(yaml.safe_dump(player, allow_unicode=True, sort_keys=False), encoding="utf-8")
        try:
            run = subprocess.run(
                [sys.executable, "Generate.py", "--player_files_path", str(players), "--outputpath", str(made)],
                cwd=ARCHIPELAGO, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                text=True, errors="replace", timeout=120)
        except subprocess.TimeoutExpired:
            raise ValueError("Creating the game took too long. Try again.") from None
        games = list(made.glob("AP_*.zip"))
        if run.returncode or len(games) != 1:
            print(run.stdout, file=sys.stderr)
            raise ValueError(failure_reason(run.stdout))
        target = out_dir / games[0].name
        shutil.move(games[0], target)
    return {"file": str(target), "seed": target.stem.removeprefix("AP_"), "player": player["name"]}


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


def kinds_of(world, made):
    """The kind of each item in the run that has one, by name."""
    kinds = {}
    for item, player, flags in made["locations"][1].values():
        kind = "trap" if flags & 4 else "key" if flags & 1 else "useful" if flags & 2 else ""
        if player == 1 and kind:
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


def missing(args):
    """Every place not checked yet, by name."""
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


def spoiler(args):
    """Everything in the run: what each place gives, whether it was checked, and an order that finishes it."""
    _, world, made, save = open_run(args)
    with damage():
        kinds = kinds_of(world, made)
        done = save["location_checks"].get((0, 1), ()) if save else ()
        items = {world.location_id_to_name[i]: world.item_id_to_name.get(v[0], f"Item {v[0]}") for i, v in made["locations"][1].items()}
        found = {world.location_id_to_name[i] for i in done if i in made["locations"][1]}
        starting = [world.item_id_to_name.get(i, f"Item {i}") for i in made["precollected_items"].get(1, [])]
        with zipfile.ZipFile(args["game_file"]) as z:
            name = next((n for n in z.namelist() if n.endswith("Spoiler.txt")), None)
            text = z.read(name).decode("utf-8-sig") if name else ""
        log = read_spoiler(text, items.keys())
        order = {line: n for n, line in enumerate(text.splitlines())}
        places = sorted(items, key=lambda p: order.get(f"{p}: {items[p]}", len(order)))
        return log | {
            "starting": starting,
            "places": [{"place": p, "item": items[p], "kind": kinds.get(items[p], ""), "found": p in found} for p in places],
            "steps": [[{"place": p, "item": i, "kind": kinds.get(i, "key")} for p, i in step] for step in log["steps"]]}


COMMANDS = {"spoiler": spoiler, "describe": describe, "validate": validate, "generate": generate, "progress": progress, "received": received,
            "missing": missing} | shared.COMMANDS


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
