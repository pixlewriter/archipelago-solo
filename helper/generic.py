"""Loading Archipelago and describing the options of its games."""
import os, sys
from pathlib import Path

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
        out |= kind_of("choice", t.name_lookup[t.default]) | {
            "choices": [k for k, v in t.options.items() if t.name_lookup.get(v) == k]}
    elif issubclass(t, Range):
        out |= {"kind": "range", "min": t.range_start, "max": t.range_end}
    elif issubclass(t, OptionCounter):
        out |= kind_of("counter", dict(t.default)) | {"choices": list(t.valid_keys)}
    elif issubclass(t, ItemSet):
        out |= kind_of("items", sorted(t.default))
    elif issubclass(t, OptionSet):
        out |= kind_of("set", sorted(t.default)) | {"choices": list(t.valid_keys)}
    else:
        raise TypeError(f"unsupported option type {t.__name__}")
    return out


def kind_of(kind, default):
    return {"kind": kind, "default": default}
