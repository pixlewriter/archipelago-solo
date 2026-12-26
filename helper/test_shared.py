import json, tempfile, unittest
from pathlib import Path

import shared, solo_helper
from fake_website import FakeWebsite, made_game, read_game
from games import GAMES
from generic import load
from test_solo_helper import write_save

HITMAN, TERRARIA, STARDEW = (GAMES[k] for k in ("hitman", "terraria", "stardew"))


def package(world):
    load()
    from worlds import network_data_package
    return network_data_package["games"][world]


class Base(unittest.TestCase):
    def setUp(self):
        self.folder = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.site = self.enterContext(FakeWebsite())
        shared.SITE = self.site.url
        self.addCleanup(setattr, shared, "SITE", shared.website.SITE)

    def run_in(self, room, slot, players, **more):
        folder = self.folder / f"run {slot}"
        folder.mkdir()
        r = self.site.rooms[room]
        (folder / "room.json").write_text(json.dumps({
            "room": room, "tracker": r.tracker, "seed": "12345", "slot": slot, "player": players[slot - 1][0], "mine": False,
            "players": [{"name": n, "game": g} for n, g, _ in players]} | more))
        return folder

    def check(self, room, player, places, goal=False):
        """As if that player had been playing."""
        import asyncio
        from websockets.asyncio.client import connect
        r = self.site.rooms[room]
        r.wake()

        async def go():
            async with connect(f"ws://localhost:{r.port}", max_size=None) as ws:
                name, game = r.made["slot_info"][player][:2]
                await ws.recv()
                await ws.send(json.dumps([{"cmd": "Connect", "password": None, "game": game, "name": name, "uuid": "1", "tags": ["AP"], "items_handling": 0,
                                           "version": {"major": 0, "minor": 6, "build": 8, "class": "Version"}, "slot_data": False},
                                          {"cmd": "LocationChecks", "locations": places}, *([{"cmd": "StatusUpdate", "status": 30}] if goal else []),
                                          {"cmd": "Get", "keys": ["x"]}]))
                async for m in ws:
                    if '"Retrieved"' in m:
                        return
        asyncio.run(go())


class Progress(Base):
    PLAYERS = [("Robin", "Meadow", {1001: (1, 2, 1), 1002: (2, 2, 0), 1003: (3, 1, 0)}), ("Sam", "Terraria", {})]

    def setUp(self):
        super().setUp()
        p = package("Terraria")
        self.items, self.places = {v: k for k, v in p["item_name_to_id"].items()}, sorted(p["location_name_to_id"].values())
        a, b = list(self.items)[:2]
        self.a, self.b = a, b
        self.players = [("Robin", "Meadow", {1001: (a, 2, 1), 1002: (b, 2, 0), 1003: (3, 1, 0)}),
                        ("Sam", "Terraria", {i: (5, 1, 0) for i in self.places[:4]})]
        self.room = self.site.add_room(made_game(self.folder, self.players, slot_data={2: {"calamity": 0}}))
        self.dir = self.run_in(self.room, 2, self.players)

    def ask(self): return shared.shared({"run_dir": str(self.dir), "game": "terraria"})

    def test_each_player_has_their_own_count(self):
        self.check(self.room, 1, [1001, 1002, 1003])
        self.check(self.room, 2, self.places[:1])
        s = self.ask()
        self.assertEqual((s["progress"]["done"], s["progress"]["needed"], s["progress"]["checks"], s["progress"]["total"], s["progress"]["complete"]), (1, 4, 1, 4, False))
        self.assertEqual(s["players"], [{"name": "Robin", "game": "Meadow", "done": 3, "total": 3, "complete": False},
                                        {"name": "Sam", "game": "Terraria", "done": 1, "total": 4, "complete": False}])
        self.assertEqual((s["warning"], s["old"], s["gone"]), (None, False, False))

    def test_items_say_who_found_them(self):
        (self.dir / "starting.json").write_text(json.dumps([self.b]))
        self.check(self.room, 1, [1001])
        got = self.ask()["received"]
        self.assertEqual(got["items"], [{"item": self.items[self.b], "source": "Starting item", "kind": ""},
                                        {"item": self.items[self.a], "source": "From Robin: Meadow place 1001", "kind": "key"}])
        self.assertEqual(got["kinds"], {self.items[self.a]: "key"})

    def test_finishing_counts(self):
        self.check(self.room, 2, [], goal=True)
        s = self.ask()
        self.assertTrue(s["progress"]["complete"] and s["players"][1]["complete"])

    def test_the_last_answer_is_kept_for_later(self):
        self.check(self.room, 2, self.places[:2])
        first = self.ask()
        self.site.down = True
        self.assertEqual(self.ask(), first | {"old": True})
        self.site.down = False
        self.site.delete(self.room)
        self.assertEqual(self.ask(), first | {"old": True, "gone": True})

    def test_without_any_answer_there_is_a_reason(self):
        self.site.down = True
        with self.assertRaisesRegex(ValueError, "^archipelago.gg can't be reached.$"):
            self.ask()

    def test_only_progress_is_asked_for_again(self):
        self.ask()
        before = len(self.site.asked)
        self.ask()
        self.assertEqual([a[1] for a in self.site.asked[before:]], [f"/api/tracker/{self.site.rooms[self.room].tracker}"])

    def test_odd_answers_keep_the_last_one(self):
        first = self.ask()
        for how in ("html", "500"):
            self.site.fail_next("/api/tracker", how)
            self.assertEqual(self.ask(), first | {"old": True})


class Hitman(Base):
    def test_missions_are_counted_like_in_a_solo_run(self):
        p = package(HITMAN.WORLD)
        piece, places = p["item_name_to_id"]["Contract Piece"], sorted(p["location_name_to_id"].values())[:6]
        slot = {"goal_mode_name": "number_of_completions", "goal_amount": 3, "goal_required_contract_pieces": 5, "difficulty": "master"}
        players = [("Robin", HITMAN.WORLD, {i: (piece, 1, 1) for i in places}), ("Sam", "Quarry", {1001: (2, 1, 0)})]
        file = made_game(self.folder, players, slot_data={1: slot})
        room = self.site.add_room(file)
        self.check(room, 1, places[:2])
        write_save(file, 2, checks=places[:2])
        got = shared.shared({"run_dir": str(self.run_in(room, 1, players)), "game": "hitman"})["progress"]
        self.assertEqual(got, solo_helper.progress({"game_file": str(file), "game": "hitman"}))
        self.assertEqual((got["done"], got["needed"]), (2, 3))


class LookingUp(Base):
    def test_places_left_are_listed_by_name(self):
        names = {v: k for k, v in package("Terraria")["location_name_to_id"].items()}
        a, b, c = sorted(names)[:3]
        folder = self.folder / "r"
        folder.mkdir()
        ask = {"game": "terraria", "run_dir": str(folder)}
        (folder / "room.json").write_text(json.dumps({"room": "x", "tracker": "t", "slot": 2, "player": "Sam", "mine": False,
                                                      "players": [{"name": "Robin", "game": "Meadow"}, {"name": "Sam", "game": "Terraria"}]}))
        self.assertEqual(solo_helper.missing(ask), {"names": [], "difficulty": ""})
        (folder / "places.json").write_text(json.dumps([a, b, c]))
        (folder / "unsent.json").write_text(json.dumps({"waiting": [a], "sent": [b], "finished": False}))
        (folder / "names.json").write_text(json.dumps({"slot_data": {"difficulty": "hard"}}))
        self.assertEqual(solo_helper.missing(ask), {"names": [names[c]], "difficulty": "hard"})

    def test_a_room_lists_what_this_app_can_play(self):
        players = [("Robin", HITMAN.WORLD, {}), ("Sam", "Minecraft", {}), ("Alex", "Terraria", {}), ("Kim", "Terraria", {}),
                   ("Lee", "Stardew Valley", {}), ("Max", "Stardew Valley", {})]
        room = self.site.add_room(made_game(self.folder, players, slot_data={3: {"calamity": 1}, 4: {"calamity": 0}, 5: {"mods": ["SpaceCore"]}, 6: {"mods": []}}))
        got = shared.room({"link": self.site.link(room)})
        self.assertEqual((got["room"], got["tracker"]), (room, self.site.rooms[room].tracker))
        self.assertEqual([(p["name"], p["kind"], p["blocked"]) for p in got["players"]], [
            ("Robin", "hitman", None), ("Sam", None, None),
            ("Alex", "terraria", "This run uses Calamity, which this app doesn't set up."), ("Kim", "terraria", None),
            ("Lee", "stardew", "This run uses Stardew Valley mods, which this app doesn't set up."), ("Max", "stardew", None)])

    def test_another_version_of_the_add_on_is_mentioned(self):
        p = dict(package("Terraria")) | {"checksum": "0" * 40}
        players = [("Sam", "Terraria", {}), ("Robin", "Meadow", {})]
        room = self.site.add_room(made_game(self.folder, players, packages={"Terraria": p}, slot_data={1: {"calamity": 0}}))
        s = shared.shared({"run_dir": str(self.run_in(room, 1, players)), "game": "terraria"})
        self.assertEqual(s["warning"], "Your Terraria add-on isn't the same version as this room's. Some items or places may be missing.")


if __name__ == "__main__":
    unittest.main()
