"""Checks game switching and save/continue with the real Peacock and Archipelago code.

Everything runs on temporary copies and spare ports. Peacock's own sign-in is never used,
because it contacts outside servers; a test-only plugin triggers the login step instead.
"""
import asyncio, json, os, shutil, signal, subprocess, sys, tempfile, time, unittest, urllib.error, urllib.request, uuid
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "helper"))
import solo_helper as helper
from games import hitman

HOME = Path.home()
PEACOCK_PORT, SERVER_PORT = 8099, 38299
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


class Switching(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory(prefix="solo integration ")
        cls.addClassCleanup(cls.tmp.cleanup)
        cls.dir = Path(cls.tmp.name) / "Peacock copy"
        shutil.copytree(HOME / "Peacock-AP", cls.dir, ignore=shutil.ignore_patterns("userdata", "logs", "contractSessions"))
        options = cls.dir / "options.ini"
        options.write_text(options.read_text().replace("updateChecking=true", "updateChecking=false"))
        (cls.dir / "plugins" / "solo-test.plugin.js").write_text(TEST_PLUGIN)
        node = max((HOME / ".nvm/versions/node").glob("*/bin/node"), key=lambda p: p.parts[-3])
        cls.log = open(Path(cls.tmp.name) / "peacock.log", "w+")
        cls.peacock = subprocess.Popen([node, "--enable-source-maps", "--harmony", "chunk0.js"], cwd=cls.dir,
                                       env={"HOME": str(HOME), "PATH": "/usr/bin:/bin", "HOST": "127.0.0.1", "PORT": str(PEACOCK_PORT)},
                                       stdin=subprocess.DEVNULL, stdout=cls.log, stderr=subprocess.STDOUT)
        cls.addClassCleanup(cls.stop)
        wait_until(cls.up, 40, "the Peacock copy")
        helper.load()
        from worlds.hitman_woa.locations import goal_table
        cls.level_names = list(goal_table.values())
        from worlds.AutoWorld import AutoWorldRegister
        full_id = AutoWorldRegister.world_types[hitman.WORLD].location_name_to_id["Paris Completed"]
        cls.paris_challenge = f"00000000-0000-0000-0000-00{full_id}"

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

    @staticmethod
    def call(path, body=None):
        data = None if body is None else json.dumps(body).encode()
        r = urllib.request.Request(f"http://127.0.0.1:{PEACOCK_PORT}/_wf/{path}", data,
                                   {"Content-Type": "application/json"}, method="POST" if data is not None else "GET")
        try:
            return urllib.request.urlopen(r, timeout=10).read()
        except urllib.error.HTTPError as e:
            raise AssertionError(f"{path}: {e}\n{Switching.output()}") from None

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

    def setUp(self):
        self.call("test/create")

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


class SaveAndContinue(unittest.TestCase):
    def serve(self, game):
        p = subprocess.Popen([sys.executable, "MultiServer.py", "--host", "localhost", "--port", str(SERVER_PORT), game],
                             cwd=helper.ARCHIPELAGO, stdin=subprocess.PIPE, stdout=subprocess.DEVNULL,
                             stderr=subprocess.DEVNULL, text=True)
        self.addCleanup(lambda: p.poll() is None and (p.terminate(), p.wait(15)))
        return p

    def exit(self, p):
        p.stdin.write("/exit\n"); p.stdin.flush()
        p.wait(20)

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


if __name__ == "__main__":
    unittest.main()
