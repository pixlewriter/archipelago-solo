"""Writes docs/items/<game>.md from the same descriptions the app shows.

Run with Archipelago's Python: ~/Archipelago/venv/bin/python scripts/item-pages.py
"""
import sys
from collections import OrderedDict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "helper"))
sys.argv = sys.argv[:1]

import solo_helper  # noqa: E402

TITLES = {"balatro": "Balatro", "hitman": "HITMAN", "shapez": "shapez", "stardew": "Stardew Valley", "terraria": "Terraria"}
NOTES = {
    "balatro": "The app shows what each Joker, card, deck, stake and voucher does in Balatro's own words, read from your copy "
               "of the game. Those words belong to the game, so this page only says what kind of item each one is.",
    "stardew": "Progressive items come in several copies, and each copy gives the next step. Your settings can change how "
               "many there are, so the app shows the steps for your run.",
}
MISSING = " Install Balatro in Steam to see what it does."


def page(game):
    items = solo_helper.guide({"game": game})["items"]
    groups = sorted({i["group"] for i in items}, key=lambda g: (["Other", "Traps"].index(g) + 1 if g in ("Other", "Traps") else 0, g))
    out = [f"# What {TITLES[game]}'s items do", "", "The app shows this in its item guide. This page is made by `scripts/item-pages.py`, so don't change it by hand.", ""]
    if game in NOTES:
        out += [NOTES[game], ""]
    out += [" · ".join(f"[{g}](#{g.lower().replace(' ', '-')})" for g in groups), ""]
    for g in groups:
        out += [f"## {g}", ""]
        same = OrderedDict()
        for i in items:
            if i["group"] == g:
                same.setdefault((i["text"].replace(MISSING, ""), tuple(i["steps"])), []).append(i["name"])
        for (text, steps), names in same.items():
            out.append(f"- **{', '.join(names)}**: {text}".replace("<", "&lt;").replace("*<", "*&lt;"))
            out += [f"    {n}. {s}" for n, s in enumerate(steps, 1)]
        out.append("")
    return "\n".join(out)


folder = ROOT / "docs" / "items"
folder.mkdir(parents=True, exist_ok=True)
for g in TITLES:
    (folder / f"{g}.md").write_text(page(g), encoding="utf-8")
