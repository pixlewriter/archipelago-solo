"""Settings, creation and progress for the games that use their Archipelago world as it is."""
import os, re, tempfile, unittest, zipfile, zlib
from pathlib import Path

import solo_helper as h
from generic import ARCHIPELAGO, load
from test_solo_helper import spoiler

# Values that a test needs instead of simply "something else than the default".
CHANGES = {
    "shapez": {"goal": "mam", "goal_amount": 28, "include_achievements": True, "lock_belt_and_extractor": False},
    "terraria": {"goal": "golem"},
    "stardew": {"goal": "bottom_of_the_mines", "farm_type": "standard", "accessibility": "minimal",
                "exclude_ginger_island": False, "special_order_locations": "board"},
}
CHANGES["balatro"] = {"include_decksMode": "number", "include_deckNumber": 9, "include_stakesMode": "number",
                      "decks_win_goal": 5, "minimum_price": 2, "maximum_price": 11}
LETTERS = {"balatro": "B", "shapez": "Z", "terraria": "T", "stardew": "S"}


def with_something_else(described, changes):
    out = dict(described["defaults"])
    for key, o in described["options"].items():
        old = out[key]
        if o["kind"] == "toggle":
            out[key] = not old
        elif o["kind"] == "choice":
            out[key] = next(c for c in o["choices"] if c not in (old, "random"))
        elif o["kind"] == "range":
            out[key] = old + 1 if old < o["max"] else old - 1
        elif o["kind"] == "set":
            out[key] = [c for c in o["choices"] if c not in old][:1]
    return out | changes


def world(game):
    load()
    from worlds.AutoWorld import AutoWorldRegister
    return AutoWorldRegister.world_types[h.GAMES[game].WORLD]


class Base:
    game = ""

    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.dir = Path(tmp.name) / "a gäme folder"
        self.dir.mkdir()

    def make(self, settings):
        return h.generate({"game": self.game, "settings": settings, "out_dir": str(self.dir)})

    def write_save(self, game, checks, status=0):
        import pickle
        from NetUtils import ClientStatus
        save = {"received_items": {}, "client_game_state": {(0, 1): ClientStatus(status)}, "location_checks": {(0, 1): set(checks)}}
        Path(game).with_suffix(".apsave").write_bytes(zlib.compress(pickle.dumps(save)))

    def test_the_spoiler_log_lists_every_place(self):
        game = self.make(h.describe({"game": self.game})["defaults"])["file"]
        _, _, made, _ = h.open_run({"game": self.game, "game_file": game})
        first = min(made["locations"][1])
        self.write_save(game, [first])
        log = h.spoiler({"game": self.game, "game_file": game})
        names = world(self.game).location_id_to_name
        self.assertEqual(sorted(p["place"] for p in log["places"]), sorted(names[i] for i in made["locations"][1]))
        self.assertEqual([p["place"] for p in log["places"] if p["found"]], [names[first]])
        items = {names[i]: world(self.game).item_id_to_name[v[0]] for i, v in made["locations"][1].items()}
        self.assertEqual({p["place"]: p["item"] for p in log["places"]}, items)
        text = spoiler(game)
        for p in log["places"]:
            self.assertIn(f"\n{p['place']}: {p['item']}\n", text)
        self.assertTrue(log["steps"])
        for step in log["steps"]:
            self.assertTrue(step)
            for e in step:
                self.assertIn(f"  {e['place']}: {e['item']}\n" if e["place"] else f"  {e['item']}\n", text)
                if e["place"] in items:
                    self.assertEqual(e["item"], items[e["place"]])
        self.assertEqual(sum(map(len, log["steps"])), sum(l.startswith("  ") and bool(l.strip()) for l in
                                                          text.split("\nPlaythrough:")[1].split("\nPaths:")[0].splitlines()))
        shown = [s["name"] for s in log["settings"]]
        self.assertIn("Accessibility", shown)
        self.assertNotIn("Players", shown)
        self.assertTrue(all(s["value"] for s in log["settings"]))

    def test_hidden_options_are_not_offered(self):
        d = h.describe({"game": self.game})
        self.assertEqual(set(d["options"]), set(d["defaults"]))
        hidden = {"death_link", "local_items", "non_local_items", "start_inventory", "start_inventory_from_pool", "start_hints",
                  "start_location_hints", "exclude_locations", "priority_locations", "item_links", "plando_items",
                  "progression_balancing"} | self.also_hidden
        self.assertEqual(set(d["options"]) & hidden, set())
        for key, o in d["options"].items():
            self.assertIn(o["kind"], ("toggle", "choice", "range", "set"), key)
            self.assertTrue(o["label"], key)
            self.assertNotIn("\n", o["help"], key)
            if o["kind"] in ("choice", "set"):
                self.assertTrue(o["choices"], key)

    def test_player_name_is_short_and_new_each_time(self):
        d = h.describe({"game": self.game})["defaults"]
        names = [h.GAMES[self.game].player(d)["name"] for _ in range(2)]
        for n in names:
            self.assertRegex(n, rf"^{LETTERS[self.game]}-[A-Za-z0-9]{{8}}$")
        self.assertNotEqual(*names)

    def test_defaults_create_a_game_and_progress_counts(self):
        before = sorted((ARCHIPELAGO / "output").glob("*"))
        d = h.describe({"game": self.game})["defaults"]
        self.assertEqual(h.validate({"game": self.game, "settings": d}), {"problems": []})
        made = self.make(d)
        self.assertEqual([p.name for p in self.dir.iterdir()], [Path(made["file"]).name])
        with zipfile.ZipFile(made["file"]) as z:  # the name the server will accept
            data = z.read(next(n for n in z.namelist() if n.endswith(".archipelago")))
        from Utils import restricted_loads
        self.assertEqual(restricted_loads(zlib.decompress(data[1:]))["slot_info"][1].name, made["player"])
        ask = {"game": self.game, "game_file": made["file"]}
        p = h.progress(ask)
        self.assertEqual((p["goal_mode"], p["done"], p["complete"], p["detail"]), ("checks", 0, False, ""))
        self.assertEqual(p["needed"], p["total"])
        self.assertGreater(p["total"], 10)
        self.write_save(made["file"], (1, 2, 3))
        self.assertEqual(h.progress(ask), p | {"done": 3, "checks": 3})
        self.write_save(made["file"], (1, 2, 3), status=30)
        self.assertTrue(h.progress(ask)["complete"])
        self.assertEqual(sorted((ARCHIPELAGO / "output").glob("*")), before)

    def test_a_setting_the_world_dropped_never_blocks_a_new_run(self):
        defaults = h.describe({"game": self.game})["defaults"]
        for key in defaults:
            left = {k: v for k, v in defaults.items() if k != key}
            self.assertEqual(h.validate({"game": self.game, "settings": left}), {"problems": []}, key)

    def test_received_items_have_names_and_sources(self):
        made = self.make(h.describe({"game": self.game})["defaults"])
        ask = {"game": self.game, "game_file": made["file"]}
        with zipfile.ZipFile(made["file"]) as z:
            data = z.read(next(n for n in z.namelist() if n.endswith(".archipelago")))
        from NetUtils import NetworkItem
        from Utils import restricted_loads
        from worlds.AutoWorld import AutoWorldRegister
        made_data = restricted_loads(zlib.decompress(data[1:]))
        place, (item, _, flags) = next(iter(made_data["locations"][1].items()))
        world = AutoWorldRegister.world_types[h.GAMES[self.game].WORLD]
        started = len(made_data["precollected_items"][1])
        before = h.received(ask)
        self.assertEqual(len(before["items"]), started)
        self.assertTrue(all(i["source"] == "Starting item" for i in before["items"]))
        import pickle
        save = {"received_items": {(0, 1, True): [NetworkItem(item, place, 1, flags), NetworkItem(item, -1, 0, 0)],
                                   (0, 1, False): []}}
        Path(made["file"]).with_suffix(".apsave").write_bytes(zlib.compress(pickle.dumps(save)))
        after = h.received(ask)
        name = world.item_id_to_name[item]
        self.assertEqual(after["items"][started:], [
            {"item": name, "source": world.location_id_to_name[place], "kind": after["kinds"].get(name, "")},
            {"item": name, "source": "Sent by the server", "kind": after["kinds"].get(name, "")}])
        self.assertLessEqual(set(after["kinds"].values()), {"key", "useful", "trap"})

    def test_every_setting_reaches_the_game(self):
        s = with_something_else(h.describe({"game": self.game}), CHANGES[self.game])
        self.assertEqual(h.validate({"game": self.game, "settings": s}), {"problems": []})
        text = spoiler(self.make(s)["file"])
        for key, value in h.GAMES[self.game].player(s)[world(self.game).game].items():
            option = world(self.game).options_dataclass.type_hints[key].from_any(value)
            line = re.search("^" + re.escape(getattr(option, "display_name", key) + ":") + r"[ ]*(.*)$", text, re.M)
            self.assertIsNotNone(line, key)
            self.assertEqual(line[1].strip(), str(option.current_option_name).strip(), key)

    def test_failed_creation_gives_a_reason_and_no_file(self):
        d = h.describe({"game": self.game})["defaults"]
        with self.assertRaises(ValueError) as e:
            self.make(d | {"goal": "nonsense"})
        self.assertIn("nonsense", str(e.exception))
        self.assertNotIn("Traceback", str(e.exception))
        self.assertEqual(list(self.dir.iterdir()), [])


class Shapez(Base, unittest.TestCase):
    game, also_hidden = "shapez", {"complexity_growth_gradient"}

    def test_known_conflicts(self):
        d = h.describe({"game": "shapez"})["defaults"]
        check = lambda **c: h.validate({"game": "shapez", "settings": d | c})["problems"]
        self.assertEqual(check(goal="mam", goal_amount=26), [
            {"section": "Goal", "message": "With this goal, the amount must be at least 27."}])
        self.assertEqual(check(goal="vanilla", goal_amount=26), [])
        self.assertEqual(check(lock_belt_and_extractor=True, include_achievements=False), [
            {"section": "Extras", "message": "Locking belts and extractors needs achievements turned on."}])

    def test_named_amounts(self):
        o = h.describe({"game": "shapez"})["options"]["goal_amount"]
        self.assertEqual(o["named"]["recommended_mam"], 50)


class Terraria(Base, unittest.TestCase):
    game, also_hidden = "terraria", {"calamity", "getfixedboi"}

    def test_mod_switches_never_reach_the_yaml(self):
        d = h.describe({"game": "terraria"})
        mods = {"mod_recipe_browser", "mod_boss_checklist", "mod_magic_storage", "mod_ore_excavator"}
        self.assertEqual({k for k in d["options"] if k.startswith("mod_")}, mods)
        self.assertTrue(all(d["defaults"][m] is True for m in mods))
        made = h.GAMES["terraria"].player(d["defaults"])["Terraria"]
        self.assertEqual({k for k in made if k.startswith("mod_")}, set())

    def test_no_calamity_goals(self):
        self.assertEqual(h.describe({"game": "terraria"})["options"]["goal"]["choices"], [
            "mechanical_bosses", "plantera", "golem", "empress_of_light", "lunatic_cultist", "moon_lord", "zenith"])


class Stardew(Base, unittest.TestCase):
    game, also_hidden = "stardew", {"mods", "custom_logic", "gifting", "jojapocalypse", "joja_start_price", "joja_end_price",
                                    "joja_pricing_pattern", "joja_purchases_for_membership", "joja_are_you_sure",
                                    "trap_items", "bundle_plando", "trap_distribution"}

    def test_random_farm_is_the_default(self):
        o = h.describe({"game": "stardew"})["options"]["farm_type"]
        self.assertEqual((o["default"], o["choices"][0]), ("random", "random"))

    def test_unlimited_money_is_offered(self):
        self.assertEqual(h.describe({"game": "stardew"})["options"]["starting_money"]["named"]["unlimited"], -1)


class Balatro(Base, unittest.TestCase):
    game, also_hidden = "balatro", {"forceyaml", "deathlink", "custom_tarot_bundles", "custom_planet_bundles",
                                    "custom_spectral_bundles", "filler_jokers"}

    def test_no_custom_bundles(self):
        o = h.describe({"game": "balatro"})["options"]
        for key in ("tarot_bundle", "planet_bundle", "spectral_bundle"):
            self.assertEqual(o[key]["choices"], ["individual", "one_bundle"])

    def test_one_stake_is_picked_for_the_goal(self):
        d = h.describe({"game": "balatro"})
        o = d["options"]["required_stake_for_goal"]
        self.assertEqual((o["kind"], o["default"], o["choices"][0], o["choices"][-1]),
                         ("choice", "White Stake", "White Stake", "Gold Stake"))
        made = h.GAMES["balatro"].player(d["defaults"])["Balatro"]
        self.assertEqual(made["required_stake_for_goal"], ["White Stake"])

    def test_known_conflicts(self):
        d = h.describe({"game": "balatro"})["defaults"]
        check = lambda **c: [p["message"] for p in h.validate({"game": "balatro", "settings": d | c})["problems"]]
        self.assertEqual(check(), [])
        self.assertEqual(check(minimum_price=11, maximum_price=10), ["The lowest price is above the highest price."])
        few = {"include_decksMode": "choose", "include_deckChoice": ["Red Deck", "Blue Deck"]}
        self.assertEqual(check(**few), ["The goal needs 4 decks, but only 2 are included."])
        self.assertEqual(check(goal="beat_ante", **few), [])
        self.assertEqual(check(goal="beat_unique_decks", unique_deck_win_goal=5, **few),
                         ["The goal needs 5 wins, but there are only 4 deck and stake combinations."])
        self.assertEqual(check(goal="beat_ante", include_decksMode="choose", include_deckChoice=[]), ["Choose at least one deck."])
        self.assertEqual(check(goal="beat_ante", include_stakesList=[]), ["Choose at least one stake."])
        self.assertEqual(check(goal="beat_decks_on_stake", required_stake_for_goal="Gold Stake"),
                         ["Gold Stake isn't one of the included stakes."])


if __name__ == "__main__":
    unittest.main()
