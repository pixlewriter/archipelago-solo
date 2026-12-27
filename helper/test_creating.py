import json, os, stat, tempfile, unittest, zipfile
from pathlib import Path

import creating, shared, solo_helper, website
from unittest import mock

from fake_website import FakeWebsite, made_game, read_game
from games import GAMES

SHAPEZ = "name: {}\ngame: shapez\nshapez:\n  goal: vanilla\n"


class Base(unittest.TestCase):
    def setUp(self):
        self.folder = Path(self.enterContext(tempfile.TemporaryDirectory()))

    def file(self, text, name="friend.yaml"):
        f = self.folder / name
        f.write_bytes(text if isinstance(text, bytes) else text.encode())
        return str(f)

    def settings(self, game): return solo_helper.describe({"game": game})["defaults"]


class Files(Base):
    def read(self, text): return creating.player_file({"path": self.file(text)})["players"]

    def test_usual_files_are_read(self):
        sam = [{"name": "Sam", "game": "shapez", "kind": "shapez"}]
        for text in (SHAPEZ.format("Sam"), SHAPEZ.format("Sam").replace("\n", "\r\n"), "\ufeff" + SHAPEZ.format("Sam"), SHAPEZ.format("' Sam '")):
            with self.subTest(text):
                self.assertEqual(self.read(text), sam)
        two = self.read(SHAPEZ.format("Sam") + "---\n" + "name: Alex\ngame: VVVVVV\nVVVVVV: {}\n---\n")
        self.assertEqual(two, sam + [{"name": "Alex", "game": "VVVVVV", "kind": None}])

    def test_unusable_files_say_why(self):
        for text, why in ((b"PK\x03\x04\x00\xff", "This isn't an Archipelago settings file."), ("a: [", "This isn't an Archipelago settings file."),
                          ("just words", "This isn't an Archipelago settings file."), ("", "This isn't an Archipelago settings file."),
                          ("#" * (1 << 20) + "\n" + SHAPEZ.format("Sam"), "This file is too big to be a settings file."),
                          ("game: shapez\n", "This file has no player name."), (SHAPEZ.format("''"), "This file has no player name."),
                          (SHAPEZ.format("'Sam{number}'"), "Names can't have { } or % in them."), (SHAPEZ.format("Sam%number%"), "Names can't have { } or % in them."),
                          (SHAPEZ.format("A" * 17), "Names can have up to 16 characters."),
                          ("name: Sam\n", "This file doesn't say which game it's for."),
                          ("name: Sam\ngame: {shapez: 1, VVVVVV: 1}\n", "This file picks its game at random. Ask for one with a single game."),
                          ("name: Sam\ngame: Unknown Quest\n", "Unknown Quest isn't installed in your Archipelago.")):
            with self.subTest(why), self.assertRaises(ValueError) as e:
                self.read(text)
            self.assertEqual(str(e.exception), why)
        with self.assertRaisesRegex(ValueError, "^This file can't be read.$"):
            creating.player_file({"path": str(self.folder / "nothing.yaml")})


class Creating(Base):
    def make(self, game="terraria", name="Robin", files=(), deaths=False, price=None):
        self.out = self.folder / "out"
        self.out.mkdir(exist_ok=True)
        return creating.generate_shared({"game": game, "settings": self.settings(game), "name": name, "shared_deaths": deaths,
                                       "files": list(files), "out_dir": str(self.out)} | ({"hint_cost": price} if price is not None else {}))

    def test_a_saved_settings_file_works_for_a_friend(self):
        for game in GAMES:
            path = str(self.folder / f"{game}.yaml")
            creating.export({"game": game, "settings": self.settings(game), "name": "Sam", "shared_deaths": False, "path": path})
            self.assertEqual(creating.player_file({"path": path})["players"], [{"name": "Sam", "game": GAMES[game].WORLD, "kind": game}])
        made = self.make(files=[str(self.folder / "shapez.yaml")])
        self.assertEqual(made["players"], [{"name": "Robin", "game": "Terraria"}, {"name": "Sam", "game": "shapez"}])
        self.assertEqual([made["slot"], Path(made["file"]).stem], [1, "AP_" + made["seed"]])

    def test_the_player_number_is_the_real_one(self):
        made = self.make(name="Zoe", files=[self.file(SHAPEZ.format("Alex") + "---\n" + SHAPEZ.format("Sam"))])
        self.assertEqual(made["players"][made["slot"] - 1], {"name": "Zoe", "game": "Terraria"})
        self.assertEqual(sorted(p["name"] for p in made["players"]), ["Alex", "Sam", "Zoe"])
        self.assertEqual(read_game(Path(made["file"]).read_bytes())["slot_info"][made["slot"]].name, "Zoe")

    def test_the_hint_price_is_in_the_game(self):
        host = creating.ARCHIPELAGO / "host.yaml"
        before = host.read_bytes()
        usual = None
        for price in (None, 5, 0):
            made = self.make(files=[self.file(SHAPEZ.format("Sam"))], price=price)
            options = read_game(Path(made["file"]).read_bytes())["server_options"]
            usual = usual or options
            self.assertEqual(options, usual if price is None else usual | {"hint_cost": price})
        self.assertEqual(host.read_bytes(), before)

    def test_names_have_to_differ(self):
        with self.assertRaisesRegex(ValueError, "^Two players are called Robin.$"):
            self.make(files=[self.file(SHAPEZ.format("ROBIN"))])
        with self.assertRaisesRegex(ValueError, "^Names can have up to 16 characters.$"):
            self.make(name="A" * 17, files=[self.file(SHAPEZ.format("Sam"))])
        with self.assertRaisesRegex(ValueError, "^A shared game needs at least two players.$"):
            self.make()

    def test_impossible_settings_name_their_player(self):
        with self.assertRaisesRegex(ValueError, "^Sam's settings can't be used: .*nonsense"):
            self.make(files=[self.file(SHAPEZ.format("Sam").replace("vanilla", "nonsense"))])
        self.assertEqual(list(self.out.iterdir()), [])

    def test_shared_deaths_reach_the_game(self):
        self.assertEqual({g for g in GAMES if solo_helper.describe({"game": g})["shared_deaths"]}, {"balatro", "terraria", "stardew"})
        import yaml
        for game, key in (("balatro", "deathlink"), ("terraria", "death_link"), ("stardew", "death_link")):
            for on in (True, False):
                path = self.folder / "x.yaml"
                creating.export({"game": game, "settings": self.settings(game), "name": "Sam", "shared_deaths": on, "path": str(path)})
                self.assertEqual(yaml.safe_load(path.read_text())[GAMES[game].WORLD].get(key, False), on, game)
        made = self.make(files=[self.file(SHAPEZ.format("Sam"))], deaths=True)
        self.assertTrue(read_game(Path(made["file"]).read_bytes())["slot_data"][made["slot"]]["deathlink"])

    def test_the_spoiler_log_is_about_one_player(self):
        made = self.make(name="Zoe", files=[self.file(SHAPEZ.format("Alex"))])
        me = made["slot"]
        data = read_game(Path(made["file"]).read_bytes())
        (self.out / "shared.json").write_text(json.dumps({"found": [min(data["locations"][me])]}))
        log = solo_helper.spoiler({"game": "terraria", "game_file": made["file"], "slot": me})
        self.assertEqual(len(log["places"]), len(data["locations"][me]))
        self.assertEqual(sum(p["found"] for p in log["places"]), 1)
        self.assertEqual(sum(p["item"].endswith(" (for Alex)") for p in log["places"]), sum(v[1] != me for v in data["locations"][me].values()))
        flags = {v[0]: v[2] for v in data["locations"][me].values() if v[1] != me}
        self.assertEqual({p["kind"] for p in log["places"] if p["item"].endswith(" (for Alex)")},
                         {"trap" if f & 4 else "key" if f & 1 else "useful" if f & 2 else "" for f in flags.values()})
        self.assertFalse([p for p in log["places"] if "(Zoe)" in p["place"] + p["item"]])
        self.assertIn("Goal", {s["name"] for s in log["settings"]})
        self.assertNotIn("Shapesanity amount", {s["name"] for s in log["settings"]})
        steps = [e for s in log["steps"] for e in s]
        own = {p["place"]: p["item"] for p in log["places"]}
        self.assertTrue([e for e in steps if e["place"] in own and e["item"] == own[e["place"]]])
        self.assertTrue([e for e in steps if e["place"].endswith(" (Alex)")])
        self.assertFalse([e for e in steps if "(Zoe)" in e["place"] + e["item"]])


class Uploading(Base):
    def setUp(self):
        super().setUp()
        self.site = self.enterContext(FakeWebsite())
        self.addCleanup(setattr, shared, "SITE", shared.SITE)
        shared.SITE = self.site.url
        self.session, self.n = self.folder / "support" / "session", 0
        self.session.parent.mkdir()
        self.run_dir = self.game()

    def game(self, name="run", seed="12345", **more):
        d = self.folder / "Games" / name
        d.mkdir(parents=True)
        file = made_game(d, [("Robin", "Meadow", {1001: (1, 2, 1)}), ("Sam", "Quarry", {})], seed=seed, **more)
        with zipfile.ZipFile(file, "a") as z:
            z.writestr("AP_12345_P2_Sam.apmc", b"\x00\x01")
        return d

    def make(self, folder=None): return creating.make_room({"run_dir": str(folder or self.run_dir), "session_file": str(self.session)})

    def counts(self): return len(self.site.seeds), len(self.site.rooms)

    def test_the_game_is_uploaded_without_its_secrets(self):
        before = {f.name: f.read_bytes() for f in self.run_dir.iterdir()}
        r = self.make()
        self.assertEqual(self.site.rooms[r["room"]].tracker, r["tracker"])
        (_, _, names), = self.site.seeds.values()
        self.assertEqual(sorted(names), ["AP_12345.archipelago", "AP_12345_P2_Sam.apmc"])
        self.assertEqual({k: (self.run_dir / k).read_bytes() for k in before}, before)
        self.assertEqual(self.make(), r)  # asking again changes nothing
        self.assertEqual(self.counts(), (1, 1))

    def test_a_lost_reply_makes_nothing_twice(self):
        for path in ("/uploads", "/new_room"):
            with self.subTest(path):
                folder = self.game(path[1:])
                before = self.counts()
                self.site.fail_next(path, "lost reply")
                with self.assertRaisesRegex(ValueError, "^The room couldn't be made.$"):
                    self.make(folder)
                with zipfile.ZipFile(folder / "Game to upload.zip") as z:  # for doing it by hand
                    self.assertEqual(sorted(z.namelist()), ["AP_12345.archipelago", "AP_12345_P2_Sam.apmc"])
                r = self.make(folder)
                self.assertEqual(self.counts(), (before[0] + 1, before[1] + 1))
                self.assertIn(r["room"], self.site.rooms)

    def test_a_lost_reply_is_not_mixed_up_with_another_run(self):
        self.site.fail_next("/uploads", "lost reply")
        with self.assertRaises(ValueError):
            self.make()
        other = self.make(self.game("other", seed="777"))  # the same players
        mine = self.make()
        self.assertEqual([self.site.rooms[r["room"]].made["seed_name"] for r in (other, mine)], ["777", "12345"])

    def test_trouble_at_the_website_can_be_tried_again(self):
        before = website.TIMEOUT, website.UPLOAD_TIMEOUT
        website.TIMEOUT = website.UPLOAD_TIMEOUT = 1
        self.addCleanup(lambda: (setattr(website, "TIMEOUT", before[0]), setattr(website, "UPLOAD_TIMEOUT", before[1])))
        for how in ("500", "html", "hang"):
            for path in ("/session", "/api/get_seeds", "/uploads", "/new_room", "/api/room_status"):
                if (how, path) == ("html", "/session"):  # its answer isn't looked at
                    continue
                with self.subTest(how=how, path=path):
                    folder = self.game(f"{how} {path[1:].replace('/', ' ')}")
                    self.site.fail_next(path, how)
                    with self.assertRaisesRegex(ValueError, "^The room couldn't be made.$"):
                        self.make(folder)
                    self.assertIn(self.make(folder)["room"], self.site.rooms)

    def test_the_session_stays_private_and_owns_the_room(self):
        r = self.make()
        session = self.session.read_text().strip()
        if os.name != "nt":
            self.assertEqual(stat.S_IMODE(self.session.stat().st_mode), 0o600)
        self.assertEqual(self.site.rooms[r["room"]].owner, session)
        self.site.fail_next("/session", "500")
        try:
            self.make(self.game("b"))
        except ValueError as e:
            self.assertNotIn(session, str(e))
            self.assertIsNone(e.__cause__)
        for f in self.folder.rglob("*"):
            if f.is_file() and f != self.session:
                self.assertNotIn(session.encode(), f.read_bytes(), f)
        self.assertNotIn(session, json.dumps(r))
        self.make(self.game("c"))
        self.assertEqual(self.session.read_text().strip(), session)

    def test_item_links_are_not_players(self):
        folder = self.game("linked", seed="55", groups=[("Together", "Meadow", [1, 2])])
        by_hand = self.site.add_room(next(folder.glob("AP_*.zip")))
        self.assertEqual(creating.use_room({"run_dir": str(folder), "link": self.site.link(by_hand)})["room"], by_hand)
        before = self.counts()
        self.site.fail_next("/uploads", "lost reply")
        with self.assertRaises(ValueError):
            self.make(folder)
        self.make(folder)
        self.assertEqual(self.counts(), (before[0] + 1, before[1] + 1))

    def test_a_session_that_cannot_be_read_is_kept(self):
        """A new one would give up the rooms made with it."""
        self.make()
        session = self.session.read_text()
        real = Path.read_text
        with mock.patch.object(Path, "read_text", lambda f, *a, **k: (_ for _ in ()).throw(PermissionError()) if f == self.session else real(f, *a, **k)):
            with self.assertRaisesRegex(ValueError, "^The room couldn't be made.$"):
                self.make(self.game("b"))
        self.assertEqual(self.session.read_text(), session)

    def test_a_link_pasted_by_hand_has_to_be_this_game(self):
        good, bad = self.site.add_room(next(self.run_dir.glob("AP_*.zip"))), None
        other = self.folder / "o"
        other.mkdir()
        bad = self.site.add_room(made_game(other, [("Robin", "Meadow", {}), ("Alex", "Quarry", {})]))
        ask = lambda room: creating.use_room({"run_dir": str(self.run_dir), "link": self.site.link(room)})
        self.assertEqual(ask(good)["room"], good)
        with self.assertRaisesRegex(ValueError, "^That room is for a different game.$"):
            ask(bad)


if __name__ == "__main__":
    unittest.main()
