"""Checks game switching and save/continue with the real Peacock and Archipelago code.

Everything runs on temporary copies and spare ports. Peacock's own sign-in is never used,
because it contacts outside servers; a test-only plugin triggers the login step instead.
"""
import asyncio, json, os, shutil, signal, subprocess, sys, tempfile, time, unittest, urllib.error, urllib.request, uuid
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "helper"))
import solo_helper as helper
from fake_website import spare_port
from games import hitman

HOME = Path.home()
SERVER_PORT = spare_port()
PARIS = 1001  # "Paris Completed"
USER = "11111111-2222-4333-8444-555555555555"

TEST_PLUGIN = """
"use strict"
const { webFeaturesRouter } = require("@peacockproject/core/webFeatures")
const { getUserData, loadUserData } = require("@peacockproject/core/databaseHandler")
const fs = require("fs")
module.exports = function (controller) {
    const user = "%s"
    webFeaturesRouter.get("/test/create", async (req, res) => {
        const profile = JSON.parse(JSON.stringify(controller.configManager.configs.UserDefault))
        profile.Id = user
        profile.Extensions.ChallengeProgression ??= {}
        fs.writeFileSync("userdata/users/" + user + ".json", JSON.stringify(profile))
        await loadUserData(user, "h3")
        res.json("ok")
    })
    webFeaturesRouter.get("/test/login", async (req, res) => {
        await loadUserData(user, "h3")
        controller.hooks.onUserLogin.call("h3", user)
        res.json("ok")
    })
    webFeaturesRouter.get("/test/complete/:id", (req, res) => {
        controller.challengeService.hooks.onChallengeCompleted.call(user, { Id: req.params.id }, "h3")
        res.json("ok")
    })
    webFeaturesRouter.get("/test/progress", (req, res) =>
        res.json(getUserData(user, "h3").Extensions.ChallengeProgression))
}
""" % USER


def wait_until(test, seconds, what):
    end = time.time() + seconds
    while time.time() < end:
        if test():
            return
        time.sleep(0.1)
    raise AssertionError(f"timed out waiting for {what}")


class PeacockCopy(unittest.TestCase):
    PORT = 8099  # each class has its own, so they can run side by side

    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory(prefix="solo integration ")
        cls.addClassCleanup(cls.tmp.cleanup)
        cls.dir = Path(cls.tmp.name) / "Peacock copy"
        shutil.copytree(HOME / "Peacock-AP", cls.dir, ignore=shutil.ignore_patterns("userdata", "logs", "contractSessions"))
        options = cls.dir / "options.ini"
        options.write_text(options.read_text().replace("updateChecking=true", "updateChecking=false"))
        (cls.dir / "plugins" / "solo-test.plugin.js").write_text(TEST_PLUGIN)
        cls.start()
        cls.addClassCleanup(cls.stop)
        helper.load()
        from worlds.hitman_woa.locations import goal_table
        cls.level_names = list(goal_table.values())
        from worlds.AutoWorld import AutoWorldRegister
        full_id = AutoWorldRegister.world_types[hitman.WORLD].location_name_to_id["Paris Completed"]
        cls.paris_challenge = f"00000000-0000-0000-0000-00{full_id}"

    @classmethod
    def start(cls):
        node = max((HOME / ".nvm/versions/node").glob("*/bin/node"), key=lambda p: p.parts[-3])
        cls.log = open(Path(cls.tmp.name) / "peacock.log", "w+")
        cls.peacock = subprocess.Popen([node, "--enable-source-maps", "--harmony", "chunk0.js"], cwd=cls.dir,
                                       env={"HOME": str(HOME), "PATH": "/usr/bin:/bin", "HOST": "127.0.0.1", "PORT": str(cls.PORT)},
                                       stdin=subprocess.DEVNULL, stdout=cls.log, stderr=subprocess.STDOUT)
        wait_until(cls.up, 40, "the Peacock copy")

    @classmethod
    def output(cls):
        return Path(cls.log.name).read_text()[-2500:]

    @classmethod
    def stop(cls):
        cls.peacock.terminate()
        cls.peacock.wait(10)
        cls.log.close()

    @classmethod
    def up(cls):
        if cls.peacock.poll() is not None:
            raise AssertionError("Peacock copy quit:\n" + cls.output())
        try:
            return cls.call("archipelago") == b"OK"
        except OSError:
            return False

    @classmethod
    def call(cls, path, body=None):
        data = None if body is None else json.dumps(body).encode()
        r = urllib.request.Request(f"http://127.0.0.1:{cls.PORT}/_wf/{path}", data,
                                   {"Content-Type": "application/json"}, method="POST" if data is not None else "GET")
        try:
            return urllib.request.urlopen(r, timeout=10).read()
        except urllib.error.HTTPError as e:
            raise AssertionError(f"{path}: {e}\n{cls.output()}") from None

    def setUp(self):
        self.call("test/create")


class Switching(PeacockCopy):
    def connect(self, seed, checked):
        """Sends what the HITMAN client sends when it connects, in the same order."""
        self.call("archipelago/setData", {
            "difficulty": "normal", "seed": seed, "everythingItemInInventory": False,
            "checks": {"itemPickupChecks": [], "splitItemPickupChecks": [], "completionChecks": [PARIS],
                       "eliminationChecks": [], "disguiseChecks": []},
            "levels": {n: {"enabled": n == "Paris", "complications": []} for n in self.level_names},
            "genVersion": "0.8.2", "clientVersion": "0.8.2"})
        self.call("archipelago/setGoal/number_of_completions/1/any/none")
        self.call(f"archipelago/sendCheckedLocations?items=%5B{','.join(map(str, checked))}%5D", {})

    def login(self):
        self.call("test/login")
        time.sleep(0.5)  # Peacock saves the profile to disk and reads it back

    def paris_done(self):
        progress = json.loads(self.call("test/progress"))
        return progress.get(self.paris_challenge, {}).get("Completed")

    def test_switching(self):
        self.connect("11111111111111111111", [PARIS]); self.login()
        self.assertEqual(self.paris_done(), True)
        self.connect("22222222222222222222", []); self.login()
        self.assertEqual(self.paris_done(), False)
        self.connect("11111111111111111111", [PARIS]); self.login()
        self.assertEqual(self.paris_done(), True)

    def test_wrong_order_is_the_bug(self):
        self.connect("11111111111111111111", [PARIS]); self.login()
        self.login()                       # HITMAN logs in before game B has connected
        self.connect("22222222222222222222", [])
        self.assertEqual(self.paris_done(), True)   # so B would wrongly start with Paris done


class Serves(unittest.TestCase):
    def serve(self, game, log=subprocess.DEVNULL):
        p = subprocess.Popen([sys.executable, "MultiServer.py", "--host", "localhost", "--port", str(SERVER_PORT), game],
                             cwd=helper.ARCHIPELAGO, stdin=subprocess.PIPE, stdout=log,
                             stderr=subprocess.DEVNULL, text=True)
        self.addCleanup(lambda: p.poll() is None and (p.terminate(), p.wait(15)))
        return p

    def exit(self, p):
        p.stdin.write("/exit\n"); p.stdin.flush()
        p.wait(20)


class SaveAndContinue(Serves):
    async def session(self, check=None):
        import websockets
        for _ in range(150):
            try:
                ws = await websockets.connect(f"ws://localhost:{SERVER_PORT}", max_size=None)
                break
            except OSError:
                await asyncio.sleep(0.1)
        try:
            await ws.send(json.dumps([{"cmd": "Connect", "game": hitman.WORLD, "name": hitman.SLOT, "password": "",
                                       "uuid": str(uuid.uuid4()), "tags": [], "items_handling": 7, "slot_data": False,
                                       "version": {"major": 0, "minor": 6, "build": 8, "class": "Version"}}]))
            checked, items = None, []
            async with asyncio.timeout(20):
                while True:
                    for m in json.loads(await ws.recv()):
                        if m["cmd"] == "ConnectionRefused":
                            self.fail(m)
                        if m["cmd"] == "Connected":
                            checked = m["checked_locations"]
                            if check:
                                await ws.send(json.dumps([{"cmd": "LocationChecks", "locations": [check]}]))
                        if m["cmd"] == "ReceivedItems":
                            items = [i["location"] for i in m["items"]] if m["index"] == 0 else items + [i["location"] for i in m["items"]]
                    if checked is not None and (check in items if check else True):
                        # items for finished checks arrive right after Connected
                        if check or not checked or checked[0] in items:
                            return checked, items
        finally:
            await ws.close()

    def test_save_stop_continue(self):
        with tempfile.TemporaryDirectory(prefix="solo integration ") as d:
            game = helper.generate({"settings": hitman.DEFAULTS | {"starting_location": "paris"}, "out_dir": d})["file"]
            helper.load()
            from worlds.AutoWorld import AutoWorldRegister
            paris = AutoWorldRegister.world_types[hitman.WORLD].location_name_to_id["Paris Completed"]
            server = self.serve(game)
            asyncio.run(self.session(paris))
            self.exit(server)
            before = helper.progress({"game_file": game})
            self.assertEqual((before["done"], before["checks"]), (1, 1))
            server = self.serve(game)
            checked, items = asyncio.run(self.session())
            self.assertEqual(checked, [paris])
            self.assertIn(paris, items)
            self.exit(server)
            self.assertEqual(helper.progress({"game_file": game}), before)


CLIENT = """
import logging, os, sys
sys.argv = ["client", "--nogui"]
sys.path.insert(0, %r)
import solo_helper
solo_helper.load()
os.chdir(solo_helper.ARCHIPELAGO)
logging.basicConfig(level=logging.INFO, stream=sys.stdout, force=True)
from worlds.hitman_woa import client
client.HitmanContext.peacock_url = sys.stdin.readline().strip()
client.HitmanContext.print_error = lambda self, text: print("PROBLEM", text, flush=True)
client.launch("--nogui", "--connect", sys.stdin.readline().strip(), "--name", sys.stdin.readline().strip())
""" % str(HERE.parent / "helper")


class SharedHitman(PeacockCopy, Serves):
    """HITMAN's real client, without its window, with a copy of Peacock and rooms on this computer."""

    def setUp(self):
        super().setUp()
        from fake_website import FakeWebsite, made_game
        self.made_game = made_game
        self.folder = Path(self.enterContext(tempfile.TemporaryDirectory(prefix="solo integration ")))
        self.site = self.enterContext(FakeWebsite())
        from worlds.AutoWorld import AutoWorldRegister
        self.ids = AutoWorldRegister.world_types[hitman.WORLD].location_name_to_id

    def solo(self, name):
        (self.folder / name).mkdir()
        return helper.generate({"settings": hitman.DEFAULTS | {"starting_location": "paris"}, "out_dir": str(self.folder / name)})["file"]

    def shared_room(self, seed, names):
        """A room where everyone plays HITMAN."""
        from fake_website import read_game
        solo = read_game(Path(self.solo("for " + seed)).read_bytes())
        players = [(n, hitman.WORLD, {p: (item, i, flags) for p, (item, _, flags) in solo["locations"][1].items()}) for i, n in enumerate(names, 1)]
        (self.folder / seed).mkdir()
        return self.site.add_room(self.made_game(self.folder / seed, players, seed=seed, slot_data={i: solo["slot_data"][1] for i in range(1, len(names) + 1)},
                                                 starting={i: solo["precollected_items"][1] for i in range(1, len(names) + 1)}))

    def relay(self, room, seed, names, slot):
        from fake_website import answers
        run, port = self.folder / f"run {seed} {slot}", spare_port()
        run.mkdir(exist_ok=True)
        (run / "room.json").write_text(json.dumps({"room": room, "tracker": "t", "seed": seed, "slot": slot, "player": names[slot - 1], "mine": False,
                                                   "players": [{"name": n, "game": hitman.WORLD} for n in names]}))
        p = subprocess.Popen([sys.executable, str(HERE.parent / "helper/relay.py"), "--port", str(port), "--run", str(run), "--site", self.site.url],
                             stdin=subprocess.PIPE, stdout=subprocess.DEVNULL, text=True)
        self.addCleanup(lambda: p.poll() is None and (p.kill(), p.wait()))
        wait_until(lambda: answers(port), 20, "the relay")
        return p, port

    def client(self, port, name):
        """Ready once it has given Peacock this run's data, as in the app."""
        log = open(self.folder / f"client {time.time()}.log", "w+")
        self.addCleanup(log.close)
        p = subprocess.Popen([sys.executable, "-W", "ignore", "-c", CLIENT], stdin=subprocess.PIPE, stdout=log, stderr=subprocess.STDOUT, text=True)
        self.addCleanup(lambda: p.poll() is None and (p.kill(), p.wait()))
        p.stdin.write(f"http://127.0.0.1:{self.PORT}/_wf/archipelago\nlocalhost:{port}\n{name}\n")
        p.stdin.flush()
        said = lambda: Path(log.name).read_text()
        try:
            wait_until(lambda: "Goal information sent." in said(), 40, "the client")
        except AssertionError as e:
            raise AssertionError(f"{e}\n{said()[-2500:]}") from None
        time.sleep(0.5)
        self.call("test/login")
        time.sleep(0.5)
        return p, said

    def complete(self, mission):
        self.call(f"test/complete/00000000-0000-0000-0000-00{self.ids[mission + ' Completed']}")

    def finished(self):
        progress = json.loads(self.call("test/progress"))
        return {n.removesuffix(" Completed") for n, i in self.ids.items() if n.endswith(" Completed")
                and progress.get(f"00000000-0000-0000-0000-00{i}", {}).get("Completed")}

    def save_and_stop(self, client, server):
        time.sleep(3.5)  # as the app does: the client asks Peacock for new checks every 3 seconds
        client.terminate()
        client.wait(10)
        self.exit(server)


class SleepingRoom(SharedHitman):
    PORT = 8098

    def test_shared_checks_survive_a_sleeping_room(self):
        names = ["Robin", "Sam"]
        room = self.shared_room("111", names)
        relay, port = self.relay(room, "111", names, 1)
        client, said = self.client(port, "Robin")
        self.complete("Paris")
        wait_until(lambda: self.site.checks_at(room) == {self.ids["Paris Completed"]}, 20, "the first check")
        self.site.sleep(room)
        self.complete("Miami")
        wait_until(lambda: self.site.checks_at(room) >= {self.ids["Paris Completed"], self.ids["Miami Completed"]}, 45, "the check made while it slept")
        self.assertNotIn("PROBLEM", said())
        self.assertIsNone(client.poll())
        self.save_and_stop(client, relay)


class SoloHints(SharedHitman):
    PORT = 8096

    def test_a_hint_beside_the_real_client(self):
        from fake_website import answers, read_game
        file = self.solo("hints")
        log = open(self.folder / "server.log", "w+")
        self.addCleanup(log.close)
        server = self.serve(file, log)
        wait_until(lambda: answers(SERVER_PORT), 20, "the server")
        heard = open(self.folder / "hints.log", "w+")
        self.addCleanup(heard.close)
        desk = subprocess.Popen([sys.executable, str(HERE.parent / "helper/hints.py"), "--port", str(SERVER_PORT), "--name=Agent47"],
                                stdin=subprocess.PIPE, stdout=heard, text=True)
        self.addCleanup(lambda: desk.poll() is None and (desk.kill(), desk.wait()))
        client, said = self.client(SERVER_PORT, "Agent47")
        lines = lambda key: [j[key] for j in map(json.loads, Path(heard.name).read_text().splitlines()) if key in j]
        state = lambda: (lines("hints") or [None])[-1]
        places = read_game(Path(file).read_bytes())["locations"][1]
        cost = max(1, len(places) // 10)
        names = {i: n for n, i in self.ids.items()}
        *early, last = list(places)[:cost + 1]
        for i in early:
            server.stdin.write(f'/send_location Agent47 "{names[i]}"\n')
        server.stdin.flush()
        wait_until(lambda: state() and state()["points"] == state()["cost"] == cost, 20, "the points")
        listed = {i["id"] for i in helper.hint_items({"game": "hitman", "game_file": file, "slot": 1})["items"]}
        self.assertIn(places[last][0], listed)
        desk.stdin.write(f"/hint {places[last][0]}\n")
        desk.stdin.flush()
        wait_until(lambda: lines("answer"), 20, "the hint")
        self.assertEqual(lines("answer"), ["new"])
        self.assertEqual([(h["id"], h["mine"], h["found"]) for h in state()["list"]], [(places[last][0], True, False)])
        self.assertEqual(state()["points"], 0)
        desk.stdin.write("/exit\n")
        desk.stdin.flush()
        desk.wait(10)
        time.sleep(0.5)
        server_said = Path(log.name).read_text()  # the app counts who is playing from these lines
        self.assertEqual((server_said.count(" (Team #1) playing "), server_said.count(" has left the game.")), (1, 0))
        self.assertIsNone(client.poll())
        self.assertNotIn("PROBLEM", said())
        self.save_and_stop(client, server)


class NoMixing(SharedHitman):
    PORT = 8097

    def test_solo_and_shared_runs_do_not_mix(self):
        names = ["Robin", "Sam"]
        solo, b, c = self.solo("A"), self.shared_room("222", names), self.shared_room("333", names)
        paris, miami, berlin, mumbai = (self.ids[f"{m} Completed"] for m in ("Paris", "Miami", "Berlin", "Mumbai"))

        def play(start, name, mission, before=frozenset()):
            type(self).stop()  # the app starts Peacock again for every run, with the same profile
            type(self).start()
            server, port = start()
            client, said = self.client(port, name)
            self.assertEqual(self.finished(), set(before))  # HITMAN sees only this run's missions as done
            self.complete(mission)
            self.save_and_stop(client, server)
            self.assertNotIn("PROBLEM", said())

        def alone():
            server = self.serve(solo)
            from fake_website import answers
            wait_until(lambda: answers(SERVER_PORT), 20, "the server")
            return server, SERVER_PORT
        play(alone, "Agent47", "Paris")
        saved = Path(solo).with_suffix(".apsave").read_bytes()
        play(lambda: self.relay(b, "222", names, 1), "Robin", "Miami")
        play(lambda: self.relay(c, "333", names, 1), "Robin", "Berlin")
        play(lambda: self.relay(b, "222", names, 2), "Sam", "Mumbai")
        self.assertEqual([self.site.checks_at(r, p) for r in (b, c) for p in (1, 2)], [{miami}, {mumbai}, {berlin}, set()])
        self.assertEqual(Path(solo).with_suffix(".apsave").read_bytes(), saved)
        self.assertEqual(helper.progress({"game_file": solo})["checks"], 1)
        play(alone, "Agent47", "Bangkok", {"Paris"})
        self.assertEqual(helper.progress({"game_file": solo})["checks"], 2)
        self.assertEqual(self.site.checks_at(b, 1), {miami})


if __name__ == "__main__":
    unittest.main()
