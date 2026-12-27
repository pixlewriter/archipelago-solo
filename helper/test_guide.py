import re, tempfile, unittest, zipfile
from pathlib import Path

import solo_helper
from guides import GUIDES, balatro
from generic import load

WORDING = """return {
    descriptions={
        Joker={
            j_joker={
                name="Joker",
                text={
                    "{C:red,s:1.1}+#1#{} Mult",
                },
            },
            j_ceremonial={
                name="Ceremonial Dagger",
                text={
                    "When {C:attention}Blind{} is selected,",
                    "destroy Joker to the right",
                    "{C:inactive}(Currently {C:mult}+#1#{C:inactive} Mult)",
                },
            },
        },
        Voucher={
            v_overstock_norm={
                name="Overstock",
                text={
                    "{C:attention}+1{} card slot",
                    "available in shop",
                },
            },
        },
    },
}
"""


def guide(game, **more):
    return {i["name"]: i for i in solo_helper.guide({"game": game} | more)["items"]}


class Everything(unittest.TestCase):
    def test_every_item_is_explained_or_left_out_for_a_reason(self):
        load()
        from worlds.AutoWorld import AutoWorldRegister
        for game in GUIDES:
            with self.subTest(game):
                world = AutoWorldRegister.world_types[solo_helper.GAMES[game].WORLD]
                items, left_out = guide(game), set(GUIDES[game].left_out(world))
                self.assertEqual(set(world.item_name_to_id) - set(items) - left_out, set())
                self.assertFalse(set(items) & left_out)
                for i in items.values():
                    self.assertGreater(len(i["text"]), 12, i)
                    self.assertTrue(i["text"].endswith((".", "!", "?", ")")), i)
                    self.assertNotRegex(i["text"] + "".join(i["steps"]), r"[{}#]|  ", i)
                    self.assertTrue(i["group"], i)

    def test_no_name_in_a_guide_was_mistyped(self):
        load()
        from worlds.AutoWorld import AutoWorldRegister
        for game, g in GUIDES.items():
            names = set(AutoWorldRegister.world_types[solo_helper.GAMES[game].WORLD].item_name_to_id)
            self.assertEqual(set(getattr(g, "ITEMS", {})) - names, set(), game)
            self.assertEqual(set(getattr(g, "STEPS", {})) - names, set(), game)

    def test_items_from_mods_the_app_does_not_set_up_are_left_out(self):
        self.assertNotIn("Reward: Corrupt Flask", guide("terraria"))
        self.assertNotIn("Post-Yharon, Dragon of Rebirth", guide("terraria"))
        self.assertNotIn("Spell: Fireball", guide("stardew"))
        self.assertNotIn("Grandpa's Shed", guide("stardew"))

    def test_traps_have_their_own_group(self):
        self.assertEqual(guide("stardew")["Bomb Trap"]["group"], "Traps")
        self.assertEqual(guide("shapez")["Inflation Trap"]["group"], "Traps")
        self.assertEqual(guide("balatro")["Bankruptcy Trap"]["group"], "Traps")


class Stardew(unittest.TestCase):
    def test_progressive_items_go_step_by_step(self):
        items = guide("stardew")
        self.assertEqual(items["Progressive House"]["steps"], ["Kitchen", "Nursery and extra rooms", "Cellar"])
        self.assertEqual(items["Progressive Season"]["steps"], ["Summer", "Fall", "Winter"])
        self.assertEqual(items["Progressive Axe"]["steps"][0], "Copper Axe")

    def test_starting_without_tools_adds_the_basic_ones(self):
        entry = GUIDES["stardew"].describe("Progressive Axe", set(), {"start_without": ("Tools",)})
        self.assertEqual(entry[1][:2], ["Axe", "Copper Axe"])

    def test_the_run_decides_how_much_an_item_gives(self):
        text, _ = GUIDES["stardew"].describe("Progressive Backpack", set(), {"backpack_size": 6, "start_without": ()})
        self.assertIn("6 inventory slots", text)


class Balatro(unittest.TestCase):
    def test_the_wording_comes_from_the_game(self):
        with tempfile.TemporaryDirectory() as t:
            game = Path(t) / "Balatro.exe"
            with zipfile.ZipFile(game, "w") as z:
                z.writestr("localization/en-us.lua", WORDING)
            game.write_bytes(b"MZ a program first" + game.read_bytes())  # as on Windows
            items = guide("balatro", balatro=str(game))
        self.assertEqual(items["Joker"]["text"], "+4 Mult.")
        self.assertEqual(items["Ceremonial Dagger"]["text"], "When Blind is selected, destroy Joker to the right.")
        self.assertIn("Overstock: +1 card slot available in shop.", items["Overstock/Overstock Plus 1"]["text"])

    def test_without_the_game_it_says_why_there_is_less(self):
        for where in (None, "/nowhere/Balatro.love"):
            self.assertIn("Install Balatro", guide("balatro", balatro=where)["Joker"]["text"])

    def test_separate_lines_become_separate_sentences(self):
        self.assertEqual(balatro.readable(["{X:mult}X3{} Mult", "{C:green}1 in 1000{} chance to go", "{s:0.8}Applies all previous Stakes"], [], ("1 in",)),
                         "X3 Mult. 1 in 1000 chance to go. Applies all previous Stakes.")

    def test_how_far_along_it_is_is_left_out(self):
        self.assertEqual(balatro.readable(["every {C:attention}#1#{} [#2#] cards"], ["23", "23"]), "every 23 cards.")

    def test_a_blank_that_cannot_be_filled_is_not_shown(self):
        self.assertEqual(balatro.readable(["{C:mult}+#1#{} Mult for", "each card"], []), "")


class InARun(unittest.TestCase):
    def test_a_run_says_how_many_there_are_and_trims_steps_it_does_not_have(self):
        with tempfile.TemporaryDirectory() as t:
            made = solo_helper.generate({"game": "stardew", "settings": solo_helper.describe({"game": "stardew"})["defaults"], "out_dir": t})["file"]
            items = guide("stardew", game_file=made)
        house, rod = items["Progressive House"], items["Progressive Fishing Rod"]
        self.assertEqual((house["total"], len(house["steps"])), (3, 3))
        self.assertEqual((rod["total"], len(rod["steps"])), (4, 4))  # the fifth needs masteries
        self.assertEqual(items["Bomb Trap"]["total"] is None, False)

    def test_without_a_run_nothing_is_counted(self):
        self.assertIsNone(guide("stardew")["Progressive House"]["total"])


if __name__ == "__main__":
    unittest.main()
