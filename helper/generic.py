"""Loading Archipelago and describing the options of its games."""
import os, re, secrets, string, sys
from pathlib import Path
from typing import NamedTuple

ARCHIPELAGO = Path(os.environ.get("ARCHIPELAGO_DIR", "~/Archipelago")).expanduser()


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


def describe_option(t):
    from Options import Choice, ItemSet, OptionCounter, OptionSet, Range, Toggle
    out = {"kind": "", "choices": [], "min": 0, "max": 0, "default": t.default}
    if issubclass(t, Toggle):
        out |= kind_of("toggle", bool(t.default))
    elif issubclass(t, Choice):
        random = ["random"] if t.default == "random" else []
        out |= kind_of("choice", "random" if random else t.name_lookup[t.default]) | {
            "choices": random + [k for k, v in t.options.items() if t.name_lookup.get(v) == k]}
    elif issubclass(t, Range):
        out |= {"kind": "range", "min": t.range_start, "max": t.range_end}
    elif issubclass(t, OptionCounter):
        out |= kind_of("counter", dict(t.default)) | {"choices": sorted(t.valid_keys) if isinstance(t.valid_keys, (set, frozenset)) else list(t.valid_keys)}
    elif issubclass(t, ItemSet):
        out |= kind_of("items", sorted(t.default))
    elif issubclass(t, OptionSet):
        out |= kind_of("set", sorted(t.default)) | {"choices": sorted(t.valid_keys) if isinstance(t.valid_keys, (set, frozenset)) else list(t.valid_keys)}
    else:
        raise TypeError(f"unsupported option type {t.__name__}")
    return out


def kind_of(kind, default):
    return {"kind": kind, "default": default}


# These do nothing in a game for one person, or need text typed in a special form.
ALWAYS_HIDDEN = {
    "death_link", "deathlink", "local_items", "non_local_items", "start_inventory", "start_inventory_from_pool", "start_hints",
    "start_location_hints", "exclude_locations", "priority_locations", "item_links", "plando_items", "progression_balancing"}


def plain_help(t):
    """The first sentence of an option's own description."""
    text = re.split(r"\n\s*\n|\n\s*-", (t.__doc__ or "").strip())[0]
    text = re.sub(r"[*`]", "", " ".join(text.split()))
    first = re.match(r".{10,}?[.?!](?= [A-Z]|$)", text)
    text = first[0] if first else text
    return text if len(text) <= 160 else text[:157].rsplit(" ", 1)[0] + "…"


class Missing(Exception):
    """A rule asked for a setting that the installed game no longer has."""


class Given(dict):
    def __missing__(self, key):
        raise Missing(key)


def check(rules, s):
    """What each rule has against these settings. A rule about a setting that is gone says nothing."""
    out = []
    for rule in rules:
        try:
            out += [{"section": section, "message": message} for section, message in rule(Given(s))]
        except Missing:
            pass
    return out


class Seen(NamedTuple):
    """How far a player is, whether read from a save or from the website."""
    received: list  # item numbers
    complete: bool
    checks: int
    total: int


class World:
    """One game whose settings come straight from its Archipelago world."""

    def __init__(self, world, letter, hidden=(), hidden_choices=None, switches=(), pick_one=(), rules=(), block=None, hint_group=None):
        self.WORLD, self.letter = world, letter
        self.hidden = ALWAYS_HIDDEN | set(hidden)
        self.hidden_choices = hidden_choices or {}
        self.switches = switches  # used by the app only, never sent to Archipelago
        self.pick_one = pick_one  # lists of which only the first value counts
        self.rules = rules
        self.block = block
        self.hint_group = hint_group or (lambda name, groups: "Other")  # where an item goes in the list of hints, or None to leave it out

    def types(self):
        load()
        from worlds.AutoWorld import AutoWorldRegister
        if self.WORLD not in AutoWorldRegister.world_types:
            raise ValueError(f"Archipelago's part for {self.WORLD} isn't installed.")
        return AutoWorldRegister.world_types[self.WORLD].options_dataclass.type_hints

    def describe(self):
        options = {}
        for key, t in self.types().items():
            if key in self.hidden or not getattr(t, "visibility", 1):
                continue
            try:
                o = describe_option(t)
                if o["kind"] in ("counter", "items") or o["kind"] == "set" and not o["choices"]:
                    raise TypeError("needs values typed in")
            except TypeError as e:
                print(f"{self.WORLD}: left out {key}: {e}", file=sys.stderr)
                continue
            o["choices"] = [c for c in o["choices"] if c not in self.hidden_choices.get(key, ())]
            if key in self.pick_one:
                o |= {"kind": "choice", "default": o["default"][0]}
            options[key] = o | {"label": getattr(t, "display_name", key.replace("_", " ").capitalize()),
                                "help": plain_help(t), "named": dict(getattr(t, "special_range_names", {}))}
        for key in self.switches:
            options[key] = {"kind": "toggle", "choices": [], "min": 0, "max": 0, "default": True,
                            "label": key.removeprefix("mod_").replace("_", " ").title(), "help": "", "named": {}}
        return {"options": options, "levels": [], "items": [], "defaults": {k: o["default"] for k, o in options.items()}}

    def validate(self, s):
        return check(self.rules, s)

    def player(self, s):
        name = f"{self.letter}-" + "".join(secrets.choice(string.ascii_letters + string.digits) for _ in range(8))
        return {"name": name, "game": self.WORLD, self.WORLD: {
            k: [v] if k in self.pick_one else v for k, v in s.items() if k not in self.switches}}

    def progress(self, slot, seen):
        return {"goal_mode": "checks", "done": seen.checks, "needed": seen.total, "complete": seen.complete, "difficulty": "", "detail": ""}

    def blocked(self, slot):
        """Why this app can't set up a run someone else made, if it can't."""
        return self.block(slot) if self.block else None
