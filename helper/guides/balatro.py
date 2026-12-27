"""Cards are described in the game's own words, read from this computer's copy of Balatro. The rest is written here."""
import re, zipfile
from pathlib import Path

from guides.balatro_numbers import NUMBERS
from guides.lines import table

ITEMS = table("""
Misprint | Adds a random amount of Mult, from 0 to 23, to each hand you play.
Bonus Discards | Gives you 1 more discard every round, in every run you start.
Bonus Starting Money | Gives you $1 more at the start of every run.
Bonus Hands | Gives you 1 more hand every round, in every run you start.
Bonus Hand Size | Lets you hold 1 more card, in every run you start.
Bonus Max Interest | Raises the most interest you can earn each round by $1.
Bonus Joker Slot | Gives you 1 more Joker slot, in every run you start.
Bonus Consumable Slot | Gives you 1 more consumable slot, in every run you start.
Bonus Money | Gives you $3 to $8 during a run, once.
Free Buffoon Pack | Gives you a free Mega Buffoon Pack, once.
Free Consumable Pack | Gives you a free Mega Arcana, Celestial or Spectral Pack, once.
Bankruptcy Trap | You lose all your money in the current run.
Discard Trap | You lose 1 discard this round.
Hand Trap | You lose 1 hand this round.
Perishable Trap | Makes one of your Jokers, picked at random, Perishable: it stops working after 5 rounds.
Eternal Trap | Makes one of your Jokers, picked at random, Eternal: it can't be sold or destroyed.
Rental Trap | Makes one of your Jokers, picked at random, Rental: it costs you $3 each round.
Archipelago Tarot | A Tarot card you can buy during a run. Using it sends out a check.
Archipelago Belt | A Planet card you can buy during a run. Using it sends out a check.
Archipelago Spectral | A Spectral card you can buy during a run. Using it sends out a check.
Tarot Bundle | Unlocks every Tarot card at once.
Planet Bundle | Unlocks every Planet card at once.
Spectral Bundle | Unlocks every Spectral card at once.
""")
SPELLED = {"Seance": "Séance", "Riff-raff": "Riff-Raff", "Caino": "Canio"}  # as in the game
KINDS = {"Joker": "a Joker", "Tarot": "a Tarot card", "Planet": "a Planet card", "Spectral": "a Spectral card"}
MISSING = "Install Balatro in Steam to see what it does."

# Lines that start a new sentence, which the game shows with a line break only.
NEW_SENTENCE = {
    "Cavendish": ("1 in",), "Gros Michel": ("1 in",), "Green Joker": ("-1",), "Ice Cream": ("-5",), "Popcorn": ("-4",), "Ouija": ("-1",),
    "Rocket": ("Payout",), "Mr. Bones": ("self",), "The Idol": ("Card changes",), "Double Tag": ("Double Tag",), "The Fool": ("The Fool",),
    "Joker Stencil": ("Joker Stencil",), "Plasma Deck": ("X2",), "Green Deck": ("$1", "Earn"), "Planet": ("+",)}

words = {}  # (set, name) -> what the game says; filled by use()


def use(file):
    """Read the game's own descriptions. The file is Balatro.love on a Mac and Balatro.exe on Windows."""
    words.clear()
    try:
        with zipfile.ZipFile(Path(file)) as z:
            words.update(texts(z.read("localization/en-us.lua").decode("utf-8")))
    except (OSError, TypeError, KeyError, ValueError, zipfile.BadZipFile):
        pass


def texts(lua):
    kind, key, name, lines, out = None, None, None, None, {}
    for line in lua.splitlines():
        if m := re.fullmatch(r" {8}(\w+)=\{", line):
            kind = m[1]
        elif m := re.fullmatch(r" {12}(\w+)=\{", line):
            key, name = m[1], None
        elif m := re.fullmatch(r' {16}name="(.*)",', line):
            name = m[1]
        elif re.fullmatch(r" {16}text=\{", line):
            lines = []
        elif lines is not None and (m := re.fullmatch(r' {20}"(.*)",?', line)):
            lines.append(m[1].replace('\\"', '"'))
        elif lines is not None and re.fullmatch(r" {16}\},?", line):
            if name:
                out[kind, name] = readable(lines, NUMBERS.get(key) or NUMBERS.get(f"{key}_1") or [],
                                           NEW_SENTENCE.get("Planet" if kind == "Planet" and "Level up" in "".join(lines) else name, ()))
            lines = None
    return out


def readable(lines, numbers, new_sentence=()):
    """One plain text without colors, with its blanks filled; nothing when one can't be."""
    def fill(m):
        n = int(m[1]) - 1
        return numbers[n] if n < len(numbers) else "#"
    out = ""
    for line in lines:
        line = re.sub(r"\{[^}]*\}", "", line)
        if "Currently" in line:  # only means something during a run
            continue
        line = re.sub(r"^\(lvl\.#1#\) *", "", line.strip())
        line = re.sub(r" *\[#\d+#\]", "", line)  # how far along it is
        blank = bool(line) and not re.sub(r"#\d+#", "", line).strip()
        line = re.sub(r"#(\d+)#", fill, line).strip()
        if not line and blank:
            continue
        if out and (not line or line.startswith(("Applies all", *new_sentence)) and not out.endswith("and ")):
            out = out.rstrip(" .") + ". "
            line = line[:1].upper() + line[1:]
        out += line + " " if line else ""
    out = re.sub(r"\s+", " ", out).strip()
    out = re.sub(r"\s+([,.])", r"\1", out)
    if "#" in out:
        return ""
    return out if not out or out.endswith((".", "!", "?")) else out + "."


def said(kind, name):
    return words.get((kind, SPELLED.get(name, name)), "")


def describe(name, groups, slot=None):
    return text_of(name, groups), []


def text_of(name, groups):
    if name in ITEMS:
        return ITEMS[name]
    if m := re.fullmatch(r"(.+ Deck) (.+ Stake)", name):
        return f"Unlocks the {m[2]} for the {m[1]} only. " + (said("Stake", m[2]) or MISSING)
    if name.endswith(" Stake"):
        return f"Unlocks the {name} for every deck. " + (said("Stake", name) or MISSING)
    if name.endswith(" Deck"):
        return said("Back", name) or f"Unlocks the {name}. {MISSING}"
    if m := re.fullmatch(r"(.+)/(.+) ([12])", name):
        voucher, other = (m[1], m[2]) if m[3] == "1" else (m[2], m[1])
        first = f"Unlocks the first of two vouchers. {voucher}: " if m[3] == "1" else f"Unlocks the second voucher, after {other}. {voucher}: "
        text = said("Voucher", voucher)
        return first + text if text else first.replace(f"{voucher}: ", f"This is {voucher}. ") + MISSING
    if name.endswith(" Pack"):
        return f"Unlocks the {name}. " + (said("Other", name) or MISSING)
    if m := re.fullmatch(r"Bonus (.+ Tag)", name):
        return f"Gives you the {m[1]} during a run, once. " + (said("Tag", m[1]) or MISSING)
    if m := re.fullmatch(r"(Joker|Tarot|Planet|Spectral) Bundle \d+", name):
        return f"Unlocks several {m[1] + 's' if m[1] == 'Joker' else m[1] + ' cards'} at once. Which ones is decided when the run is created."
    kind = next(k for k in KINDS if k in groups)
    return said(kind, name) or f"Unlocks {KINDS[kind]}. {MISSING}"


def left_out(world):
    return ()
