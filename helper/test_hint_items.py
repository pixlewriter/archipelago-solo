import collections, tempfile, unittest
from pathlib import Path

import solo_helper
from fake_website import made_game, read_game

GROUPS = {"hitman": {"Missions", "Gear", "Outfits", "Places", "Other"}, "balatro": {"Jokers", "Cards", "Decks", "Stakes", "Vouchers", "Packs", "Other"},
          "shapez": {"Buildings", "Upgrades", "Other"}, "terraria": {"Bosses", "Rewards", "Other"},
          "stardew": {"Weapons", "Recipes", "Seeds", "Buildings", "Friendship", "Resource packs", "Other"}}


class Listed(unittest.TestCase):
    def setUp(self):
        self.folder = self.enterContext(tempfile.TemporaryDirectory())

    def real(self, game):
        """A run as the app creates it: every copy counted, traps left out, no word about places."""
        made = solo_helper.generate({"game": game, "settings": solo_helper.describe({"game": game})["defaults"], "out_dir": self.folder})["file"]
        r = solo_helper.hint_items({"game": game, "game_file": made, "slot": 1})
        there = collections.Counter(i for i, owner, flags in read_game(Path(made).read_bytes())["locations"][1].values() if owner == 1 and not flags & 4)
        self.assertTrue(r["known"])
        self.assertEqual({i["id"]: i["count"] for i in r["items"]}, there)
        self.assertLessEqual({i["group"] for i in r["items"]}, GROUPS[game])
        self.assertTrue(all(set(i) == {"id", "name", "group", "count"} and i["name"] for i in r["items"]))

    def test_hitman(self): self.real("hitman")
    def test_balatro(self): self.real("balatro")
    def test_shapez(self): self.real("shapez")
    def test_terraria(self): self.real("terraria")
    def test_stardew(self): self.real("stardew")

    def test_only_this_players_items_and_shared_ones(self):
        file = made_game(self.folder, [("Robin", "shapez", {1: (20001, 1, 1), 2: (20002, 2, 1)}), ("Sam", "shapez", {1: (20001, 1, 0), 2: (20003, 3, 1), 3: (20001, 1, 4)})],
                         groups=[("Both", "shapez", [1, 2])])
        r = solo_helper.hint_items({"game": "shapez", "game_file": str(file), "slot": 1})
        self.assertEqual({i["id"]: i["count"] for i in r["items"]}, {20001: 2, 20003: 1})
        r = solo_helper.hint_items({"game": "shapez", "game_file": str(file), "slot": 2})
        self.assertEqual({i["id"]: i["count"] for i in r["items"]}, {20002: 1, 20003: 1})

    def test_a_joined_run_lists_the_whole_game(self):
        for game, groups in GROUPS.items():
            r = solo_helper.hint_items({"game": game, "game_file": None})
            self.assertFalse(r["known"])
            self.assertTrue(all(i["count"] is None for i in r["items"]))
            self.assertEqual({i["group"] for i in r["items"]}, groups)
            self.assertFalse([i["name"] for i in r["items"] if i["name"].endswith("Trap")])

    def test_groups(self):
        def group(game, name):
            return next(i["group"] for i in solo_helper.hint_items({"game": game})["items"] if i["name"] == name)
        for game, name, want in (("hitman", "Level - ICA Facility", "Missions"), ("hitman", "Suit - Solstice Suit", "Outfits"), ("hitman", "Melee - Bat Shuriken", "Gear"),
                                 ("hitman", "Hidden Stash - Miami - Podium Storage", "Places"), ("hitman", "Contract Piece", "Other"),
                                 ("balatro", "Mime", "Jokers"), ("balatro", "The Sun", "Cards"), ("balatro", "Red Deck", "Decks"), ("balatro", "White Stake", "Stakes"),
                                 ("balatro", "Blue Deck Gold Stake", "Stakes"), ("balatro", "Mega Arcana Pack", "Packs"), ("balatro", "Paint Brush/Palette 1", "Vouchers"),
                                 ("shapez", "Cutter", "Buildings"), ("shapez", "Big Miner Upgrade", "Upgrades"), ("shapez", "Level Shapes Bundle", "Other"),
                                 ("terraria", "Post-Skeletron", "Bosses"), ("terraria", "Reward: Blindfold", "Rewards"), ("terraria", "Hardmode", "Other"),
                                 ("stardew", "Resource Pack: 15 Mixed Seeds", "Resource packs"), ("stardew", "Red Plate Recipe", "Recipes"), ("stardew", "Rusty Key", "Other")):
            self.assertEqual(group(game, name), want, name)
