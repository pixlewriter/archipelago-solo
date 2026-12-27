import asyncio, json, unittest

from hint_desk import HintDesk

ME, SAM = 1, 2
PLAYERS = {1: {"name": "Robin", "game": "Meadow", "type": 1, "group_members": []}, 2: {"name": "Sam", "game": "Quarry", "type": 1, "group_members": []}}
NAMES = {"Meadow": ({5: "Lock <\"pick\">", 6: "Crowbar", -3: "Odd one"}, {11: "Barn", 12: "Well"}), "Quarry": ({7: "Hammer"}, {21: "Pit"})}
KEY = "_read_hints_0_1"


def hint(item, place, finder=ME, receiver=ME, found=False, flags=1):
    return {"receiving_player": receiver, "finding_player": finder, "location": place, "item": item, "found": found,
            "entrance": "", "item_flags": flags, "status": 0, "class": "Hint"}


class Desk(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        self.told, self.sent = [], []
        self.desk = HintDesk(lambda **k: self.told.append(json.loads(json.dumps(k))))

    async def send(self, *commands): self.sent += commands

    async def sign_in(self, points=64, checks=207, cost=10, hints=(), named=True):
        await self.desk.signed_in(self.send, {"hint_cost": cost, "location_check_points": 1},
                                  {"team": 0, "slot": ME, "hint_points": points, "checked_locations": [], "missing_locations": list(range(checks))})
        self.desk.hear({"cmd": "Retrieved", "keys": {KEY: list(hints)}})
        if named:
            self.desk.named(NAMES, PLAYERS)

    def state(self): return [t["hints"] for t in self.told if "hints" in t][-1]
    def answers(self): return [t for t in self.told if "asked" in t]
    def said(self): return [c["text"] for c in self.sent if c["cmd"] == "Say"]

    async def test_signing_in_follows_the_hints(self):
        await self.sign_in()
        self.assertIn({"cmd": "SetNotify", "keys": [KEY]}, self.sent)
        self.assertIn({"cmd": "Get", "keys": [KEY]}, self.sent)
        self.assertEqual(self.state(), {"points": 64, "cost": 20, "each": 1, "percent": 10, "total": 207, "have": {}, "list": []})

    async def test_price(self):
        for checks, percent, price in ((207, 10, 20), (370, 10, 37), (5, 10, 1), (207, 0, 0), (100, 25, 25)):
            await self.sign_in(checks=checks, cost=percent)
            self.assertEqual(self.state()["cost"], price)

    async def test_the_price_can_change(self):
        await self.sign_in()
        self.desk.hear({"cmd": "RoomUpdate", "hint_cost": 5, "hint_points": 70})
        self.assertEqual([self.state()[k] for k in ("cost", "points", "percent")], [10, 70, 5])

    async def test_nothing_is_told_before_the_names_are_known(self):
        await self.sign_in(named=False)
        self.assertEqual(self.told, [])

    async def test_a_new_hint_is_reported(self):
        await self.sign_in()
        await self.desk.ask(5)
        self.assertEqual(self.said(), ["!hint 5"])
        self.desk.hear({"cmd": "Retrieved", "keys": {KEY: [hint(5, 21, SAM)]}, "asked": 5})
        self.desk.hear({"cmd": "RoomUpdate", "hint_points": 44})
        self.assertEqual(self.answers(), [{"asked": 5, "answer": "new"}])
        self.assertEqual(self.state()["points"], 44)
        self.assertEqual(self.state()["list"], [{"id": 5, "item": "Lock <\"pick\">", "place": "Pit", "from": "Sam", "to": "Robin",
                                                 "mine": True, "found": False, "kind": "key"}])
        self.assertLess(next(i for i, t in enumerate(self.told) if t.get("hints") and t["hints"]["list"]), self.told.index(self.answers()[0]))

    async def test_an_update_before_the_answer_still_counts_as_new(self):
        await self.sign_in()
        await self.desk.ask(5)
        self.desk.hear({"cmd": "SetReply", "key": KEY, "value": [hint(5, 11)]})
        self.assertEqual(self.answers(), [])
        self.desk.hear({"cmd": "Retrieved", "keys": {KEY: [hint(5, 11)]}, "asked": 5})
        self.assertEqual(self.answers(), [{"asked": 5, "answer": "new"}])

    async def test_nothing_left_to_find(self):
        await self.sign_in(hints=[{**hint(5, 11), "found": True}])
        await self.desk.ask(5)
        self.desk.hear({"cmd": "Retrieved", "keys": {KEY: [{**hint(5, 11), "found": True}, hint(6, 12)]}, "asked": 5})
        self.assertEqual(self.answers(), [{"asked": 5, "answer": "nothing"}])

    async def test_no_more_copies_than_the_hint_already_given(self):
        await self.sign_in(hints=[hint(5, 11)])
        await self.desk.ask(5)
        self.desk.hear({"cmd": "Retrieved", "keys": {KEY: [hint(5, 11)]}, "asked": 5})
        self.assertEqual(self.answers(), [{"asked": 5, "answer": "already"}])

    async def test_a_second_request_while_one_waits_is_answered(self):
        await self.sign_in()
        await self.desk.ask(5)
        await self.desk.ask(6)
        self.assertEqual((self.said(), self.answers()), (["!hint 5"], [{"asked": 6, "answer": "busy"}]))
        self.desk.hear({"cmd": "Retrieved", "keys": {KEY: [hint(5, 11)]}, "asked": 5})
        self.assertEqual(self.answers()[1:], [{"asked": 5, "answer": "new"}])

    async def test_too_few_points_sends_nothing(self):
        await self.sign_in(points=19)
        await self.desk.ask(5)
        self.assertEqual((self.said(), self.answers()), ([], [{"asked": 5, "answer": "poor"}]))

    async def test_away_sends_nothing(self):
        await self.desk.ask(5)
        self.assertEqual((self.said(), self.answers()), ([], [{"asked": 5, "answer": "away"}]))

    async def test_a_drop_is_told_and_the_request_is_not_repeated(self):
        await self.sign_in()
        await self.desk.ask(5)
        self.desk.dropped()
        self.assertEqual(self.answers(), [{"asked": 5, "answer": "dropped"}])
        self.assertIsNone(self.state())
        await self.sign_in(hints=[hint(5, 11)])
        self.assertEqual((self.said(), len(self.answers()), len(self.state()["list"])), (["!hint 5"], 1, 1))

    async def test_a_failed_send_is_told_as_a_drop(self):
        await self.sign_in()

        async def broken(*_): raise OSError
        self.desk.send = broken
        await self.desk.ask(5)
        self.assertEqual(self.answers(), [{"asked": 5, "answer": "dropped"}])

    async def test_a_negative_id_is_asked_by_name(self):
        await self.sign_in()
        await self.desk.ask(-3)
        self.assertEqual(self.said(), ["!hint Odd one"])

    async def test_the_same_state_is_told_once(self):
        await self.sign_in()
        before = len(self.told)
        self.desk.hear({"cmd": "SetReply", "key": KEY, "value": []})
        self.desk.hear({"cmd": "SetReply", "key": "something else", "value": 3})
        self.desk.hear({"cmd": "Retrieved", "keys": {"_read_client_status_0_1": 30}})
        self.assertEqual(len(self.told), before)

    async def test_a_friends_item_in_my_game(self):
        await self.sign_in(hints=[hint(7, 12, ME, SAM, flags=2)])
        self.assertEqual(self.state()["list"], [{"id": 7, "item": "Hammer", "place": "Well", "from": "Robin", "to": "Sam",
                                                 "mine": False, "found": False, "kind": "useful"}])

    async def test_an_item_shared_by_a_group_is_mine(self):
        await self.sign_in(named=False, hints=[hint(6, 21, SAM, 3)])
        self.desk.named(NAMES, PLAYERS | {3: {"name": "Everyone", "game": "Meadow", "type": 2, "group_members": [1, 2]}})
        self.assertTrue(self.state()["list"][0]["mine"])

    async def test_received_copies_are_counted(self):
        await self.sign_in()
        got = lambda *of: [{"item": i, "location": l, "player": 1, "flags": 0} for i, l in of]
        self.desk.hear({"cmd": "ReceivedItems", "index": 0, "items": got((5, -2), (6, 11))})
        self.desk.hear({"cmd": "ReceivedItems", "index": 2, "items": got((6, 12))})
        self.assertEqual(self.state()["have"], {"6": 2})
        self.desk.hear({"cmd": "ReceivedItems", "index": 0, "items": got((6, 11))})
        self.assertEqual(self.state()["have"], {"6": 1})
