import json, os, subprocess, sys, unittest
from copy import deepcopy

import solo_helper as h

D = lambda: deepcopy(h.DEFAULTS)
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


class Yaml(unittest.TestCase):
    def test_random_start_leaves_out_final_mission(self):
        s = D() | {"goal_mode": "level_completion", "goal_level": "paris"}
        start = h.to_yaml_options(s)["starting_location"]
        self.assertNotIn("paris", start)
        self.assertEqual(len(start), 19)

    def test_random_start_ignores_final_mission_when_goal_has_none(self):
        self.assertEqual(len(h.to_yaml_options(D() | {"goal_level": "paris"})["starting_location"]), 20)

    def test_app_keys_become_mod_options(self):
        y = h.to_yaml_options(D() | {"missions": ["paris", "miami", "new_york", "berlin"],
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
                 json.dumps({"id": 3, "cmd": "validate", "args": {"settings": h.DEFAULTS}})]
        out = subprocess.run([sys.executable, h.__file__], input="\n".join(lines) + "\n",
                             capture_output=True, text=True, timeout=60).stdout
        replies = {r["id"]: r for r in map(json.loads, out.splitlines())}
        self.assertTrue(replies[1]["ok"])
        self.assertFalse(replies[2]["ok"])
        self.assertEqual(replies[3]["result"], {"problems": []})


if __name__ == "__main__":
    unittest.main()
