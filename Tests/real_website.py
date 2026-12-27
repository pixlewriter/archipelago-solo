"""Shared games against Archipelago's own website code, started with ROOM_TIMEOUT=25 scripts/local-website.sh.
Usage: python Tests/real_website.py [http://localhost:8765]. The site has no HITMAN or Balatro, like archipelago.gg."""
import json, sys, tempfile, time, unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / "helper"))
import creating, shared, solo_helper
from test_relay import Game, Relay, until
from fake_website import read_game, spare_port

SITE = sys.argv.pop(1) if len(sys.argv) > 1 else "http://localhost:8765"
assert SITE.startswith("http://localhost:")  # never the real one


class RealWebsite(unittest.TestCase):
    def test_a_shared_game_from_start_to_finish(self):
        shared.SITE = SITE
        base = Path(self.enterContext(tempfile.TemporaryDirectory()))
        settings = lambda g: solo_helper.describe({"game": g})["defaults"]
        files = []
        for game, name in (("hitman", "Sam"), ("shapez", "Alex")):
            files.append(str(base / f"{name}.yaml"))
            creating.export({"game": game, "settings": settings(game), "name": name, "path": files[-1]})
        run = base / "Games" / "one"
        run.mkdir(parents=True)
        made = creating.generate_shared({"game": "balatro", "settings": settings("balatro"), "name": "Robin", "files": files, "out_dir": str(run), "hint_cost": 5})
        session = base / "session"
        ask = {"run_dir": str(run), "session_file": str(session)}
        room = creating.make_room(ask)
        self.assertEqual(creating.make_room(ask), room)
        web = creating.Website(SITE)
        web.sign_in(session.read_text().strip())
        self.assertEqual([[r["room_id"], r["seed_id"], r["tracker"]] for r in web.owned("get_rooms")], [[room["room"], room["seed_page"], room["tracker"]]])
        # The answer to a lost upload is looked for in this list.
        (run / "making.json").write_text(json.dumps({"known_seeds": []}))
        self.assertEqual(creating.make_room(ask), room)

        # Robin plays Balatro as the creator. Sam joins by the link and plays HITMAN.
        link = f"{SITE}/room/{room['room']}"
        found = shared.room({"link": link})
        self.assertEqual([(p["name"], p["kind"], p["blocked"]) for p in found["players"]], [("Robin", "balatro", None), ("Sam", "hitman", None), ("Alex", "shapez", None)])
        players = [{"name": p["name"], "game": p["game"]} for p in found["players"]]
        (run / "room.json").write_text(json.dumps({"room": room["room"], "tracker": room["tracker"], "seed": made["seed"], "slot": 1, "player": "Robin", "mine": True, "players": players}))
        other = base / "Games" / "two"
        other.mkdir()
        (other / "room.json").write_text(json.dumps({"room": found["room"], "tracker": found["tracker"], "slot": 2, "player": "Sam", "mine": False, "players": players}))
        data = read_game(Path(made["file"]).read_bytes())
        relays, games = [], []
        for folder, name, game in ((run, "Robin", "Balatro"), (other, "Sam", players[1]["game"])):
            port = spare_port()
            relays.append(Relay(folder, SITE, port))
            self.addCleanup(relays[-1].kill)
            games.append(Game(port, name, game))
        for r, g in zip(relays, games):
            self.assertTrue(until(lambda: g.got("Connected"), 60), (r.lines, r.errors))
        # One of Robin's places holds something for Sam.
        gift, (item, _, _) = next((p, v) for p, v in data["locations"][1].items() if v[1] == 2)
        early = [gift] + [p for p in data["locations"][1] if p != gift][:max(1, len(data["locations"][1]) * 5 // 100) - 1]  # the room keeps the price chosen here
        for p in early:
            games[0].check(p)
        words = solo_helper.Words(data)
        expected = {"item": words.item(2, item), "place": words.place(1, gift), "from": "Robin"}
        self.assertTrue(until(lambda: any({k: json.loads(l).get(k) for k in expected} == expected for l in list(relays[1].lines) if '"item"' in l)), relays[1].lines[-3:])

        # Robin has earned one hint by now.
        self.assertTrue(until(lambda: (h := relays[0].all("hints")) and h[-1] and h[-1]["points"] == h[-1]["cost"] == len(early)), relays[0].all("hints")[-1:])
        wanted = next(i for p, (i, owner, _) in data["locations"][1].items() if owner == 1 and p not in early)
        relays[0].program.stdin.write(f"/hint {wanted}\n")
        relays[0].program.stdin.flush()
        self.assertTrue(until(lambda: relays[0].all("answer")), relays[0].lines[-3:])
        self.assertEqual((relays[0].all("answer"), relays[0].all("hints")[-1]["points"]), (["new"], 0))
        self.assertIn((wanted, "Robin", False), [(h["id"], h["to"], h["found"]) for h in relays[0].all("hints")[-1]["list"]])

        # The room falls asleep. A check made then arrives once it wakes.
        port = web.room(room["room"])["port"]
        asleep = until(lambda: not web.answers(port), 60, 0.5)
        self.assertTrue(asleep, "the room never slept")
        later = next(p for p in data["locations"][1] if p not in early)
        games[0].check(later)
        self.assertTrue(until(lambda: relays[0].all("unsent")[-1] == 0 and relays[0].room() == "connected" and "reconnecting" in relays[0].all("room"), 60),
                        relays[0].lines)
        self.assertFalse(games[0].closed)
        time.sleep(1)
        for r in relays:
            r.exit()
        self.assertEqual(sorted(json.loads((run / "unsent.json").read_text())["sent"]), sorted([*early, later]))

        # What the website says about it. It looks at the room about once a minute.
        counted = lambda: until(lambda: (s := shared.shared({"game": "hitman", "run_dir": str(other)}))["players"][0]["done"] == len(early) + 1 and s, 75, 3)
        state = counted()
        if not state:
            # The site can lose what a room heard just before it closed. Continuing the run sends it again.
            print("The website lost the last check. Continuing the run.")
            again = Relay(run, SITE, spare_port())
            self.addCleanup(again.kill)
            state = counted() or counted()
            again.exit()
        self.assertTrue(state, shared.shared({"game": "hitman", "run_dir": str(other)})["players"])
        self.assertIsNone(state["warning"])
        self.assertIn({"item": expected["item"], "source": f"From Robin: {expected['place']}"}, [{k: i[k] for k in ("item", "source")} for i in state["received"]["items"]])
        self.assertEqual([p["total"] for p in state["players"]], [len(data["locations"][n]) for n in (1, 2, 3)])


if __name__ == "__main__":
    unittest.main(argv=sys.argv[:1])
