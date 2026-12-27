"""A stand-in for archipelago.gg on this computer, for tests. Its rooms are real Archipelago servers."""
import contextlib, http.server, io, json, pickle, os, re, socket, subprocess, sys, tempfile, threading, time, urllib.parse, uuid, zipfile, zlib
from base64 import urlsafe_b64encode
from email import message_from_bytes
from pathlib import Path

from generic import ARCHIPELAGO, load


def spare_port():
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


def answers(port):
    with contextlib.suppress(OSError), socket.create_connection(("localhost", port), 1):
        return True
    return False


def short(u):
    return urlsafe_b64encode(u.bytes).rstrip(b"=").decode()


def package(items, places):
    from worlds.AutoWorld import data_package_checksum
    p = {"item_name_groups": {}, "item_name_to_id": items, "location_name_groups": {}, "location_name_to_id": places}
    return p | {"checksum": data_package_checksum(p)}


def made_game(folder, players, seed="12345", starting=None, packages=None, slot_data=None, options=None, groups=()):
    """A game file without the wait for a real one. `players` is [(name, game, {place: (item, owner, flags)})]."""
    load()
    from NetUtils import NetworkSlot, SlotType
    from worlds import network_data_package
    games = {g for _, g, _ in players}
    known = {g: network_data_package["games"][g] for g in games | {"Archipelago"} if g in network_data_package["games"]}
    known |= {g: package({f"{g} item {i}": i for i in range(1, 100)}, {f"{g} place {i}": i for i in range(1001, 1100)})
              for g in games - known.keys()}
    known |= packages or {}
    n = range(1, len(players) + 1)
    data = {
        "slot_data": {i: (slot_data or {}).get(i, {}) for i in n},
        "slot_info": {i: NetworkSlot(p[0], p[1], SlotType.player) for i, p in zip(n, players)},
        "connect_names": {p[0]: (0, i) for i, p in zip(n, players)},
        "locations": {i: p[2] for i, p in zip(n, players)},
        "checks_in_area": {}, "server_options": options or {}, "er_hint_data": {},
        "precollected_items": {i: (starting or {}).get(i, []) for i in n}, "precollected_hints": {i: set() for i in n},
        "version": (0, 6, 8), "tags": ["AP"], "minimum_versions": {"server": (0, 5, 0), "clients": {i: (0, 5, 0) for i in n}},
        "seed_name": seed, "spheres": [], "datapackage": known, "race_mode": 0}
    for i, (name, game, members) in enumerate(groups, len(players) + 1):  # item links
        data["slot_info"][i] = NetworkSlot(name, game, SlotType.group, members)
    file = Path(folder) / f"AP_{seed}.zip"
    with zipfile.ZipFile(file, "w") as z:
        z.writestr(f"AP_{seed}.archipelago", b"\x03" + zlib.compress(pickle.dumps(data)))
        z.writestr(f"AP_{seed}_Spoiler.txt", "every secret")
    return file


def read_game(data):
    load()
    from Utils import restricted_loads
    with zipfile.ZipFile(io.BytesIO(data)) as z:
        return restricted_loads(zlib.decompress(z.read(next(n for n in z.namelist() if n.endswith(".archipelago")))[1:]))


class Room:
    def __init__(self, folder, data, seed, owner=None, password=None):
        self.id, self.tracker, self.seed, self.owner = short(uuid.uuid4()), short(uuid.uuid4()), seed, owner
        self.file = Path(folder) / f"{self.id.replace('-', '_')}.zip"
        self.file.write_bytes(data)
        self.made, self.password = read_game(data), password
        self.port, self.next_port, self.server, self.lock = 0, None, None, threading.RLock()
        self.wakes, self.pause = 0, self.file.with_suffix(".pause")
        self.log = open(self.file.with_suffix('.log'), 'a')
        self.fails = 0

    @property
    def awake(self):
        return self.server is not None and self.server.poll() is None

    def wake(self):
        with self.lock:
            if self.awake:
                return
            self.wakes += 1
            if self.fails:
                self.fails -= 1
                self.port = -1
                return
            port = self.next_port or (self.port if self.port > 0 else 0) or spare_port()
            self.next_port = None
            self.server = subprocess.Popen(
                [sys.executable, str(Path(__file__).resolve()), str(self.pause), "--host", "localhost", "--port", str(port), "--loglevel", "error"]
                + (["--password", self.password] if self.password else []) + [str(self.file)],
                cwd=ARCHIPELAGO, stdin=subprocess.PIPE, stdout=self.log, stderr=self.log, text=True)
            for _ in range(300):
                if answers(port) or not self.awake:
                    break
                time.sleep(0.1)
            self.port = port

    def say(self, text):
        self.server.stdin.write(text + "\n")
        self.server.stdin.flush()

    def sleep(self):
        with self.lock:
            if self.awake:
                self.server.terminate()
                self.server.wait(20)

    def crash(self):
        with self.lock:
            self.server.kill()
            self.server.wait()
            self.pause.unlink(missing_ok=True)

    def freeze(self):
        """It stays connected but stops answering."""
        self.say("/freeze")
        while not self.pause.exists():
            time.sleep(0.01)

    def thaw(self):
        self.pause.unlink()

    def save(self):
        """What the room knows now. The real website saves about once a minute."""
        from Utils import restricted_loads
        file = self.file.with_suffix(".apsave")
        with self.lock:
            if self.awake:
                before = file.stat().st_mtime_ns if file.exists() else 0
                self.say("/save")
                for _ in range(200):
                    if file.exists() and file.stat().st_mtime_ns != before:
                        break
                    time.sleep(0.02)
            for _ in range(50):
                try:
                    return restricted_loads(zlib.decompress(file.read_bytes())) if file.exists() else {}
                except (zlib.error, EOFError, pickle.UnpicklingError):  # still being written
                    time.sleep(0.02)
        return {}


def players_in(made):
    """The real website leaves item links out."""
    return [[s.name, s.game] for s in made["slot_info"].values() if int(s.type) != 2]


class TestFolder(tempfile.TemporaryDirectory):
    """On Windows, a server that was just ended can hold its log a moment longer."""

    def cleanup(self):
        for attempt in range(50):
            try:
                return super().cleanup()
            except PermissionError:
                if attempt == 49:
                    raise
                time.sleep(0.2)


class FakeWebsite:
    def __enter__(self):
        load()
        self.folder = TestFolder(prefix="fake website ")
        self.rooms, self.seeds, self.failures, self.asked, self.released = {}, {}, [], [], threading.Event()
        self.down = False
        site = self

        class Handler(http.server.BaseHTTPRequestHandler):
            def log_message(self, *a): pass
            def do_GET(self): site.answer(self)
            def do_POST(self): site.answer(self)

        class Server(http.server.ThreadingHTTPServer):
            def handle_error(self, *a): pass
        self.server = Server(("127.0.0.1", 0), Handler)
        self.server.daemon_threads = True
        self.url = f"http://localhost:{self.server.server_port}"
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        return self

    def __exit__(self, *_):
        self.released.set()
        self.server.shutdown()
        self.server.server_close()
        for r in list(self.rooms.values()):
            r.log.close()
            if r.awake:
                r.crash()
        self.folder.cleanup()

    # What tests can do to it

    def add_room(self, file, password=None):
        seed = self.add_seed(Path(file).read_bytes(), None)
        room = Room(self.folder.name, self.seeds[seed][0], seed, password=password)
        self.rooms[room.id] = room
        return room.id

    def link(self, room): return f"{self.url}/room/{room}"
    def port(self, room): return self.rooms[room].port
    def sleep(self, room): self.rooms[room].sleep()
    def move(self, room): self.rooms[room].next_port = spare_port()

    def take_port(self, room, other_file):
        """Another room now runs where this one was."""
        old, other = self.rooms[room].port, self.add_room(other_file)
        self.sleep(room)
        self.move(room)
        self.rooms[other].next_port = old
        self.rooms[other].wake()
        return other

    def delete(self, room):
        self.sleep(room)
        del self.rooms[room]

    def checks_at(self, room, player=1):
        return set(self.rooms[room].save().get("location_checks", {}).get((0, player), ()))

    def fail_next(self, path, how, times=1):
        self.failures += [(path, how)] * times

    def add_seed(self, data, owner):
        seed = short(uuid.uuid4())
        self.seeds[seed] = (data, owner, zipfile.ZipFile(io.BytesIO(data)).namelist())
        return seed

    # What it answers

    def answer(self, r):
        path = urllib.parse.urlparse(r.path).path
        self.asked.append((r.command, path, r.headers.get("User-Agent")))
        body = r.rfile.read(int(r.headers.get("Content-Length") or 0))
        if self.down:
            return self.send(r, 502, "<h1>Bad Gateway</h1>")
        how = next((f for f in self.failures if path.startswith(f[0])), None)
        if how:
            self.failures.remove(how)
            if how[1] == "500":
                return self.send(r, 500, "<h1>Internal Server Error</h1>")
            if how[1] == "html":
                return self.send(r, 200, "<html>Down for maintenance</html>")
            if how[1] == "hang":
                self.released.wait(30)
                return
        status, content, headers = self.page(r, path, body)
        if how:  # "lost reply": it worked, but the answer never arrives
            r.connection.shutdown(socket.SHUT_RDWR)
            return
        self.send(r, status, content, headers)

    @staticmethod
    def send(r, status, content, headers=()):
        data = content.encode() if isinstance(content, str) else json.dumps(content).encode()
        r.send_response(status)
        r.send_header("Content-Type", "text/html" if isinstance(content, str) else "application/json")
        r.send_header("Content-Length", str(len(data)))
        for k, v in headers:
            r.send_header(k, v)
        r.end_headers()
        r.wfile.write(data)

    def page(self, r, path, body):
        gone, parts = (404, "<h1>Not Found</h1>", ()), path.strip("/").split("/")
        cookie = re.search(r"session=([\w-]+)", r.headers.get("Cookie") or "")
        owner = cookie[1] if cookie else str(uuid.uuid4())
        keep = [("Set-Cookie", f"session={owner}; Path=/; HttpOnly")]
        match parts:
            case ["session", given]:
                return 200, "<html>session</html>", [("Set-Cookie", f"session={uuid.UUID(given, version=4)}; Path=/; HttpOnly")]
            case ["room", i] if i in self.rooms:
                threading.Thread(target=self.rooms[i].wake, daemon=True).start()
                return 200, "<html>room</html>", keep
            case ["api", "room_status", i] if i in self.rooms:
                m = self.rooms[i].made
                return 200, {"tracker": self.rooms[i].tracker, "players": players_in(m),
                             "last_port": self.rooms[i].port, "last_activity": "", "timeout": 7200, "downloads": []}, keep
            case ["api", "tracker" | "static_tracker" | "slot_data_tracker" as kind, i]:
                room = next((x for x in self.rooms.values() if x.tracker == i), None)
                return (200, self.tracker(kind, room), keep) if room else gone
            case ["api", "datapackage", checksum]:
                p = next((p for x in self.rooms.values() for p in x.made["datapackage"].values() if p["checksum"] == checksum), None)
                return (200, p, keep) if p else gone
            case ["api", "get_seeds"]:
                return 200, [{"seed_id": s, "creation_time": "", "players": players_in(read_game(d))}
                             for s, (d, o, _) in self.seeds.items() if o == owner], keep
            case ["api", "get_rooms"]:
                return 200, [{"room_id": x.id, "seed_id": x.seed, "tracker": x.tracker, "last_port": x.port}
                             for x in self.rooms.values() if x.owner == owner], keep
            case ["uploads"] if r.command == "POST":
                m = message_from_bytes(b"Content-Type: " + r.headers["Content-Type"].encode() + b"\r\n\r\n" + body)
                part = next(p for p in m.get_payload() if p.get_param("name", header="Content-Disposition") == "file")
                data = part.get_payload(decode=True)
                return 302, "", keep + [("Location", f"/seed/{self.add_seed(data, owner)}")]
            case ["seed", s] if s in self.seeds:
                return 200, "<html>seed</html>", keep
            case ["new_room", s] if s in self.seeds:
                room = Room(self.folder.name, self.seeds[s][0], s, owner)
                self.rooms[room.id] = room
                return 302, "", keep + [("Location", f"/room/{room.id}")]
        return gone

    @staticmethod
    def tracker(kind, room):
        made, players = room.made, list(room.made["slot_info"])
        if kind == "static_tracker":
            return {"groups": [], "datapackage": {g: {"version": 0, "checksum": p["checksum"]} for g, p in made["datapackage"].items()},
                    "player_locations_total": [{"team": 0, "player": p, "total_locations": len(made["locations"][p])} for p in players],
                    "player_game": [{"team": 0, "player": p, "game": made["slot_info"][p].game} for p in players]}
        if kind == "slot_data_tracker":
            return [{"player": p, "slot_data": made["slot_data"][p]} for p in players]
        save = room.save()

        def each(key, name, default, change=lambda v: v, more=()):
            return [{"team": 0, "player": p, name: change(save.get(key, {}).get((0, p, *more), default))} for p in players]
        return {"aliases": [], "hints": [], "activity_timers": [], "connection_timers": [], "total_checks_done": [],
                "player_items_received": each("received_items", "items", [], lambda v: [list(i) for i in v], (True,)),
                "player_checks_done": each("location_checks", "locations", (), sorted),
                "player_status": each("client_game_state", "status", 0, int)}


def serve_room():
    """Archipelago's server, with a command that makes it stop answering. Pausing a program isn't possible on every computer."""
    import asyncio
    pause = Path(sys.argv.pop(1))
    os.chdir(ARCHIPELAGO)
    sys.path.insert(0, str(ARCHIPELAGO))
    import MultiServer

    def freeze(self):
        pause.touch()
        while pause.exists():
            time.sleep(0.02)
        return True
    MultiServer.ServerCommandProcessor._cmd_freeze = freeze
    MultiServer.ServerCommandProcessor.commands["freeze"] = freeze
    with contextlib.suppress(asyncio.CancelledError):
        asyncio.run(MultiServer.main(MultiServer.parse_args()))


if __name__ == "__main__":
    serve_room()
