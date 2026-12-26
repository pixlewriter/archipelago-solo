from generic import World

# The runs' small mod set doesn't include Calamity.
CALAMITY_GOALS = {"calamitas_clone", "astrum_deus", "providence_the_profaned_goddess", "devourer_of_gods",
                  "yharon_dragon_of_rebirth", "calamity_final_bosses", "primordial_wyrm", "boss_rush"}

def hint_group(name, groups):
    return "Bosses" if name.startswith("Post-") else "Rewards" if name.startswith("Reward: ") else "Other"


game = World("Terraria", "T", hidden={"calamity", "getfixedboi"}, hidden_choices={"goal": CALAMITY_GOALS},
             switches=("mod_recipe_browser", "mod_boss_checklist", "mod_magic_storage", "mod_ore_excavator"),
             block=lambda slot: "This run uses Calamity, which this app doesn't set up." if slot.get("calamity") else None, hint_group=hint_group)
