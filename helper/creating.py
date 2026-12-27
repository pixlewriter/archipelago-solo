"""Creating games, alone or with friends, and opening a room for one at archipelago.gg."""
import os, re, shutil, subprocess, sys, tempfile, uuid, zipfile
from pathlib import Path

import shared
from games import GAMES
from generic import ARCHIPELAGO, load
from website import RoomGone, Unreachable, Website, room_id

BIGGEST = 1 << 20
NO_ROOM = "The room couldn't be made."


def failure_reason(output):
    """The last error line, without the exception's name or the traceback."""
    # Archipelago then waits for Enter, which adds an EOFError of its own.
    errors = [l for l in output.splitlines() if l and not l[0].isspace()
              and ("Error: " in l or "Exception: " in l) and not l.startswith("EOFError")]
    if not errors:
        return "Archipelago couldn't create this game."
    whose = re.findall(r"\(with name: (.+)\) is invalid", output)
    if whose:  # the first line about that file has the cause
        cause = next((l for l in output[output.rindex(") is invalid"):].splitlines()[1:] if ": " in l), errors[-1])
        return f"{whose[-1]}'s settings can't be used: " + cause.split(": ", 1)[1].strip().strip("'\"")
    return re.sub(r"^[BSTZ]-\w{8}: ", "", errors[-1].split(": ", 1)[1].strip())


# Runs the generator with a hint price for whoever hosts the game. Only this one game gets it: the settings are read, never changed.
PRICED = """
import runpy, sys, types
price, sys.argv = int(sys.argv[1]), sys.argv[2:]
sys.path.insert(0, "")
stand_in = types.ModuleType("Main")  # the real one can't be loaded before the generator has begun
def main(args, seed=None, options=None):
    del sys.modules["Main"]
    import Main
    from settings import get_settings
    return Main.main(args, seed, dict(options or get_settings().server_options.as_dict()) | {"hint_cost": price})
stand_in.main = main
sys.modules["Main"] = stand_in
runpy.run_path("Generate.py", run_name="__main__")
"""


def create(files, out_dir, hint_cost=None):
    """Runs Archipelago's own generator on the players' files, {file name: text}."""
    generator = ["Generate.py"] if hint_cost is None else ["-c", PRICED, str(int(hint_cost)), "Generate.py"]
    with tempfile.TemporaryDirectory(prefix="archipelago-solo-") as tmp:
        players, made = Path(tmp) / "players", Path(tmp) / "made"
        players.mkdir()
        made.mkdir()
        for name, text in files.items():
            (players / name).write_text(text, encoding="utf-8")
        try:
            run = subprocess.run(
                [sys.executable, *generator, "--player_files_path", str(players), "--outputpath", str(made)],
                cwd=ARCHIPELAGO, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                text=True, errors="replace", timeout=120 if len(files) == 1 else 300)
        except subprocess.TimeoutExpired:
            raise ValueError("Creating the game took too long. Try again.") from None
        games = list(made.glob("AP_*.zip"))
        if run.returncode or len(games) != 1:
            print(run.stdout, file=sys.stderr)
            raise ValueError(failure_reason(run.stdout))
        target = Path(out_dir) / games[0].name
        shutil.move(games[0], target)
    return target


def as_text(player):
    import yaml
    return yaml.safe_dump(player, allow_unicode=True, sort_keys=False)


def generate(args):
    player = GAMES[args.get("game", "hitman")].player(args["settings"])
    file = create({f"{player['name']}.yaml": as_text(player)}, args["out_dir"])
    return {"file": str(file), "seed": file.stem.removeprefix("AP_"), "player": player["name"]}


# Several players

def check_name(name):
    if not name:
        raise ValueError("This file has no player name.")
    if re.search(r"[{}%]", name):  # Archipelago fills these in
        raise ValueError("Names can't have { } or % in them.")
    if len(name) > 16:
        raise ValueError("Names can have up to 16 characters.")
    if name.casefold() in ("archipelago", "server"):
        raise ValueError(f"{name} can't be used as a name.")


def read_file(path):
    """The text of a friend's settings file, and who is in it."""
    import yaml
    try:
        with open(path, "rb") as f:
            data = f.read(BIGGEST + 1)
    except OSError:
        raise ValueError("This file can't be read.") from None
    if len(data) > BIGGEST:
        raise ValueError("This file is too big to be a settings file.")
    try:
        text = data.decode("utf-8-sig")
        found = [d for d in yaml.safe_load_all(text) if d is not None]
    except (ValueError, yaml.YAMLError, RecursionError):
        found = []
    if not found or not all(isinstance(d, dict) for d in found):
        raise ValueError("This isn't an Archipelago settings file.")
    load()
    from worlds.AutoWorld import AutoWorldRegister
    players = []
    for d in found:
        name, game = d.get("name"), d.get("game")
        name = "" if name is None or isinstance(name, (dict, list)) else str(name).strip()
        check_name(name)
        if not game:
            raise ValueError("This file doesn't say which game it's for.")
        if not isinstance(game, str):
            raise ValueError("This file picks its game at random. Ask for one with a single game.")
        if game not in AutoWorldRegister.world_types:
            raise ValueError(f"{game} isn't installed in your Archipelago.")
        players.append({"name": name, "game": game, "kind": shared.kind_of(game)})
    return text, players


def player_file(args):
    return {"players": read_file(args["path"])[1]}


def own_file(args):
    game, name = GAMES[args["game"]], args["name"].strip()
    if not name:
        raise ValueError("Type your player name first.")
    check_name(name)
    player = game.player(args["settings"]) | {"name": name}
    key = shared.deaths_option(game)
    if key and args.get("shared_deaths"):
        player[game.WORLD][key] = True
    return name, as_text(player)


def export(args):
    _, text = own_file(args)
    Path(args["path"]).write_text(text, encoding="utf-8")
    return {}


def generate_shared(args):
    name, text = own_file(args)
    files, names = {"0.yaml": text}, [name]
    for n, path in enumerate(args["files"], 1):
        text, players = read_file(path)
        files[f"{n}.yaml"] = text
        names += [p["name"] for p in players]
    if len(names) < 2:
        raise ValueError("A shared game needs at least two players.")
    for n, one in enumerate(names):
        if one.casefold() in [x.casefold() for x in names[:n]]:
            raise ValueError(f"Two players are called {next(x for x in names if x.casefold() == one.casefold())}.")
    file = create(files, args["out_dir"], args.get("hint_cost"))
    slots = players_of(file)
    return {"file": str(file), "seed": file.stem.removeprefix("AP_"), "slot": next(n for n, s in slots if s.name == name),
            "players": [{"name": s.name, "game": s.game} for _, s in slots]}


def players_of(file):
    """(number, slot) for each real player. The website leaves item links out too."""
    return sorted((n, s) for n, s in read_made(file)["slot_info"].items() if int(s.type) != 2)


def read_made(file):
    load()
    import zlib
    from Utils import restricted_loads
    with zipfile.ZipFile(file) as z:
        return restricted_loads(zlib.decompress(z.read(next(n for n in z.namelist() if n.endswith(".archipelago")))[1:]))


# The room

def session(file):
    """The website's name for whoever made a room. Anyone who has it can manage those rooms, so it is never shown."""
    try:
        return str(uuid.UUID(file.read_text().strip()))
    except (FileNotFoundError, ValueError):  # any other trouble may pass, and a new name would give up the old rooms
        file.parent.mkdir(parents=True, exist_ok=True)
        new = file.with_suffix(".new")
        new.unlink(missing_ok=True)
        with os.fdopen(os.open(new, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600), "w") as f:
            f.write(one := str(uuid.uuid4()))
        shared.replace(new, file)
        return one


def for_upload(file):
    """The game without its text log, which the website would show to anyone with the link."""
    import io
    out = io.BytesIO()
    with zipfile.ZipFile(file) as a, zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as b:
        for i in a.infolist():
            if not i.filename.lower().endswith(".txt"):
                b.writestr(i.filename, a.read(i))
    return out.getvalue()


def game_file(folder):
    return next(folder.glob("AP_*.zip"))


def make_room(args):
    folder = Path(args["run_dir"])
    try:
        return open_room(folder, Path(args["session_file"]))
    except (Unreachable, RoomGone, KeyError, OSError):
        by_hand = folder / "Game to upload.zip"  # not named like a game, or it could be taken for the run's own
        if not by_hand.exists():
            by_hand.write_bytes(for_upload(game_file(folder)))
        raise ValueError(NO_ROOM) from None


def open_room(folder, session_file):
    """Every step is written down, so that trying again carries on, and never makes anything twice."""
    web, notes = Website(shared.SITE), folder / "making.json"
    web.sign_in(session(session_file))
    done = shared.read(notes, {})

    def note(**more):
        done.update(more)
        shared.write(notes, done)

    file = game_file(folder)
    if not done.get("seed_page"):
        seeds = {s["seed_id"]: s["players"] for s in web.owned("get_seeds")}
        found = []
        if "known_seeds" in done:  # did the last upload arrive after all?
            players = [[s.name, s.game] for _, s in players_of(file)]
            others = {shared.read(f, {}).get("seed_page") for f in folder.parent.glob("*/making.json")}
            found = [i for i, p in seeds.items() if i not in done["known_seeds"] and i not in others and p == players]
        if len(found) != 1:
            note(known_seeds=list(seeds))
            found = [web.upload(file.name, for_upload(file))]
        note(seed_page=found[0])
    if not done.get("room"):
        there = [r["room_id"] for r in web.owned("get_rooms") if r["seed_id"] == done["seed_page"]]
        note(room=there[0] if there else web.new_room(done["seed_page"]))
    return {"room": done["room"], "tracker": web.room(done["room"])["tracker"], "seed_page": done["seed_page"]}


def use_room(args):
    """A room the person made themselves, after an upload that didn't work here."""
    folder = Path(args["run_dir"])
    found = Website(shared.SITE).room(room_id(args["link"], shared.SITE))
    here = [{"name": s.name, "game": s.game} for _, s in players_of(game_file(folder))]
    if found["players"] != here:
        raise ValueError("That room is for a different game.")
    return {"room": found["room"], "tracker": found["tracker"], "seed_page": None}


COMMANDS = {"generate": generate, "player_file": player_file, "export": export, "generate_shared": generate_shared,
            "make_room": make_room, "use_room": use_room}
