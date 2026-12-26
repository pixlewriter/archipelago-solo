"""Stands in for the game server in a shared run.

Games connect here as if the run were on this computer. The relay finds the room at archipelago.gg, makes sure
it is the right one, and passes messages on. It sends the checks itself, over a connection of its own, and keeps
each one on disk until the room confirms it. Rooms close and move often, so games never notice when one does.
"""
import argparse, asyncio, collections, json, logging, os, signal, ssl, sys, threading, time
from pathlib import Path

import certifi
from websockets.asyncio.client import connect
from websockets.asyncio.server import serve
from websockets.exceptions import WebSocketException

from check_keeper import CheckKeeper, replace
from hint_desk import HintDesk, wanted
from website import AGENT, SITE, RoomGone, Unreachable, Website

LISTENERS = {"TextOnly", "Tracker", "HintGame"}  # Archipelago takes no checks from these
ANSWERS = {"LocationScouts": "LocationInfo", "Get": "Retrieved", "GetDataPackage": "DataPackage"}
GOAL = 30


class WrongRoom(Exception): pass
class NeedsPassword(Exception): pass


AWAY = (OSError, WebSocketException, Unreachable, asyncio.TimeoutError, WrongRoom, RoomGone, NeedsPassword, ValueError, KeyError)


def tell(**what):
    print(json.dumps(what), flush=True)


def save(file, what):
    """For notes the relay can do without. A full disk mustn't cut off the room."""
    new = file.with_suffix(".new")
    try:
        new.write_text(json.dumps(what), encoding="utf-8")
        replace(new, file)
    except OSError as e:
        print(f"{file.name} couldn't be saved: {e.strerror}", file=sys.stderr, flush=True)


class Room:
    """The way to the room, wherever it is now."""

    def __init__(self, folder, site):
        self.file = Path(folder) / "room.json"
        self.info = {"seed": None} | json.loads(self.file.read_text(encoding="utf-8"))  # the apps leave empty values out
        self.web = Website(site)
        self.port, self.finding = None, asyncio.Lock()
        self.ready = asyncio.Event()  # the relay itself is signed in
        self.tls = ssl.create_default_context(cafile=certifi.where()) if self.web.secure else None

    async def open(self):
        """A connection to the right room, and its first message."""
        async with self.finding:
            if self.port is None:
                self.port = await asyncio.to_thread(self.web.wake, self.info["room"])
            port = self.port
        ws = None
        try:
            ws = await connect(f"{'wss' if self.tls else 'ws'}://{self.web.host}:{port}", ssl=self.tls, max_size=None, open_timeout=10,
                               close_timeout=2, ping_interval=15, ping_timeout=15, user_agent_header=AGENT)
            hello = await asyncio.wait_for(ws.recv(), 10)
            about = json.loads(hello)[0]
            if self.info["seed"] and about["seed_name"] != self.info["seed"]:
                raise WrongRoom
            if about["password"]:
                raise NeedsPassword
            return ws, hello, about
        except BaseException:
            if self.port == port:
                self.port = None
            if ws:
                await ws.close()
            raise

    def remember(self, seed):
        self.info["seed"] = seed
        save(self.file, self.info)


class Own:
    """The relay's own connection: it sends the checks, asks for hints and hears about items."""

    def __init__(self, room, keeper):
        self.room, self.keeper = room, keeper
        self.ws, self.signed, self.goal_there = None, False, False
        self.names, self.players, self.items = {}, {}, []
        self.shown, self.unsent, self.unsaved = collections.Counter(), None, False
        self.places = None  # what this player has, once the room said so
        self.status = None
        self.changed = asyncio.Event()
        self.desk = HintDesk(tell)

    def say_status(self, s):
        if s != self.status:
            self.status = s
            tell(room=s)

    @property
    def left(self): return len(self.keeper.waiting) + (self.keeper.finished and not self.goal_there)

    def say_unsent(self):
        if self.left != self.unsent:
            self.unsent = self.left
            tell(unsent=self.unsent)
        if self.keeper.unsaved != self.unsaved:
            self.unsaved = self.keeper.unsaved
            tell(unsaved=self.unsaved)
        self.changed.set()

    async def keep_saving(self):
        while True:
            await asyncio.sleep(5)
            if self.keeper.unsaved:
                self.keeper.save()
                self.say_unsent()

    async def run(self):
        delay, been, wrong = 1, False, 0
        self.say_status("connecting")
        self.say_unsent()
        while True:
            try:
                self.ws, _, about = await self.room.open()
                await self.talk(about)
            except NeedsPassword:
                return self.say_status("password")
            except RoomGone:
                self.say_status("gone")
                delay = 30
            except WrongRoom:  # usually another room that got the port of this one while it slept
                wrong += 1
                self.say_status("wrong room" if wrong > 5 else "reconnecting" if been else "connecting")
            except Unreachable as e:
                if not been:
                    tell(trouble=str(e))
            except AWAY:
                pass
            finally:
                if self.signed:
                    delay, been, wrong = 1, True, 0
                if been and self.status == "connected":
                    self.say_status("reconnecting")
                self.signed = False
                self.desk.dropped()
                self.room.ready.clear()
                if self.ws:
                    self.room.port = None
                    ws, self.ws = self.ws, None
                    await ws.close()
            await asyncio.sleep(delay)
            delay = min(30, delay * 2)

    async def send(self, *commands):
        await self.ws.send(json.dumps(commands))

    async def talk(self, about):
        me = self.room.info
        await self.send({"cmd": "Connect", "password": None, "game": next(p["game"] for i, p in enumerate(me["players"], 1) if i == me["slot"]),
                         "name": me["player"], "uuid": f"relay-{me['room']}", "tags": ["AP", "NoText"], "version": about["version"],
                         "items_handling": 7, "slot_data": False})
        async for message in self.ws:
            for c in json.loads(message):
                self.desk.hear(c)
                match c["cmd"]:
                    case "ConnectionRefused": raise WrongRoom
                    case "Connected": await self.signed_in(c, about)
                    case "RoomUpdate" if "checked_locations" in c:
                        self.keeper.confirm(c["checked_locations"])
                        self.say_unsent()
                    case "Retrieved":
                        self.goal_there = self.goal_there or GOAL in c["keys"].values()
                        self.say_unsent()
                    case "DataPackage":
                        for game, p in c["data"]["games"].items():
                            self.names[game] = ({v: k for k, v in p["item_name_to_id"].items()}, {v: k for k, v in p["location_name_to_id"].items()})
                        self.show_items()
                    case "ReceivedItems":
                        self.items = self.items[:c["index"]] + c["items"]
                        self.show_items()

    async def signed_in(self, c, about):
        me = self.room.info
        slots = {int(k): v for k, v in c["slot_info"].items()}
        if not me["seed"]:
            there = [{"name": s["name"], "game": s["game"]} for _, s in sorted(slots.items()) if s["type"] != 2]
            if there != me["players"] or c["slot"] != me["slot"]:
                raise WrongRoom
            self.room.remember(about["seed_name"])
        self.players = slots
        has = set(c["checked_locations"])
        self.places = has | set(c["missing_locations"])
        save(self.room.file.parent / "places.json", sorted(self.places))
        self.keeper.only(self.places)
        self.keeper.confirm(has)
        self.keeper.lost(self.keeper.sent - has)
        self.goal_there = False
        self.signed = True
        self.say_status("connected")
        self.room.ready.set()
        if missing := sorted({s["game"] for s in slots.values()} - self.names.keys()):
            await self.send({"cmd": "GetDataPackage", "games": missing})
        await self.pass_on(self.keeper.waiting)
        self.say_unsent()
        await self.desk.signed_in(self.send, about, c)

    async def pass_on(self, places):
        """Sends checks if the room is there. If it isn't, signing in sends whatever is waiting."""
        if not self.signed:
            return
        commands = [{"cmd": "LocationChecks", "locations": sorted(places)}] if places else []
        if self.keeper.finished and not self.goal_there:
            commands += [{"cmd": "StatusUpdate", "status": GOAL}, {"cmd": "Get", "keys": [f"_read_client_status_0_{self.room.info['slot']}"]}]
        try:
            if commands:
                await self.send(*commands)
        except WebSocketException:
            pass

    async def add(self, places):
        places = places if self.places is None else places & self.places
        self.keeper.add(places)
        self.say_unsent()
        await self.pass_on(self.keeper.waiting & places)

    async def finish(self):
        self.keeper.finished = True
        self.say_unsent()
        await self.pass_on(())

    def show_items(self):
        me = self.room.info
        if not self.players or {s["game"] for s in self.players.values()} - self.names.keys():
            return
        if not self.desk.names:
            self.desk.named(self.names, self.players)
        starting = [i["item"] for i in self.items if i["location"] == -2]
        if starting:
            save(self.room.file.parent / "starting.json", starting)
        seen = collections.Counter()
        for i in self.items:
            key = (i["item"], i["location"], i["player"])
            seen[key] += 1
            if seen[key] <= self.shown[key]:
                continue
            self.shown[key] += 1
            who = self.players.get(i["player"]) if i["location"] >= 0 else None
            place = (self.names[who["game"]][1].get(i["location"], f"Place {i['location']}") if who
                     else "Starting item" if i["location"] == -2 else "Sent by the server")
            mine = self.names[self.players[me["slot"]]["game"]][0]
            kind = "trap" if i["flags"] & 4 else "key" if i["flags"] & 1 else "useful" if i["flags"] & 2 else ""
            tell(item=mine.get(i["item"], f"Item {i['item']}"), place=place, **{"from": who["name"] if who else ""}, kind=kind)


class Link:
    """One program on this computer and its own way to the room."""
    playing = set()

    def __init__(self, game, room, own):
        self.game, self.room, self.own = game, room, own
        self.up = None
        self.hello, self.welcomed, self.repeat = None, False, False
        self.queue, self.asked, self.follows, self.status = [], [], set(), None
        self.there, self.given = [], []  # the items the room lists, and those the game was given

    @property
    def listens(self): return bool(LISTENERS & set(self.hello.get("tags") or ())) if self.hello else False

    async def run(self):
        up = asyncio.create_task(self.stay_connected())
        try:
            async for message in self.game:
                await self.from_game(message)
        except WebSocketException:
            pass
        finally:
            up.cancel()
            await asyncio.gather(up, return_exceptions=True)
            self.show(False)

    def show(self, on):
        before = bool(Link.playing)
        (Link.playing.add if on else Link.playing.discard)(self)
        if bool(Link.playing) != before:
            tell(game=on)

    async def from_game(self, message):
        try:
            commands = json.loads(message)
        except ValueError:
            return
        commands = commands if isinstance(commands, list) else [commands]
        out = [c for c in commands if isinstance(c, dict) and await self.passes(c)]
        if self.up:
            await self.transmit(self.up, out, message if len(out) == len(commands) else None)
        else:
            self.queue += [c for c in out if c.get("cmd") not in ("Bounce", "Connect")]

    async def passes(self, c):
        """Whether the room should get this from here. Checks go to the keeper instead."""
        match c.get("cmd"):
            case "Connect":
                if c.get("name") != self.room.info["player"]:
                    await self.game.send(json.dumps([{"cmd": "ConnectionRefused", "errors": ["InvalidSlot"]}]))
                    return False
                self.hello = c
            case "ConnectUpdate" if self.hello:
                self.hello |= {k: v for k, v in c.items() if k in ("tags", "items_handling")}
            case "Sync":
                self.given = []  # it wants everything again
            case "SetNotify":
                self.follows |= {k for k in c.get("keys", ()) if isinstance(k, str)}
            case "LocationChecks" if not self.listens:
                if self.hello:
                    await self.own.add({i for i in c.get("locations", ()) if type(i) is int})
                return False
            case "StatusUpdate" if not self.listens:
                if self.hello and c.get("status") == GOAL:
                    await self.own.finish()
                    return False
                self.status = c
        return True

    async def transmit(self, ws, commands, raw=None):
        if not commands:
            return
        self.asked += [c for c in commands if c.get("cmd") in ANSWERS]
        try:
            await ws.send(raw if raw is not None else json.dumps(commands))
        except WebSocketException:  # what was asked is asked again later
            self.queue += [c for c in commands if c.get("cmd") not in ANSWERS and c.get("cmd") not in ("Bounce", "Connect")]

    async def stay_connected(self):
        delay, told = 1, False
        while True:
            ws = None
            try:
                await self.room.ready.wait()
                ws, first, _ = await self.room.open()
                if not told:
                    await self.game.send(first)
                    told = True
                if self.hello:
                    self.repeat = self.welcomed
                    await ws.send(json.dumps([self.hello]))
                else:
                    await self.catch_up(ws)
                async for message in ws:
                    delay = 1
                    await self.from_room(ws, message)
            except AWAY:
                pass
            finally:
                self.up = None
                self.queue, self.asked = self.asked + self.queue, []
                if ws:
                    await ws.close()
            await asyncio.sleep(delay)
            delay = min(30, delay * 2)

    async def catch_up(self, ws):
        while self.queue:
            commands, self.queue = self.queue, []
            await self.transmit(ws, commands)
        self.up = ws

    def new_items(self, c):
        """What the game hasn't been given. A room lists everything again after a drop, and may have lost a minute,
        but some games count each item as it comes."""
        self.there = self.there[:c["index"]] + c["items"]
        key = lambda i: (i["item"], i["location"], i["player"])
        had, new = collections.Counter(map(key, self.given)), []
        for i in self.there:
            if had[key(i)]:
                had[key(i)] -= 1
            else:
                new.append(i)
        start, self.given = len(self.given), self.given + new
        return c | {"index": start, "items": new}

    async def from_room(self, ws, message):
        commands, changed = json.loads(message), False
        for n, c in enumerate(commands):
            if c["cmd"] == "Connected":
                if self.repeat:  # the game is signed in already
                    commands[n] = {"cmd": "RoomUpdate"} | {k: c[k] for k in ("players", "hint_points", "checked_locations") if k in c}
                    changed, self.repeat = True, False
                    again = ([{"cmd": "SetNotify", "keys": sorted(self.follows)}] if self.follows else []) + ([self.status] if self.status else [])
                    await self.transmit(ws, again)
                self.welcomed = True
                if not self.listens:
                    self.show(True)
            elif c["cmd"] == "ReceivedItems":
                new = self.new_items(c)
                if new != c:
                    commands[n], changed = new if new["items"] else None, True
            elif c["cmd"] in ANSWERS.values():
                first = next((a for a in self.asked if ANSWERS[a["cmd"]] == c["cmd"]), None)
                if first is not None:
                    self.asked.remove(first)
        commands = [c for c in commands if c]
        if commands:
            await self.game.send(json.dumps(commands) if changed else message)
        if self.welcomed and not self.up:
            await self.catch_up(ws)


async def main():
    p = argparse.ArgumentParser()
    p.add_argument("--port", type=int, required=True)
    p.add_argument("--run", required=True)
    p.add_argument("--site", default=SITE)
    args = p.parse_args()
    logging.getLogger("websockets").setLevel(logging.CRITICAL)
    loop, stop = asyncio.get_running_loop(), asyncio.Event()

    def listen():
        for line in sys.stdin:
            if line.strip() == "/exit":
                loop.call_soon_threadsafe(stop.set)
            elif (item := wanted(line)) is not None:
                asyncio.run_coroutine_threadsafe(own.desk.ask(item), loop)
    for s in (signal.SIGTERM, signal.SIGINT):
        signal.signal(s, lambda *_: loop.call_soon_threadsafe(stop.set))

    room = Room(args.run, args.site)
    own = Own(room, CheckKeeper(room.file.parent / "unsent.json"))
    threading.Thread(target=listen, daemon=True).start()
    async with serve(lambda game: Link(game, room, own).run(), "localhost", args.port, max_size=None, ping_interval=None, close_timeout=1):
        keep, saving = asyncio.create_task(own.run()), asyncio.create_task(own.keep_saving())
        keep.add_done_callback(lambda t: t.cancelled() or not t.exception() or stop.set())
        await stop.wait()
        if keep.done() and keep.exception():
            print(f"The relay stopped: {keep.exception()!r}", file=sys.stderr, flush=True)
            os._exit(1)
        await asyncio.sleep(0.3)  # a check made just now may still be on its way here
        end = time.monotonic() + 10
        while own.left and time.monotonic() < end and not keep.done():
            own.changed.clear()
            try:
                await asyncio.wait_for(own.changed.wait(), max(0.01, end - time.monotonic()))
            except asyncio.TimeoutError:
                pass
        saving.cancel()
        if own.keeper.unsaved:
            own.keeper.save()
        tell(unsent=own.left)
        if own.ws:
            await own.ws.close()
        sys.stdout.flush()
        os._exit(0)  # a slow answer from the website may still be on its way


if __name__ == "__main__":
    asyncio.run(main())
