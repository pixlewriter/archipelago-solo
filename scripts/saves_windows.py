r"""Checks on Windows that testing a game leaves the normal saves alone.

  saves_windows.py backup <game>     copies the normal saves to "Archipelago Solo\Save backups"
  saves_windows.py snapshot <game>   remembers what they contain now
  saves_windows.py compare <game>    lists every difference since the snapshot

It never changes the normal saves itself.
"""
import json, os, shutil, subprocess, sys
from pathlib import Path
import saves

HOME = Path.home()
ROAMING, LOCAL = (Path(os.environ.get(n, HOME)) for n in ("APPDATA", "LOCALAPPDATA"))


def steam():
    import winreg
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam") as k:
        return Path(winreg.QueryValueEx(k, "SteamPath")[0])


def documents():
    # OneDrive often moves this folder.
    return Path(subprocess.run(["powershell", "-NoProfile", "-Command", "[Console]::OutputEncoding=[Text.Encoding]::UTF8; [Environment]::GetFolderPath('MyDocuments')"],
                               capture_output=True, encoding="utf-8", check=True).stdout.strip())


def places(game):
    return {
        "balatro": lambda: [ROAMING / "Balatro"],
        "shapez": lambda: [ROAMING / "shapez.io"],
        "terraria": lambda: [documents() / "My Games/Terraria", *sorted(steam().glob("userdata/*/105600/remote"))],
        "stardew": lambda: [ROAMING / "StardewValley", LOCAL / "StardewValley"],
    }[game]()


def copy(place, target):
    (shutil.copytree if place.is_dir() else shutil.copy2)(place, target)


def main():
    if len(sys.argv) != 3 or sys.argv[1] not in ("backup", "snapshot", "compare") or sys.argv[2] not in ("balatro", "shapez", "terraria", "stardew"):
        sys.exit(__doc__)
    command, game = sys.argv[1:]
    folders, file = places(game), HOME / "Archipelago Solo/Save backups" / f"{game}.json"
    if command == "backup":
        print(f"Backed up to {saves.backup(game, folders, file.parent, copy)}")
    elif command == "snapshot":
        file.parent.mkdir(parents=True, exist_ok=True)
        now = saves.snapshot(folders)
        file.write_text(json.dumps(now), encoding="utf-8")
        print(f"Remembered {len(now)} files and folders in {len([f for f in folders if f.exists()])} places")
    else:
        found = saves.compare(json.loads(file.read_text(encoding="utf-8")), saves.snapshot(folders))
        print("\n".join(found) or "No changes")
        sys.exit(bool(found))


if __name__ == "__main__":
    main()
