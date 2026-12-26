from generic import World

game = World("Stardew Valley", "S", hidden={
    "mods", "custom_logic", "gifting", "jojapocalypse", "joja_start_price", "joja_end_price", "joja_pricing_pattern",
    "joja_purchases_for_membership", "joja_are_you_sure"},
    block=lambda slot: "This run uses Stardew Valley mods, which this app doesn't set up." if slot.get("mods") else None)
