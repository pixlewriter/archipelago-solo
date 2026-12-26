import json, os, re, subprocess, sys, tempfile, unittest, zipfile, zlib
from copy import deepcopy
from pathlib import Path

import solo_helper as h
from games import hitman

D = lambda: deepcopy(hitman.DEFAULTS)
validate = lambda s: h.validate({"settings": s})["problems"]


class Defaults(unittest.TestCase):
    def test_defaults_are_valid(self):
        self.assertEqual(validate(D()), [])

    def test_defaults_match_current_run(self):
        d = D()
        self.assertEqual(d["game_difficulty"], "professional")
        self.assertEqual((d["goal_mode"], d["goal_amount"]), ("number_of_completions", 10))
        self.assertEqual(len(d["missions"]), 20)
        self.assertNotIn("new_york", d["missions"])
        self.assertNotIn("haven_island", d["missions"])
        self.assertEqual(d["max_sanity_checks_per_level"], 15)
        self.assertEqual(d["starting_location"], "random")


class Describe(unittest.TestCase):
    def test_kinds_and_limits_come_from_the_mod(self):
        r = h.describe({})
        o = r["options"]
        self.assertEqual(o["goal_amount"], {"kind": "range", "choices": [], "min": 1, "max": 22, "default": 5})
        self.assertEqual(o["game_difficulty"]["kind"], "choice")
        self.assertIn("professional", o["game_difficulty"]["choices"])
        self.assertEqual(o["random_targets"]["kind"], "toggle")
        self.assertIn("No Agility", o["complications_weights"]["choices"])
        self.assertEqual(o["excluded_items"]["kind"], "items")
        self.assertEqual(len(r["levels"]), 22)
        self.assertGreater(len(r["items"]), 500)

    def test_choices_leave_out_aliases(self):
        self.assertEqual(h.describe({})["options"]["item_packages"]["choices"], ["off", "in_inventory", "in_itempool"])

    def test_app_keys_are_described_instead_of_the_mod_lists(self):
        o = h.describe({})["options"]
        for key in ("missions", "starting_location", "completion_checks", "rating_checks"):
            self.assertIn(key, o)
        for key in ("included_s1_locations", "levels_with_check_for_sa", "game_version",
                    "include_h2_gold_items", "include_h1goty_items", "local_items"):
            self.assertNotIn(key, o)

    def test_defaults_cover_every_described_option(self):
        r = h.describe({})
        self.assertEqual(set(r["options"]), set(r["defaults"]))

    def test_missing_game_means_hitman(self):
        self.assertEqual(h.describe({}), h.describe({"game": "hitman"}))

    def test_unknown_game_is_an_error(self):
        with self.assertRaisesRegex(ValueError, "Unknown game: chess"):
            h.describe({"game": "chess"})


class Yaml(unittest.TestCase):
    def test_random_start_leaves_out_final_mission(self):
        s = D() | {"goal_mode": "level_completion", "goal_level": "paris"}
        start = hitman.to_yaml_options(s)["starting_location"]
        self.assertNotIn("paris", start)
        self.assertEqual(len(start), 19)

    def test_random_start_ignores_final_mission_when_goal_has_none(self):
        self.assertEqual(len(hitman.to_yaml_options(D() | {"goal_level": "paris"})["starting_location"]), 20)

    def test_app_keys_become_mod_options(self):
        y = hitman.to_yaml_options(D() | {"missions": ["paris", "miami", "new_york", "berlin"],
                                    "completion_checks": False, "rating_checks": ["sa", "sna"],
                                    "starting_location": "miami"})
        self.assertEqual(y["included_s1_locations"], ["paris"])
        self.assertEqual(y["included_s2_locations"], ["miami"])
        self.assertEqual(y["included_s2_dlc_locations"], ["new_york"])
        self.assertEqual(y["included_s3_locations"], ["berlin"])
        self.assertEqual(y["levels_with_check_for_completion"], [])
        self.assertEqual(y["levels_with_check_for_sa"], ["all"])
        self.assertEqual(y["levels_with_check_for_so"], [])
        self.assertEqual(y["levels_with_check_for_sna"], ["all"])
        self.assertEqual(y["starting_location"], "miami")
        self.assertEqual(y["game_version"], "hitman_world_of_assassination")
        for key in ("missions", "completion_checks", "rating_checks"):
            self.assertNotIn(key, y)


class Validate(unittest.TestCase):
    def one(self, changes, section, message):
        self.assertEqual(validate(D() | changes), [{"section": section, "message": message}])

    def test_a_setting_the_mod_dropped_never_blocks_a_new_run(self):
        from games import hitman
        own = {"missions", "starting_location", "completion_checks", "rating_checks"}  # made by the helper itself
        for mode in ("number_of_completions", "level_completion"):
            whole = hitman.DEFAULTS | {"goal_mode": mode}
            for key in set(whole) - own:
                left = {k: v for k, v in whole.items() if k != key}
                self.assertEqual(h.validate({"settings": left}), {"problems": []}, key)
                hitman.to_yaml_options(left)

    def test_no_missions(self):
        self.one({"missions": []}, "Missions", "Include at least two missions.")

    def test_goal_amount_over_included(self):
        self.one({"goal_amount": 21}, "Goal", "You need 21 missions to win, but only 20 are included.")

    def test_goal_amount_with_sniper_assassin(self):
        self.one({"goal_amount": 20, "goal_rating": "sniper_assassin"}, "Goal",
                 "You need 20 missions to win, but only 19 can be finished with that rating.")

    def test_final_mission_is_start(self):
        self.one({"goal_mode": "level_completion", "goal_level": "paris", "starting_location": "paris"}, "Goal",
                 "The final mission can't also be the starting mission.")

    def test_carpathian_sniper_assassin(self):
        self.one({"goal_mode": "level_completion", "goal_level": "carpathian_mountains",
                  "goal_rating": "sniper_assassin"}, "Goal",
                 "Carpathian Mountains can't be finished with Sniper Assassin.")

    def test_start_not_included(self):
        self.one({"starting_location": "new_york"}, "Missions",
                 "The starting mission isn't one of your included missions.")

    def test_targets_min_over_max(self):
        self.one({"min_number_of_targets": 4}, "Missions", "The fewest targets can't be more than the most.")

    def test_complications_min_over_max(self):
        self.one({"min_number_of_complications": 3}, "Complications",
                 "The fewest complications can't be more than the most.")

    def test_no_complications_allowed(self):
        w = {k: 0 for k in D()["complications_weights"]}
        self.one({"complications_weights": w}, "Complications",
                 "Allow at least 2 complications, or turn them off.")

    def test_switched_off_features_are_not_checked(self):
        self.assertEqual(validate(D() | {"random_targets": False, "min_number_of_targets": 5,
                                         "random_complications": False, "min_number_of_complications": 5}), [])


class Process(unittest.TestCase):
    def test_stdout_is_only_json(self):
        lines = [json.dumps({"id": 1, "cmd": "describe", "args": {}}), "not json",
                 json.dumps({"id": 2, "cmd": "nope", "args": {}}),
                 json.dumps({"id": 3, "cmd": "validate", "args": {"settings": hitman.DEFAULTS}})]
        out = subprocess.run([sys.executable, h.__file__], input="\n".join(lines) + "\n",
                             capture_output=True, text=True, timeout=60).stdout
        replies = {r["id"]: r for r in map(json.loads, out.splitlines())}
        self.assertTrue(replies[1]["ok"])
        self.assertFalse(replies[2]["ok"])
        self.assertEqual(replies[3]["result"], {"problems": []})


def spoiler(game):
    with zipfile.ZipFile(game) as z:
        return z.read(next(n for n in z.namelist() if n.endswith("Spoiler.txt"))).decode("utf-8-sig").replace("\r\n", "\n")  # as Windows writes it


def write_save(game, pieces, status=0, checks=()):
    """An .apsave like the server writes, with some Contract Pieces received."""
    h.load()
    import pickle
    from NetUtils import ClientStatus, NetworkItem
    piece = hitman.contract_piece_id()
    items = [NetworkItem(piece, 1000 + i, 1, 1) for i in range(pieces)] + [NetworkItem(piece + 1, 5, 1, 0)]
    save = {"received_items": {(0, 1, True): items, (0, 1, False): items},
            "client_game_state": {(0, 1): ClientStatus(status)}, "location_checks": {(0, 1): set(checks)}}
    Path(game).with_suffix(".apsave").write_bytes(zlib.compress(pickle.dumps(save)))


class Games(unittest.TestCase):
    def test_missing_lists_unchecked_places_by_name(self):
        game = self.make()
        before = h.missing({"game_file": game})
        self.assertEqual(before["difficulty"], "normal")
        self.assertEqual(len(before["names"]), h.progress({"game_file": game})["total"])
        _, world, made, _ = h.open_run({"game_file": game})
        first = min(made["locations"][1])
        write_save(game, 0, checks=[first])
        self.assertEqual(set(before["names"]) - set(h.missing({"game_file": game})["names"]), {world.location_id_to_name[first]})

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self.tmp.name) / "a game folder"
        self.dir.mkdir()
        self.addCleanup(self.tmp.cleanup)

    def make(self, **changes):
        return h.generate({"settings": D() | changes, "out_dir": str(self.dir)})["file"]

    def test_spoiler_log_reads_every_part(self):
        game = self.make()
        log = h.spoiler({"game_file": game})
        self.assertEqual(len(log["places"]), h.progress({"game_file": game})["total"])
        self.assertIn({"name": "Goal Amount", "value": "10"}, log["settings"])
        self.assertTrue(log["starting"][0].startswith("Level - "))
        self.assertEqual(log["steps"][0][0], {"place": "", "item": log["starting"][0], "kind": "key"})
        self.assertEqual(log["more"], [])

    def test_spoiler_text_with_separators_in_names(self):
        text = ("Archipelago\n\nPlayers:                         1\nAre you sure?:                   No\nEmpty:\n\n\n"
                "Community Center (S-WBZmiPaQ):\n\t[Pantry] Dry Bundle (1 required):\n\t\t1x Corn\n\n\nStarting Items:\n\nA: B\n\n"
                "Locations:\n\nMine: Deep: Power: Wind\n\nPlaythrough:\n\n0: {\n\n}\n1: {\n  Mine: Deep: Power: Wind\n  Boss: Boss\n}\n\nPaths:\n\nX\n")
        expected = {
            "settings": [{"name": "Are you sure?", "value": "No"}],
            "more": [{"title": "Community Center", "lines": ["[Pantry] Dry Bundle (1 required):", "\t1x Corn"]}],
            "steps": [[("Mine: Deep", "Power: Wind"), ("Boss", "Boss")]]}
        self.assertEqual(h.read_spoiler(text, {"Mine: Deep"}), expected)
        self.assertEqual(h.read_spoiler(text.replace("\n", "\r\n"), {"Mine: Deep"}), expected)

    def test_a_run_without_a_text_log_still_lists_its_places(self):
        game = Path(self.make())
        with zipfile.ZipFile(game) as z:
            kept = {n: z.read(n) for n in z.namelist() if not n.endswith("Spoiler.txt")}
        with zipfile.ZipFile(game, "w") as z:
            for n, d in kept.items():
                z.writestr(n, d)
        log = h.spoiler({"game_file": str(game)})
        self.assertGreater(len(log["places"]), 100)
        self.assertEqual((log["steps"], log["settings"]), ([], []))

    def test_generate_defaults(self):
        before = sorted(os.listdir(h.ARCHIPELAGO / "output"))
        game = self.make()
        self.assertEqual([p.name for p in self.dir.iterdir()], [Path(game).name])
        self.assertRegex(Path(game).name, r"^AP_\d+\.zip$")
        self.assertEqual(h.progress({"game_file": game}),
                         {"goal_mode": "number_of_completions", "done": 0, "needed": 10, "complete": False,
                          "difficulty": "professional", "detail": "professional", "checks": 0,
                          "total": h.progress({"game_file": game})["total"]})
        self.assertGreater(h.progress({"game_file": game})["total"], 100)
        self.assertEqual(sorted(os.listdir(h.ARCHIPELAGO / "output")), before)

    def test_every_setting_reaches_the_game(self):
        described = h.describe({})
        changed = D()
        for key, o in described["options"].items():
            old = changed[key]
            if o["kind"] == "toggle":
                changed[key] = not old
            elif o["kind"] == "choice" and key != "goal_mode":
                changed[key] = next(c for c in o["choices"] if c not in (old, "random"))
            elif o["kind"] == "range":
                changed[key] = old + 1
            elif o["kind"] == "counter":
                changed[key] = {k: (0 if v else 3) for k, v in old.items()}
        fillers = [i for i in described["items"] if i.startswith("Melee - ")][:3]
        changed |= {"excluded_items": fillers[:1], "excluded_starting_items": fillers[1:2],
                    "prioritized_filler": fillers[2:], "rating_checks": ["sa", "so", "saso", "sna"],
                    "missions": [m for m in D()["missions"] if m != "bangkok"] + ["new_york"],
                    "starting_location": "miami", "goal_mode": "contract_collection",
                    "random_targets": True, "random_complications": True,
                    "enable_itemsanity": True, "enable_disguisesanity": True, "completion_checks": True,
                    # masks nothing: both stay below their maximum
                    "min_number_of_targets": 2, "min_number_of_complications": 2}
        self.assertEqual(validate(changed), [])
        text = spoiler(self.make(**changed))
        for key, value in hitman.to_yaml_options(changed).items():
            t = hitman.mod_options()[key]
            option = t.from_any(value)
            line = re.search("^" + re.escape(getattr(t, "display_name", key) + ":") + r"[ ]*(.*)$", text, re.M)
            self.assertIsNotNone(line, key)
            self.assertEqual(line[1].strip(), str(option.current_option_name).strip(), key)

    def test_random_start_is_an_included_mission(self):
        self.assertRegex(spoiler(self.make(missions=["paris", "miami"], goal_amount=2)),
                         r"Starting Level: +(Paris|Miami)")

    def test_failed_generation_leaves_nothing(self):
        with self.assertRaises(ValueError) as e:
            self.make(goal_amount=21)
        self.assertIn("Not enough levels enabled for chosen Goal Amount.", str(e.exception))
        self.assertNotIn("Traceback", str(e.exception))
        self.assertEqual(list(self.dir.iterdir()), [])

    def test_progress_for_each_goal_mode(self):
        for mode, needed in (("contract_collection", 5), ("contract_collection_level_completion", 5),
                             ("number_of_completions", 10), ("level_completion", 1)):
            with self.subTest(mode):
                game = self.make(goal_mode=mode)
                write_save(game, pieces=2, checks=(1, 2, 3))
                p = h.progress({"game_file": game})
                self.assertEqual((p["goal_mode"], p["done"], p["needed"], p["complete"], p["checks"]),
                                 (mode, 0 if mode == "level_completion" else 2, needed, False, 3))
                write_save(game, pieces=2, status=30)
                self.assertTrue(h.progress({"game_file": game})["complete"])
                if mode == "level_completion":
                    self.assertEqual(h.progress({"game_file": game})["done"], 1)

    def test_progress_reads_each_difficulty(self):
        for d in ("casual", "professional", "master"):
            self.assertEqual(h.progress({"game_file": self.make(game_difficulty=d)})["difficulty"], d)

    def test_progress_with_damaged_save(self):
        game = self.make()
        save = Path(game).with_suffix(".apsave")
        write_save(game, 2)
        save.write_bytes(save.read_bytes()[:20])
        damaged = save.read_bytes()
        with self.assertRaises(ValueError):
            h.progress({"game_file": game})
        self.assertEqual(save.read_bytes(), damaged)


if __name__ == "__main__":
    unittest.main()
