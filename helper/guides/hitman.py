import re

from guides.lines import table

ITEMS = table("""
Contract Piece | Has no use in a mission. It counts towards your goal if the goal is to collect contract pieces.
Package - Everythings | Pick it when planning a mission to bring everything you've received, of every type.
Tool - Lockpick | Opens locked doors without a key. Being seen using it is suspicious.
Tool - Remote EMP Charge | Knocks out electronics nearby when you set it off.
Tool - Proximity EMP Charge | Knocks out electronics nearby when someone walks up to it.
Tool - Disposable Scrambler | Opens doors with electronic locks. It's used up as you go.
Tool - Oil Canister | Leaves a puddle of oil that a spark or explosion can set on fire.
Tool - Manypass | A keycard for locked doors. How many doors it opens isn't confirmed here.
Tool - ICA Flash Phone | A phone people pick up. You can then set it off to blind whoever is holding it.
Melee - Fiber Wire | Strangles someone silently from behind, and you can drag the body straight after.
Explosive - Napolen Blownaparte | An explosive disguised as a figurine.
Explosive - Shaman Powder | A powder you throw. What it does to people isn't confirmed here.
Poison - Red Mushroom | A poison that goes in food or drink. Which kind isn't confirmed here.
""")

# The first words that fit a name decide, so the more particular ones come first.
SPECIAL = {
    "Tool": (("Lockpick", "Opens locked doors without a key. Being seen using it is suspicious."),
             ("Crowbar", "Forces open doors and boxes, loudly. It also works as a blunt weapon."),
             ("Key Hacker", "Opens doors with electronic locks from a short distance."),
             ("RFID", "Stuns people with electricity. It has an RFID trigger, and exactly what sets it off isn't confirmed here."),
             ("Proximity.*Taser", "Stuns people with electricity when someone walks up to it."),
             ("Taser", "Stuns people nearby with electricity when you set it off."),
             ("Emetic", "Lets out gas that makes people sick, so they hurry to a toilet or trash can on their own."),
             ("Wrench|Screwdriver", "Repairs or sabotages machines, and works as a weapon."),
             ("", "A tool to bring on a mission. Exactly what it does isn't confirmed here.")),
    "Melee": (("Fiber|Wire|Earphones|Belt|Fishing Line|Measuring Tape|Banker Rope|Resistance Band", "Strangles someone silently from behind, like the fiber wire."),
              ("Knife|Dagger|Katana|Saber|Machet|Sword|Broadsword|Scimitar|Janbiya|Shuriken|Axe|Pick|Saw|Scissors|Tanto|Masamune|Piton|Kukri|Swashbuckler|Sickle",
               "A sharp weapon. It kills, up close or thrown if it can be thrown."),
              ("", "Something to hit with, or to throw as a distraction. Whether it kills or only knocks out isn't listed here.")),
    "Explosive": (("RFID", "An explosive with an RFID trigger. Exactly what sets it off isn't confirmed here."),
                  ("Flash|Flashy", "Blinds everyone nearby for a moment without hurting them."),
                  ("Proximity.*Concussion", "Knocks out people nearby when someone walks up to it."),
                  ("Remote.*Concussion", "Knocks out people nearby when you set it off."),
                  ("Concussion", "Knocks out people nearby instead of killing them."),
                  ("Breaching", "A small charge that blows doors open. It can kill someone right next to it."),
                  ("Tripwire|Proximity", "Explodes when someone walks up to it."),
                  ("Remote|Remove", "Explodes when you set it off, from as far away as you like."),
                  ("Impact|Grenade|Molotov", "Goes off when you throw it."),
                  ("Phone", "A phone people pick up. You can then set it off while they're holding it."),
                  (r"\bPen\b", "An explosive disguised as a pen."),
                  ("Duck", "An explosive disguised as a rubber duck. Whether you set it off or someone walking up does depends on the duck."),
                  ("", "An explosive. How it's set off isn't listed here.")),
    "Distraction": (("Audio", "Makes a noise when you set it off, so people come to look."),
                    ("Coin|Chip", "Throw it, and people nearby come to look where it lands. You can pick it up again."),
                    ("", "Draws people's attention to where you leave or throw it.")),
    "Poison": (("Lethal.*Syringe|Syringe.*Lethal", "Kills someone with a jab from behind."),
               ("Emetic.*Syringe|Syringe.*Emetic", "Makes someone sick with a jab, so they hurry to a toilet or trash can on their own."),
               ("Sedative.*Syringe|Syringe.*Sedative", "Knocks someone out with a jab."),
               ("Lethal", "Kills whoever eats or drinks what you put it in. Poisoning a target doesn't spoil Silent Assassin, even if the body is found."),
               ("Emetic", "Makes whoever eats or drinks it sick, so they hurry to a toilet or trash can on their own."),
               ("Sedative", "Knocks out whoever eats or drinks what you put it in."),
               ("", "A poison to use on food, drink or people. Which kind it is isn't confirmed here.")),
    "Pistol": (("Tranquilizer|Dart", "A gun that fires darts instead of bullets, so it doesn't kill."),
               ("", "A pistol. You can hide it under any outfit.")),
}

KINDS = {
    "Suit": "An outfit you can start a mission in. Outfits look different, but most don't change how the mission plays.",
    "Assault Rifle": "An assault rifle. It's hard to hide, so bring a case or pick it up on the way.",
    "Shotgun": "A shotgun, strong up close. Most are hard to hide.",
    "SMG": "A submachine gun that fires fast.",
    "Sniper": "A sniper rifle for shooting from far away. Hide it in a case or pick it up on the way.",
    "Heavy Sniper": "A sniper rifle from the sniper missions. How it differs from the usual ones isn't confirmed here.",
    "Suitcase": "Carries a weapon or tool that people would notice, so you can walk around with it."}
PACKAGE = {"Melees": "melee weapon", "Tools": "tool", "SMGs": "SMG", "Snipers": "sniper rifle"}


def describe(name, groups, slot=None):
    if name in ITEMS:
        return ITEMS[name], []
    kind, _, rest = name.partition(" - ")
    if kind == "Level":
        return f"Opens the mission in {rest}.", []
    if kind in ("Starting Location", "Agency Pickup", "Hidden Stash"):
        place, _, spot = rest.partition(" - ")
        where = f"{spot} in {place}"
        return {"Starting Location": f"Lets you start the {place} mission from here: {spot}.",
                "Agency Pickup": f"Lets the agency leave one large or small item for you to collect: {where}.",
                "Hidden Stash": f"Lets you have one small item hidden for you: {where}."}[kind], []
    if kind == "Package":
        one = PACKAGE.get(rest, rest.removesuffix("s").lower())
        return f"Pick it when planning a mission to bring every {one} you've received.", []
    if kind in SPECIAL:
        return next(text for words, text in SPECIAL[kind] if re.search(words, rest, re.I)), []
    return KINDS[kind], []


def left_out(world):
    return ()
