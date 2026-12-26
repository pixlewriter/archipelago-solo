"""Shows a popup whenever your slot receives an Archipelago item, and a corner list of the
item pickups left on the mission you're playing.

Listens as a second, text-only connection. It never sends checks or changes the game.
"""
import argparse, asyncio, fcntl, json, os, subprocess, sys, tempfile, uuid
from pathlib import Path
import websockets
import item_list

HERE = Path(__file__).resolve().parent
PLUGIN = Path.home() / "Peacock-AP/plugins/archipelago.plugin.js"


def pretty(name):
    if name.startswith("Level - "):
        return "New mission: " + name[len("Level - "):]
    if name == "Contract Piece":
        return "Contract Piece collected"
    kind, sep, rest = name.partition(" - ")
    if not sep or kind.lower() in rest.lower():
        return rest or name
    return f"{rest} ({kind})"


def pretty_source(name):
    for old, new in (("Itempickup - ", "Picked up: "), ("Disguise - ", "Wore disguise: ")):
        if name.startswith(old):
            return new + name[len(old):]
    return name


class Watcher:
    def __init__(self, args, book=None):
        self.args, self.popup = args, None
        self.book, self.list, self.last = book, None, ("", [])
        self.missing, self.difficulty, self.contract = set(), "normal", None
        self.items, self.locations = {}, {}
        self.slot, self.games, self.names = None, {}, {}
        self.welcomed = False

    def show(self, title, sub):
        print(f"{title} | {sub}", flush=True)
        if self.args.no_popup:
            return
        line = "\t".join(" ".join(x.split()) for x in (title, sub)) + "\n"
        for _ in range(2):  # restart the popup helper once if it has died
            if self.popup is None or self.popup.poll() is not None:
                self.popup = subprocess.Popen([str(HERE / "popup")], stdin=subprocess.PIPE, text=True)
            try:
                self.popup.stdin.write(line)
                self.popup.stdin.flush()
                return
            except OSError:
                self.popup = None

    def show_list(self, title, items):
        print(f"list: {title or 'hidden'} {len(items)}", flush=True)
        if self.args.no_popup:
            return
        line = json.dumps({"title": title, "items": items}) + "\n"
        for _ in range(2):
            if self.list is None or self.list.poll() is not None:
                self.list = subprocess.Popen([str(HERE / "item-list")], stdin=subprocess.PIPE, text=True)
            try:
                self.list.stdin.write(line)
                self.list.stdin.flush()
                return
            except OSError:
                self.list = None

    def set_contract(self, contract):
        self.contract = contract
        self.refresh()

    def refresh(self):
        if self.book is None:
            return
        mission = self.book.mission(self.contract)
        names = self.locations.get(self.games.get(self.slot), {})
        items = self.book.left(mission, {names.get(i) for i in self.missing}, self.difficulty) if mission else []
        now = (mission, items) if items else ("", [])
        if now != self.last:
            self.last = now
            self.show_list(*now)

    async def follow_mission(self):
        while True:
            try:
                self.set_contract(await asyncio.to_thread(item_list.current_contract, self.args.mission_url))
            except Exception as e:  # the list must never stop the popups
                print(f"list problem: {e!r}", flush=True)
            await asyncio.sleep(2)

    def handle(self, m):
        cmd = m["cmd"]
        if cmd == "DataPackage":
            for game, d in m["data"]["games"].items():
                self.items[game] = {v: k for k, v in d["item_name_to_id"].items()}
                self.locations[game] = {v: k for k, v in d["location_name_to_id"].items()}
        elif cmd == "ConnectionRefused":
            sys.exit("The server refused the connection: " + ", ".join(m.get("errors", [])))
        elif cmd == "Connected":
            self.slot = m["slot"]
            self.games = {int(k): v["game"] for k, v in m["slot_info"].items()}
            self.names = {p["slot"]: p["alias"] for p in m["players"]}
            self.missing = set(m.get("missing_locations", []))
            self.difficulty = m.get("slot_data", {}).get("difficulty", "normal")
            self.refresh()
            if not self.welcomed:
                self.welcomed = True
                self.show("Item popups are on", "You'll see new items here")
        elif cmd == "RoomUpdate" and "checked_locations" in m:
            self.missing -= set(m["checked_locations"])
            self.refresh()
        elif cmd == "PrintJSON" and m.get("type") in ("ItemSend", "ItemCheat") and m.get("receiving") == self.slot:
            it = m["item"]
            name = self.items.get(self.games.get(self.slot), {}).get(it["item"], f"Item {it['item']}")
            if m["type"] == "ItemCheat":
                sub = "Sent by the server"
            else:
                sub = pretty_source(self.locations.get(self.games.get(it["player"]), {}).get(it["location"], ""))
                if it["player"] != self.slot:
                    sub = f"From {self.names.get(it['player'], 'another player')}: {sub}"
            self.show(pretty(name), sub)

    async def run(self):
        follower = asyncio.create_task(self.follow_mission()) if self.book else None  # kept so it isn't dropped
        while True:
            try:
                async with websockets.connect(f"ws://{self.args.connect}", max_size=None) as ws:
                    async for raw in ws:
                        for m in json.loads(raw):
                            if m["cmd"] == "RoomInfo":
                                await ws.send(json.dumps([
                                    {"cmd": "GetDataPackage", "games": m["games"]},
                                    {"cmd": "Connect", "password": self.args.password, "game": "", "name": self.args.name,
                                     "uuid": str(uuid.getnode()), "items_handling": 0, "tags": ["TextOnly"], "slot_data": True,
                                     "version": {"major": 0, "minor": 6, "build": 7, "class": "Version"}}]))
                            else:
                                self.handle(m)
            except (OSError, websockets.WebSocketException):
                pass
            if self.args.parent_pid and not alive(self.args.parent_pid):
                return
            await asyncio.sleep(3)


def alive(pid):
    try:
        os.kill(pid, 0)
        return True
    except OSError:
        return False


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--connect", default="localhost:38281")
    p.add_argument("--name", default="Agent47")
    p.add_argument("--password", default="")
    p.add_argument("--no-popup", action="store_true")
    p.add_argument("--parent-pid", type=int, help="stop once this process has ended")
    p.add_argument("--mission-url", default=item_list.MISSION_URL)
    args = p.parse_args()
    lock = open(Path(tempfile.gettempdir()) / f"hitman-item-popups-{args.connect.replace(':', '-')}.lock", "w")
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except OSError:
        sys.exit("Item popups are already running.")
    try:
        book = item_list.Book(PLUGIN.read_text())
    except (OSError, ValueError) as e:
        book = None
        print(f"The item list is off: {e}", flush=True)
    try:
        asyncio.run(Watcher(args, book).run())
    except KeyboardInterrupt:
        pass
