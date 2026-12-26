"""Checks that testing a game leaves the normal saves alone.

  saves.py backup <game>     copies the normal saves to "Save backups"
  saves.py snapshot <game>   remembers what they contain now
  saves.py compare <game>    lists every difference since the snapshot

It never changes the normal saves itself.
"""
import hashlib, json, os, subprocess, sys, time
from pathlib import Path

HOME = Path.home()
SUPPORT = HOME / "Library/Application Support"
STEAM = SUPPORT / "Steam"
BACKUPS = HOME / "HITMAN-Archipelago/Save backups"
SNAPSHOTS = Path(__file__).parents[1] / "build/saves"


def places():
    return {
        "balatro": [SUPPORT / "Balatro", SUPPORT / "io.github.kierank07.crosswind/balatro"],
        "shapez": [HOME / "Library/Preferences/shapez.io"],
        "terraria": [SUPPORT / "Terraria", *sorted(STEAM.glob("userdata/*/105600/remote"))],
        "stardew": [HOME / ".config/StardewValley",
                    STEAM / "steamapps/common/Stardew Valley/Contents/MacOS/StardewValley"],
    }


def digest(path):
    if path.is_symlink():
        return "link " + os.readlink(path)
    with open(path, "rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def snapshot(folders):
    found = {}
    for top in folders:
        if top.is_file():
            found[str(top)] = digest(top)
        for folder, names, files in os.walk(top):
            found[folder + "/"] = "folder"
            for n in files + [n for n in names if os.path.islink(os.path.join(folder, n))]:
                found[os.path.join(folder, n)] = digest(Path(folder, n))
    return found


def compare(before, after):
    return sorted([f"added: {k}" for k in after.keys() - before.keys()]
                  + [f"removed: {k}" for k in before.keys() - after.keys()]
                  + [f"changed: {k}" for k in before.keys() & after.keys() if before[k] != after[k]])


def clone(place, copy):
    # -c shares the space with the original until either one changes.
    if subprocess.run(["cp", "-Rpc", place, copy], stderr=subprocess.DEVNULL).returncode:
        subprocess.run(["cp", "-Rp", place, copy], check=True)


def backup(game, folders, root=BACKUPS, duplicate=clone):
    stamp, n = time.strftime("%Y-%m-%d %H.%M.%S"), 1
    while True:
        target = root / (f"{game} {stamp}" + (f" ({n})" if n > 1 else ""))
        try:
            target.mkdir(parents=True)
            break
        except FileExistsError:
            n += 1
    for i, place in enumerate(folders, 1):
        if not place.exists():
            continue
        copy = target / f"{i} {place.name}"
        duplicate(place, copy)
        move = lambda s: {k.replace(str(place), str(copy), 1): v for k, v in s.items()}
        if compare(move(snapshot([place])), snapshot([copy])):
            sys.exit(f"The backup of {place} doesn't match it. Is the game open?")
    return target


def main():
    if len(sys.argv) != 3 or sys.argv[1] not in ("backup", "snapshot", "compare") or sys.argv[2] not in places():
        sys.exit(__doc__)
    command, game = sys.argv[1:]
    folders, file = places()[game], SNAPSHOTS / f"{game}.json"
    if command == "backup":
        print(f"Backed up to {backup(game, folders)}")
    elif command == "snapshot":
        SNAPSHOTS.mkdir(parents=True, exist_ok=True)
        now = snapshot(folders)
        file.write_text(json.dumps(now))
        print(f"Remembered {len(now)} files and folders")
    else:
        found = compare(json.loads(file.read_text()), snapshot(folders))
        print("\n".join(found) or "No changes")
        sys.exit(bool(found))


if __name__ == "__main__":
    main()
