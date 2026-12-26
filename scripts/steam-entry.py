"""Renames one non-Steam game and points it at another app. Everything else in the file stays as it is.

Steam must be closed: it rewrites this file when it quits.
"""
import argparse, os, sys


def values(data):
    """Every value in the file as (path of keys, type, start, end)."""
    found, path, i = [], [], 0
    while i < len(data):
        kind = data[i]
        i += 1
        if kind == 8:
            if not path:
                if i != len(data):
                    raise ValueError("extra data")
                return found
            path.pop()
            continue
        end = data.index(0, i)
        key = data[i:end].decode("utf-8", "surrogateescape")
        i = end + 1
        if kind == 0:
            path.append(key)
            continue
        end = data.index(0, i) if kind == 1 else i + 4
        if kind not in (1, 2) or end > len(data):
            raise ValueError("unknown value")
        found.append((*path, key, kind, i, end))
        i = end + (kind == 1)
    raise ValueError("the file ends early")


def main():
    p = argparse.ArgumentParser()
    p.add_argument("file")
    for a in ("--from", "--name", "--exe", "--icon"):
        p.add_argument(a, required=True, dest=a.strip("-") + "_")
    a = p.parse_args()
    with open(a.file, "rb") as f:
        data = f.read()
    try:
        found = values(data)
    except (ValueError, IndexError) as e:
        sys.exit(f"Steam's shortcut file couldn't be read, so nothing was changed ({e}).")
    entries = [v[:2] for v in found if len(v) == 6 and v[2].lower() == "appname" and data[v[4]:v[5]] == a.from_.encode()]
    if len(entries) != 1:
        sys.exit(f"{a.from_} isn't in Steam, so nothing was changed." if not entries else
                 f"{a.from_} is in Steam more than once, so nothing was changed.")
    new = {"appname": a.name_, "exe": f'"{a.exe_}"', "icon": a.icon_}
    spots = [(v[4], v[5], new[v[2].lower()]) for v in found if len(v) == 6 and v[:2] == entries[0] and v[2].lower() in new and v[3] == 1]
    if len(spots) != 3:
        sys.exit("Steam's entry isn't laid out as expected, so nothing was changed.")
    for start, end, value in sorted(spots, reverse=True):
        data = data[:start] + value.encode() + data[end:]
    with open(a.file + ".new", "wb") as f:
        f.write(data)
    os.replace(a.file + ".new", a.file)
    print(f"{a.from_} is now {a.name_} in Steam.")


if __name__ == "__main__":
    main()
