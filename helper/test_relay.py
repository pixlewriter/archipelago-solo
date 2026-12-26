import contextlib, json, queue, subprocess, sys, tempfile, threading, time, unittest
from pathlib import Path

from websockets.sync.client import connect

from check_keeper import CheckKeeper
from fake_website import FakeWebsite, made_game, spare_port

HERE = Path(__file__).resolve().parent
PLAYERS = [("Robin", "Meadow", {1001: (1, 1, 1), 1002: (2, 2, 0), 1003: (3, 1, 0), 1004: (4, 1, 0)}),
           ("Sam", "Quarry", {1001: (7, 1, 2), 1002: (5, 2, 0)})]


def until(what, limit=30, every=0.1):
    end = time.monotonic() + limit
    while time.monotonic() < end:
        if found := what():
            return found
        time.sleep(every)
    return what()


class Relay:
    """The real program, with everything it prints."""

    def __init__(self, folder, site, port):
        self.lines = []
        self.program = subprocess.Popen([sys.executable, str(HERE / "relay.py"), "--port", str(port), "--run", str(folder), "--site", site],
                                        stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        self.errors = []
        for stream, into in ((self.program.stdout, self.lines), (self.program.stderr, self.errors)):
            threading.Thread(target=lambda s=stream, i=into: i.extend(iter(s.readline, "")), daemon=True).start()

    def all(self, key): return [j[key] for j in map(json.loads, list(self.lines)) if key in j]
    def room(self): return (self.all("room") or [None])[-1]

    def exit(self):
        self.program.stdin.write("/exit\n")
        self.program.stdin.flush()
        self.program.wait(25)
        time.sleep(0.1)

    def kill(self):
        self.program.kill()
        self.program.wait()


class Game:
    """A small game that signs in the way real ones do."""

    def __init__(self, port, name="Robin", game="Meadow", tags=("AP",), items=7, sign_in=True):
        self.seen, self.closed = [], False
        self.ws = until(lambda: self.open(port), 15)
        threading.Thread(target=self.listen, daemon=True).start()
        self.hello = {"cmd": "Connect", "password": None, "game": game, "name": name, "uuid": "1", "tags": list(tags),
                      "version": {"major": 0, "minor": 6, "build": 8, "class": "Version"}, "items_handling": items, "slot_data": True}
        if sign_in:
            until(lambda: self.got("RoomInfo"), 20)
            self.say(self.hello)

    @staticmethod
    def open(port):
        with contextlib.suppress(OSError):
            return connect(f"ws://localhost:{port}", max_size=None)

    def listen(self):
        with contextlib.suppress(Exception):
            for m in self.ws:
                self.seen += json.loads(m)
        self.closed = True

    def say(self, *commands): self.ws.send(json.dumps(commands))
    def check(self, *places): self.say({"cmd": "LocationChecks", "locations": list(places)})
    def got(self, cmd): return [m for m in list(self.seen) if m["cmd"] == cmd]
    def close(self): self.ws.close()


class Base(unittest.TestCase):
    def setUp(self):
        self.folder = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.site = self.enterContext(FakeWebsite())
        self.file = made_game(self.folder, PLAYERS, starting={1: [9]})
        self.start(self.site.add_room(self.file))

    def start(self, room, seed="12345", folder="run", players=None, name="Robin"):
        self.room, self.run_dir, self.port = room, self.folder / folder, spare_port()
        self.run_dir.mkdir()
        self.info = {"room": room, "tracker": "t", "seed": seed, "slot": 1, "player": name, "mine": True,
                     "players": players or [{"name": n, "game": g} for n, g, _ in PLAYERS]}
        (self.run_dir / "room.json").write_text(json.dumps(self.info))

    def relay(self):
        r = Relay(self.run_dir, self.site.url, self.port)
        self.addCleanup(r.kill)
        return r

    def game(self, **how):
        g = Game(self.port, **how)
        self.addCleanup(g.close)
        return g

    def ready(self, **how):
        r, g = self.relay(), self.game(**how)
        self.assertTrue(until(lambda: g.got("Connected"), 20), "".join(r.errors))
        return r, g

    def unsent(self): return CheckKeeper(self.run_dir / "unsent.json").waiting

    def arrives(self, places, room=None, player=1, limit=40):
        until(lambda: self.site.checks_at(room or self.room, player) >= places, limit, 0.5)
        self.assertEqual(self.site.checks_at(room or self.room, player), places)


class RightRoom(Base):
    def test_a_game_signs_in_and_its_checks_reach_the_room(self):
        r, g = self.ready()
        g.check(1001, 1002)
        self.arrives({1001, 1002})
        self.assertTrue(until(lambda: self.unsent() == set() and r.all("game") == [True]))
        self.assertEqual(r.all("room"), ["connecting", "connected"])
        g.close()
        self.assertTrue(until(lambda: r.all("game") == [True, False]))

    def test_messages_pass_unchanged_both_ways(self):
        r, g = self.ready()
        self.assertEqual(g.got("Connected")[0]["slot_info"]["2"]["name"], "Sam")
        g.say({"cmd": "GetDataPackage", "games": ["Quarry"]}, {"cmd": "LocationScouts", "locations": [1002], "create_as_hint": 0})
        g.say({"cmd": "SetNotify", "keys": ["é"]}, {"cmd": "Set", "key": "é", "default": 0, "want_reply": True,
                                                    "operations": [{"operation": "add", "value": 2}]})
        g.say({"cmd": "Say", "text": "héllo"})
        self.assertTrue(until(lambda: g.got("SetReply") and any("héllo" in json.dumps(m, ensure_ascii=False) for m in g.got("PrintJSON"))))
        self.assertEqual(g.got("DataPackage")[0]["data"]["games"]["Quarry"]["item_name_to_id"]["Quarry item 5"], 5)
        self.assertEqual(g.got("LocationInfo")[0]["locations"][0]["item"], 2)
        self.assertEqual(g.got("SetReply")[0]["value"], 2)

    def test_a_room_that_moved_is_found_again(self):
        r, g = self.ready()
        self.site.sleep(self.room)
        self.site.move(self.room)
        g.check(1003)
        self.arrives({1003})

    def test_another_room_on_the_old_port_gets_nothing(self):
        r, g = self.ready()
        g.check(1002)
        self.arrives({1002})
        other = self.site.take_port(self.room, made_game(self.folder, PLAYERS, seed="999"))
        g.check(1001)
        self.arrives({1001, 1002})
        self.assertEqual(self.site.checks_at(other), set())
        self.assertNotIn((0, 1), self.site.rooms[other].save().get("client_game_state", {}))  # nobody signed in there

    def test_a_joined_run_remembers_the_seed(self):
        self.start(self.room, seed=None, folder="joined")
        self.ready()
        self.assertEqual(json.loads((self.run_dir / "room.json").read_text()), self.info | {"seed": "12345"})

    def test_a_joined_run_refuses_other_players(self):
        self.start(self.room, seed=None, folder="joined", players=[{"name": "Robin", "game": "Meadow"}, {"name": "Alex", "game": "Quarry"}])
        r, g = self.relay(), self.game(sign_in=False)
        self.assertTrue(until(lambda: "wrong room" in r.all("room"), 60))
        self.assertEqual(g.seen, [])
        self.assertIsNone(json.loads((self.run_dir / "room.json").read_text())["seed"])

    def test_a_joined_run_waits_while_its_room_wakes(self):
        """Its old port can belong to another room by the first time it is played."""
        self.site.rooms[self.room].wake()
        other = self.site.take_port(self.room, made_game(self.folder, [("Alex", "Quarry", {})], seed="999"))
        self.start(self.room, seed=None, folder="joined")
        r = self.relay()
        self.assertTrue(until(lambda: "connected" in r.all("room"), 25), r.all("room"))
        self.assertNotIn("wrong room", r.all("room"))
        self.assertEqual(self.site.checks_at(other), set())

    def test_a_room_file_without_a_seed_joins(self):
        """The apps leave empty values out."""
        del self.info["seed"]
        (self.run_dir / "room.json").write_text(json.dumps(self.info))
        r = self.relay()
        self.assertTrue(until(lambda: "connected" in r.all("room"), 15), r.all("room"))
        self.assertEqual(json.loads((self.run_dir / "room.json").read_text())["seed"], "12345")

    def test_a_room_with_a_password_is_refused(self):
        self.start(self.site.add_room(self.file, password="x"), folder="locked")
        r, g = self.relay(), self.game(sign_in=False)
        self.assertTrue(until(lambda: r.room() == "password"))
        self.assertEqual(g.seen, [])

    def test_a_deleted_room_is_gone(self):
        self.site.delete(self.room)
        r = self.relay()
        self.assertTrue(until(lambda: r.room() == "gone"))

    def test_a_game_set_up_for_another_player_is_refused(self):
        r, g = self.relay(), self.game(name="Sam", game="Quarry")
        self.assertTrue(until(lambda: g.got("ConnectionRefused")))
        g.check(1001)
        time.sleep(1)
        self.assertEqual((self.site.checks_at(self.room), self.site.checks_at(self.room, 2), self.unsent()), (set(), set(), set()))

    def test_items_name_who_sent_them(self):
        r, g = self.ready()
        g.check(1001)
        until(lambda: len(r.all("item")) == 2)
        sam = Relay(self.other_run(), self.site.url, port := spare_port())
        self.addCleanup(sam.kill)
        g2 = Game(port, "Sam", "Quarry")
        self.addCleanup(g2.close)
        until(lambda: g2.got("Connected"))
        g2.check(1001)
        until(lambda: len(r.all("item")) == 3)
        self.assertEqual([json.loads(l) for l in r.lines if '"item"' in l], [
            {"item": "Meadow item 9", "place": "Starting item", "from": "", "kind": ""},
            {"item": "Meadow item 1", "place": "Meadow place 1001", "from": "Robin", "kind": "key"},
            {"item": "Meadow item 7", "place": "Quarry place 1001", "from": "Sam", "kind": "useful"}])
        self.assertEqual(json.loads((self.run_dir / "starting.json").read_text()), [9])
        self.assertEqual(json.loads((self.run_dir / "places.json").read_text()), [1001, 1002, 1003, 1004])

    def other_run(self):
        folder = self.folder / "sam"
        folder.mkdir()
        (folder / "room.json").write_text(json.dumps(self.info | {"slot": 2, "player": "Sam"}))
        return folder

    def test_nothing_private_is_printed(self):
        r, g = self.ready()
        g.say({"cmd": "Say", "text": "a secret plan"})
        until(lambda: g.got("PrintJSON"))
        r.exit()
        self.assertNotIn("secret", "".join(r.lines + r.errors))
        self.assertEqual("".join(r.errors), "")


class NoWebsite(Base):
    def test_the_reason_is_told(self):
        self.site.down = True
        r = self.relay()
        self.assertTrue(until(lambda: r.all("trouble")))
        self.assertEqual(r.all("trouble")[0], "archipelago.gg can't be reached.")


class NoCheckIsLost(Base):
    def test_a_drop_before_the_check(self):
        r, g = self.ready()
        self.site.sleep(self.room)
        g.check(1001, 1002)
        g.check(1003)
        self.arrives({1001, 1002, 1003})
        self.assertTrue(until(lambda: self.unsent() == set()))
        self.assertIn("reconnecting", r.all("room"))

    def test_a_check_that_cannot_be_saved_is_still_sent(self):
        r, g = self.ready()
        block = self.run_dir / "unsent.new"  # the file can't be written while a folder has its name
        block.mkdir()
        g.check(1001)
        self.arrives({1001})
        self.site.sleep(self.room)
        g.check(1002)
        self.arrives({1001, 1002})
        self.assertFalse(g.closed)
        self.assertEqual(r.all("unsaved"), [True])
        block.rmdir()
        self.assertTrue(until(lambda: r.all("unsaved") == [True, False], 15))
        self.assertEqual(CheckKeeper(self.run_dir / "unsent.json").sent, {1001, 1002})

    def test_other_files_that_cannot_be_saved_do_not_stop_it(self):
        for name in ("places.json", "starting.json", "room.new"):
            (self.run_dir / name).mkdir()
        self.info["seed"] = None
        (self.run_dir / "room.json").write_text(json.dumps(self.info))
        r, g = self.ready()
        g.check(1001)
        self.arrives({1001})
        self.assertEqual(r.all("room"), ["connecting", "connected"])

    def test_a_drop_after_sending_before_the_room_confirms(self):
        r, g = self.ready()
        room = self.site.rooms[self.room]
        room.freeze()
        g.check(1001, 1002, 1003)
        self.assertTrue(until(lambda: self.unsent() == {1001, 1002, 1003}))
        time.sleep(1)
        room.crash()
        self.arrives({1001, 1002, 1003})
        self.assertTrue(until(lambda: self.unsent() == set()))

    def test_checks_made_while_the_website_is_down(self):
        r, g = self.ready()
        self.site.down = True
        self.site.sleep(self.room)
        for place in (1001, 1002, 1003):
            g.check(place)
        self.assertTrue(until(lambda: r.all("unsent")[-1:] == [3]))
        self.assertFalse(g.closed)
        time.sleep(3)
        self.site.down = False
        self.arrives({1001, 1002, 1003})
        self.assertTrue(until(lambda: r.all("unsent")[-1:] == [0]))

    def test_a_drop_while_stopping(self):
        r, g = self.ready()
        self.site.down = True
        self.site.sleep(self.room)
        g.check(1001, 1002, 1003)
        until(lambda: len(self.unsent()) == 3)
        began = time.monotonic()
        r.exit()
        self.assertLess(time.monotonic() - began, 14)
        self.assertEqual((r.all("unsent")[-1], self.unsent()), (3, {1001, 1002, 1003}))
        self.site.down = False
        again = self.relay()  # no game this time
        self.arrives({1001, 1002, 1003})
        self.assertTrue(until(lambda: self.unsent() == set()))
        again.exit()
        self.assertEqual(again.program.returncode, 0)

    def test_stopping_waits_for_the_last_check(self):
        r, g = self.ready()
        g.check(1001)
        r.exit()
        self.assertEqual((r.all("unsent")[-1], self.site.checks_at(self.room)), (0, {1001}))

    def test_a_killed_relay_sends_the_rest_next_time(self):
        r, g = self.ready()
        self.site.rooms[self.room].freeze()
        g.check(1001, 1004)
        until(lambda: len(self.unsent()) == 2)
        r.kill()
        self.site.rooms[self.room].thaw()
        self.site.rooms[self.room].crash()
        self.relay()
        self.arrives({1001, 1004})

    def test_a_room_that_lost_its_last_minute_gets_it_back(self):
        r, g = self.ready()
        g.check(1001)
        self.arrives({1001})  # saved by asking
        g.check(1002)
        self.assertTrue(until(lambda: any(1002 in m.get("checked_locations", []) for m in g.got("RoomUpdate"))))
        self.assertTrue(until(lambda: self.unsent() == set()))
        self.site.rooms[self.room].crash()  # without saving 1002
        self.arrives({1001, 1002})

    def test_finishing_the_game_survives_a_drop(self):
        r, g = self.ready()
        self.site.down = True
        self.site.sleep(self.room)
        g.check(1001)
        g.say({"cmd": "StatusUpdate", "status": 30})
        time.sleep(1)
        r.kill()
        self.site.down = False
        again = self.relay()
        goal = lambda: self.site.rooms[self.room].save().get("client_game_state", {}).get((0, 1)) == 30
        self.assertTrue(until(goal))
        self.arrives({1001, 1002, 1003, 1004})  # finishing gives out the rest
        again.exit()
        self.assertEqual(again.all("unsent")[-1], 0)

    def test_the_game_sees_one_sign_in(self):
        r, g = self.ready()
        g.check(1001)
        self.assertTrue(until(lambda: g.got("RoomUpdate") and len(g.got("ReceivedItems")) == 2))
        for n in range(1, 4):
            self.site.sleep(self.room)
            self.assertTrue(until(lambda: len(g.got("RoomUpdate")) > n))
        time.sleep(1)
        self.assertEqual((len(g.got("RoomInfo")), len(g.got("Connected"))), (1, 1))
        self.assertFalse(g.closed)
        self.assertEqual(g.got("RoomUpdate")[-1]["checked_locations"], [1001])
        # HITMAN's Contract Pieces are counted as they come, so nothing may come twice.
        self.assertEqual([(m["index"], [i["item"] for i in m["items"]]) for m in g.got("ReceivedItems")], [(0, [9]), (1, [1])])

    def test_items_found_while_away_come_once(self):
        r, g = self.ready()
        g.check(1001)
        self.assertTrue(until(lambda: len(g.got("ReceivedItems")) == 2))
        self.site.sleep(self.room)
        g.check(1003)
        self.assertTrue(until(lambda: len(g.got("ReceivedItems")) == 3))
        self.site.rooms[self.room].say("/send Robin Meadow item 1")  # after a drop, new ones still arrive
        self.assertTrue(until(lambda: len(g.got("ReceivedItems")) == 4))
        self.assertEqual([(m["index"], [i["item"] for i in m["items"]]) for m in g.got("ReceivedItems")], [(0, [9]), (1, [1]), (2, [3]), (3, [1])])
        g.say({"cmd": "Sync"})  # a game that asks gets everything
        self.assertTrue(until(lambda: len(g.got("ReceivedItems")) == 5))
        last = g.got("ReceivedItems")[-1]
        self.assertEqual((last["index"], [i["item"] for i in last["items"]]), (0, [9, 1, 3, 1]))

    def test_items_a_room_forgot_do_not_come_twice(self):
        r, g = self.ready()
        self.site.rooms[self.room].save()
        g.check(1001)
        self.assertTrue(until(lambda: len(g.got("ReceivedItems")) == 2 and self.unsent() == set()))
        self.site.rooms[self.room].crash()  # it lost the check, which the relay then sends again
        self.arrives({1001})
        g.check(1003)
        self.assertTrue(until(lambda: len(g.got("ReceivedItems")) == 3))
        self.assertEqual([(m["index"], [i["item"] for i in m["items"]]) for m in g.got("ReceivedItems")], [(0, [9]), (1, [1]), (2, [3])])

    def test_a_game_gets_answers_it_was_waiting_for(self):
        """Its questions, what it follows and its tags still count after a drop."""
        r, g = self.ready()
        g.say({"cmd": "SetNotify", "keys": ["mood"]}, {"cmd": "ConnectUpdate", "tags": ["AP", "DeathLink"]})
        until(lambda: "TagsChanged" in json.dumps(g.got("PrintJSON")))
        room = self.site.rooms[self.room]
        room.freeze()
        g.say({"cmd": "LocationScouts", "locations": [1002], "create_as_hint": 0})
        time.sleep(1)
        room.crash()
        self.assertTrue(until(lambda: len(g.got("LocationInfo")) == 1))
        g.say({"cmd": "Set", "key": "mood", "default": 0, "want_reply": False, "operations": [{"operation": "replace", "value": 5}]},
              {"cmd": "Bounce", "tags": ["DeathLink"], "data": {}})
        self.assertTrue(until(lambda: g.got("SetReply") and g.got("Bounced")))

    def test_a_dead_connection_is_noticed(self):
        r, g = self.ready()
        room = self.site.rooms[self.room]
        room.freeze()
        began = time.monotonic()
        self.assertTrue(until(lambda: r.room() == "reconnecting", 45))
        self.assertLess(time.monotonic() - began, 41)
        g.check(1001)
        room.thaw()
        self.arrives({1001})

    def test_a_listener_is_not_kept(self):
        r = self.relay()
        g = self.game(game="", tags=("AP", "TextOnly"))
        self.assertTrue(until(lambda: g.got("Connected")))
        g.check(1001)
        self.assertTrue(until(lambda: g.got("InvalidPacket")))
        self.assertEqual((self.unsent(), r.all("game")), (set(), []))

    def test_places_this_player_does_not_have_are_forgotten(self):
        r, g = self.ready()
        g.check(1001, 5555)
        self.arrives({1001})
        self.assertTrue(until(lambda: self.unsent() == set()))

    def test_a_damaged_file_is_set_aside(self):
        (self.run_dir / "unsent.json").write_text('{"waiting": [10')
        r, g = self.ready()
        g.check(1001)
        self.arrives({1001})
        aside = [f for f in self.run_dir.iterdir() if f.name.startswith("unsent damaged")]
        self.assertEqual([f.read_text() for f in aside], ['{"waiting": [10'])


class Hints(Base):
    """Robin has 20 places, so a hint costs 2 points."""

    def setUp(self):
        super().setUp()
        robin = {1000 + n: (n, 1, 0) for n in range(1, 21)} | {1019: (30, 1, 1), 1020: (30, 1, 1)}
        sam = {1001: (7, 1, 2), 1002: (5, 2, 0)}
        self.players = [("Robin", "Meadow", robin), ("Sam", "Quarry", sam)]
        (self.folder / "more").mkdir()
        self.start(self.site.add_room(made_game(self.folder / "more", self.players)), folder="hints")

    def hints(self, r): return (r.all("hints") or [None])[-1]
    def used(self, player=1): return self.site.rooms[self.room].save().get("hints_used", {}).get((0, player), 0)

    def ask(self, r, text):
        r.program.stdin.write(f"/hint {text}\n")
        r.program.stdin.flush()

    def with_points(self, n=2):
        r, g = self.ready()
        g.check(*range(1001, 1001 + n))
        self.assertTrue(until(lambda: self.hints(r) and self.hints(r)["points"] == n))
        return r, g

    def test_a_hint_costs_points_and_arrives(self):
        r, _ = self.with_points(5)
        self.assertEqual((self.hints(r)["cost"], self.hints(r)["have"]), (2, {str(n): 1 for n in range(1, 6)}))
        self.ask(r, 7)
        self.assertTrue(until(lambda: r.all("asked")))
        self.assertEqual(r.all("answer"), ["new"])
        self.assertTrue(until(lambda: self.hints(r)["points"] == 3))
        found = self.hints(r)["list"]
        self.assertEqual([(h["item"], h["mine"], h["found"]) for h in found], [("Meadow item 7", True, False)])
        self.assertIn((found[0]["place"], found[0]["from"]), [("Meadow place 1007", "Robin"), ("Quarry place 1001", "Sam")])
        self.assertEqual(self.used(), 1)

    def test_two_copies_give_two_hints(self):
        r, g = self.with_points(4)
        for n in (1, 2):
            self.ask(r, 30)
            self.assertTrue(until(lambda: len(r.all("answer")) == n))
        self.assertEqual((r.all("answer"), len(self.hints(r)["list"])), (["new", "new"], 2))
        g.check(1019)
        self.assertTrue(until(lambda: [h["found"] for h in self.hints(r)["list"]].count(True) == 1))

    def test_an_item_that_is_not_there_costs_nothing(self):
        r, _ = self.with_points()
        self.ask(r, 88)
        self.assertTrue(until(lambda: r.all("answer")))
        self.assertEqual((r.all("answer"), self.hints(r)["points"], self.used()), (["nothing"], 2, 0))

    def test_a_hint_asked_while_away_is_never_sent(self):
        r, _ = self.with_points()
        self.site.rooms[self.room].save()
        self.site.sleep(self.room)
        self.assertTrue(until(lambda: r.room() == "reconnecting"))
        self.assertIsNone(self.hints(r))
        self.ask(r, 7)
        self.assertTrue(until(lambda: r.all("answer")))
        self.assertTrue(until(lambda: self.hints(r), 60))
        time.sleep(1)
        self.assertEqual((r.all("answer"), self.used(), self.hints(r)["list"]), (["away"], 0, []))

    def test_a_drop_before_the_answer_is_told_and_not_repeated(self):
        r, _ = self.with_points(6)
        room = self.site.rooms[self.room]
        room.save()
        room.freeze()
        self.ask(r, 7)
        time.sleep(1)
        room.crash()
        self.assertTrue(until(lambda: r.all("answer")))
        self.assertTrue(until(lambda: r.room() == "connected" and self.hints(r), 60))
        time.sleep(1)
        self.assertEqual((r.all("answer"), self.used()), (["dropped"], 0))

    def test_a_friends_hint_shows_up(self):
        r, _ = self.with_points()
        self.site.rooms[self.room].say("/hint Robin Meadow item 7")
        self.assertTrue(until(lambda: self.hints(r)["list"]))
        self.assertEqual(self.hints(r)["points"], 2)

    def test_nonsense_is_ignored(self):
        r, _ = self.with_points()
        for text in ("", "lots", "7 8"):
            self.ask(r, text)
        self.ask(r, 7)
        self.assertTrue(until(lambda: r.all("answer")))
        self.assertEqual(r.all("asked"), [7])


class Keeper(unittest.TestCase):
    def test_everything_is_on_disk_before_a_call_returns(self):
        with tempfile.TemporaryDirectory() as d:
            file = Path(d) / "unsent.json"
            k = CheckKeeper(file)
            k.add([3, 1])
            self.assertEqual(CheckKeeper(file).waiting, {1, 3})
            k.confirm([1])
            self.assertEqual((CheckKeeper(file).waiting, CheckKeeper(file).sent), ({3}, {1}))
            k.add([1])
            self.assertEqual(CheckKeeper(file).waiting, {3})
            k.only([1])
            self.assertEqual(CheckKeeper(file).waiting, set())
            k.finished = True
            self.assertTrue(CheckKeeper(file).finished)


if __name__ == "__main__":
    unittest.main()
