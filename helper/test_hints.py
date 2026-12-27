import json, os, re, subprocess, sys, tempfile, threading, time, unittest
from pathlib import Path

from fake_website import answers, made_game, spare_port
from generic import ARCHIPELAGO
from test_relay import until

HERE = Path(__file__).resolve().parent


class Solo(unittest.TestCase):
    """A run on this computer, with 20 places, so a hint costs 2 points."""

    def setUp(self):
        self.folder = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.file = made_game(self.folder, [("Robin <3", "Meadow", {1000 + n: (n, 1, 0) for n in range(1, 21)})])
        self.port, self.lines, self.log = spare_port(), [], self.folder / "server.log"
        self.serve()

    def serve(self):
        self.out = open(self.log, "a")
        self.addCleanup(self.out.close)
        self.server = subprocess.Popen([sys.executable, "MultiServer.py", "--host", "localhost", "--port", str(self.port), str(self.file)],
                                       cwd=ARCHIPELAGO, stdin=subprocess.PIPE, stdout=self.out, stderr=self.out, text=True)
        self.addCleanup(self.stop, self.server)
        self.assertTrue(until(lambda: answers(self.port)))

    @staticmethod
    def stop(p):
        if p.poll() is None:
            p.kill()
        p.wait()
        if p.stdin:
            p.stdin.close()

    def listen(self):
        p = subprocess.Popen([sys.executable, "-B", str(HERE / "hints.py"), "--port", str(self.port), "--name=Robin <3"],
                             stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True)
        threading.Thread(target=lambda: self.lines.extend(iter(p.stdout.readline, "")), daemon=True).start()
        self.addCleanup(p.stdout.close)
        self.addCleanup(self.stop, p)
        return p

    def all(self, key): return [j[key] for j in map(json.loads, list(self.lines)) if key in j]
    def state(self): return (self.all("hints") or [None])[-1]

    def say(self, p, text):
        p.stdin.write(text + "\n")
        p.stdin.flush()

    def earn(self, *places):
        for i in places:
            self.say(self.server, f"/send_location 'Robin <3' Meadow place {i}")

    def test_asking(self):
        p = self.listen()
        self.assertTrue(until(self.state))
        self.assertEqual(self.state(), {"points": 0, "cost": 2, "each": 1, "percent": 10, "total": 20, "have": {}, "list": []})
        self.earn(1001, 1002)
        self.assertTrue(until(lambda: self.state()["points"] == 2))
        self.assertEqual(self.state()["have"], {"1": 1, "2": 1})
        self.say(p, "/hint 9")
        self.assertTrue(until(lambda: self.all("answer")))
        self.assertEqual(self.all("answer"), ["new"])
        self.assertEqual([(h["item"], h["place"]) for h in self.state()["list"]], [("Meadow item 9", "Meadow place 1009")])
        self.earn(1009)
        self.assertTrue(until(lambda: self.state()["list"][0]["found"]))
        self.assertNotIn(" playing ", self.log.read_text())  # or the app would think the game is connected

    def test_the_price_can_change_in_a_run_that_has_begun(self):
        p = self.listen()
        self.earn(1001, 1002, 1003, 1004)
        self.assertTrue(until(lambda: self.state() and self.state()["points"] == 4))
        self.say(p, "/hint 9")
        self.assertTrue(until(lambda: self.state()["points"] == 2))
        self.say(self.server, "/option hint_cost 5")
        self.assertTrue(until(lambda: self.state()["cost"] == 1))
        self.assertEqual((self.state()["points"], self.state()["percent"]), (3, 5))  # the hint from before costs less too
        self.say(self.server, "/option hint_cost 20")
        self.assertTrue(until(lambda: self.state()["points"] == 0))
        self.say(self.server, "/option hint_cost 0")
        self.assertTrue(until(lambda: self.state()["cost"] == 0))

    def test_it_comes_back_after_the_server_does(self):
        self.listen()
        self.assertTrue(until(self.state))
        self.stop(self.server)
        self.assertTrue(until(lambda: self.state() is None))
        self.serve()
        self.assertTrue(until(self.state))

    def test_it_ends_when_told(self):
        p = self.listen()
        self.assertTrue(until(self.state))
        self.say(p, "/exit")
        self.assertEqual(p.wait(5), 0)

    def test_it_ends_when_the_app_does(self):
        p = self.listen()
        self.assertTrue(until(self.state))
        p.stdin.close()
        self.assertEqual(p.wait(5), 0)
