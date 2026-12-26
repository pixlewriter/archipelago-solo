from generic import World

def hint_group(name, groups):
    if groups & {"Trap", "Deprecated"}:
        return None
    if name.startswith("Resource Pack"):
        return "Resource packs"
    for start, group in (("Weapon", "Weapons"), ("Chefsanity", "Recipes"), ("Craftsanity", "Recipes"), ("Cropsanity", "Seeds"),
                         ("Building", "Buildings"), ("Wizard Building", "Buildings"), ("Friendsanity", "Friendship")):
        if any(g.startswith(start) for g in groups):
            return group
    return "Other"


game = World("Stardew Valley", "S", hint_group=hint_group, hidden={
    "mods", "custom_logic", "gifting", "jojapocalypse", "joja_start_price", "joja_end_price", "joja_pricing_pattern",
    "joja_purchases_for_membership", "joja_are_you_sure"},
    block=lambda slot: "This run uses Stardew Valley mods, which this app doesn't set up." if slot.get("mods") else None)
