"""Hints for one player: what they have, what the next one costs, and asking for one.

It speaks through whatever connection owns it. A request is sent once. It is never kept for later or repeated,
because each one can cost points.
"""
import collections, re


def wanted(line):
    """The item a line from the app asks a hint for, or None."""
    m = re.fullmatch(r"/hint (-?\d+)", line.strip())
    return int(m[1]) if m else None


class HintDesk:
    def __init__(self, tell):
        self.tell = tell
        self.send, self.key, self.slot = None, None, None
        self.points, self.percent, self.each, self.checks = 0, 0, 1, 0
        self.hints, self.items = None, []
        self.names, self.players = None, {}
        self.asking, self.before = None, set()
        self.told = None

    async def signed_in(self, send, about, connected):
        self.slot, self.key = connected["slot"], f"_read_hints_{connected['team']}_{connected['slot']}"
        self.percent, self.each = about.get("hint_cost", 0), about.get("location_check_points", 1)
        self.points = connected.get("hint_points", 0)
        self.checks = len(connected["checked_locations"]) + len(connected["missing_locations"])
        self.hints, self.send = None, send
        await send({"cmd": "SetNotify", "keys": [self.key]}, {"cmd": "Get", "keys": [self.key]})

    def named(self, names, players):
        """`names` holds each game's items and places by id. `players` is the room's own list."""
        self.names, self.players = names, players
        self.show()

    @property
    def cost(self): return max(1, int(self.percent * 0.01 * self.checks)) if self.percent else 0

    def is_mine(self, slot):
        return slot == self.slot or self.slot in (self.players.get(slot) or {}).get("group_members", ())

    def hear(self, c):
        match c["cmd"]:
            case "RoomUpdate":
                self.points = c.get("hint_points", self.points)
                self.percent = c.get("hint_cost", self.percent)
                self.each = c.get("location_check_points", self.each)
            case "ReceivedItems":
                self.items = self.items[:c["index"]] + c["items"]
            case "SetReply" if c["key"] == self.key:
                self.hints = c["value"] or []
            case "Retrieved" if self.key in c["keys"]:
                self.hints = c["keys"][self.key] or []
                if self.asking is not None and c.get("asked") == self.asking:
                    self.show()
                    still = any(h["item"] == self.asking and not h["found"] and self.is_mine(h["receiving_player"]) for h in self.hints)
                    return self.answer("new" if self.known(self.asking) - self.before else "already" if still else "nothing")
            case _:
                return
        self.show()

    def known(self, item):
        return {(h["finding_player"], h["location"]) for h in self.hints or () if h["item"] == item and self.is_mine(h["receiving_player"])}

    async def ask(self, item):
        if self.asking is not None:
            return self.tell(asked=item, answer="busy")
        self.asking = item
        if not self.send or self.hints is None or self.names is None:
            return self.answer("away")
        if self.points < self.cost:
            return self.answer("poor")
        self.before = self.known(item)
        # The server answers in order, so its reply to Get comes once the hint is dealt with. It returns "asked" as well.
        what = item if item >= 0 else self.names[self.players[self.slot]["game"]][0].get(item, item)
        try:
            await self.send({"cmd": "Say", "text": f"!hint {what}"}, {"cmd": "Get", "keys": [self.key], "asked": item})
        except Exception:  # the connection is gone, and whoever owns it will say so
            self.answer("dropped")

    def answer(self, how):
        if self.asking is not None:
            item, self.asking = self.asking, None
            self.tell(asked=item, answer=how)

    def dropped(self):
        self.answer("dropped")
        self.send, self.hints = None, None
        if self.told is not None:
            self.told = None
            self.tell(hints=None)

    def show(self):
        if self.hints is None or self.names is None or not self.send:
            return
        state = {"points": self.points, "cost": self.cost, "each": self.each, "percent": self.percent, "total": self.checks,
                 "have": {str(k): n for k, n in collections.Counter(i["item"] for i in self.items if i["location"] >= 0).items()},
                 "list": [self.line(h) for h in sorted(self.hints, key=lambda h: (h["finding_player"], h["location"]))]}
        if state != self.told:
            self.told = state
            self.tell(hints=state)

    def line(self, h):
        finder, receiver = self.players[h["finding_player"]], self.players[h["receiving_player"]]
        name = lambda who, which, i, plain: self.names.get(who["game"], ({}, {}))[which].get(i, f"{plain} {i}")
        f = h["item_flags"]
        return {"id": h["item"], "item": name(receiver, 0, h["item"], "Item"), "place": name(finder, 1, h["location"], "Place"),
                "from": finder["name"], "to": receiver["name"], "mine": self.is_mine(h["receiving_player"]), "found": h["found"],
                "kind": "trap" if f & 4 else "key" if f & 1 else "useful" if f & 2 else ""}
