import tempfile, time, unittest
from pathlib import Path

import website
from fake_website import FakeWebsite, made_game

TWO = [("Robin", "Meadow", {1001: (1, 1, 1), 1002: (2, 2, 0), 1003: (3, 1, 0)}), ("Sam", "Quarry", {1001: (4, 1, 2), 1002: (5, 2, 0)})]


class Links(unittest.TestCase):
    def test_only_archipelago_room_links_are_accepted(self):
        self.assertEqual(website.room_id(" https://archipelago.gg/room/aB3-dE_5?x=1 "), "aB3-dE_5")
        for bad in ("http://archipelago.gg/room/a", "https://archipelago.gg.evil.com/room/a", "https://a@evil.com/room/a",
                    "https://archipelago.gg/seed/a", "https://archipelago.gg/room/", "aB3dE5", "", "https://archipelago.gg/room/a/../../x",
                    "https://archipelago.gg:x/room/a", "https://["):
            with self.subTest(bad), self.assertRaises(ValueError):
                website.room_id(bad)


class Rooms(unittest.TestCase):
    def setUp(self):
        self.folder = self.enterContext(tempfile.TemporaryDirectory())
        self.site = self.enterContext(FakeWebsite())
        self.room = self.site.add_room(made_game(self.folder, TWO))
        self.web = website.Website(self.site.url)

    def test_a_room_lists_its_players(self):
        found = self.web.room(self.room)
        self.assertEqual(found["players"], [{"name": "Robin", "game": "Meadow"}, {"name": "Sam", "game": "Quarry"}])
        self.assertEqual((found["room"], found["tracker"]), (self.room, self.site.rooms[self.room].tracker))

    def test_waking_gives_the_port_the_room_has_now(self):
        first = self.web.wake(self.room)
        self.site.sleep(self.room)
        self.site.move(self.room)
        second = self.web.wake(self.room)
        self.assertEqual(second, self.site.port(self.room))
        self.assertNotEqual(first, second)

    def test_a_room_that_failed_to_start_is_opened_again(self):
        self.site.rooms[self.room].fails = 1
        self.assertEqual(self.web.wake(self.room), self.site.port(self.room))
        self.assertEqual(self.site.rooms[self.room].wakes, 2)

    def test_a_deleted_room_is_gone(self):
        self.site.delete(self.room)
        for ask in (self.web.room, self.web.wake):
            with self.assertRaisesRegex(website.RoomGone, r"^This room no longer exists\.$"):
                ask(self.room)

    def test_odd_answers_are_unreachable(self):
        for how in ("500", "html", "hang"):
            with self.subTest(how):
                self.site.fail_next("/api/room_status", how)
                began = time.monotonic()
                with self.assertRaisesRegex(website.Unreachable, r"^archipelago\.gg can't be reached\.$"):
                    self.web.room(self.room)
                self.assertLess(time.monotonic() - began, 15)

    def test_no_website_at_all_is_unreachable(self):
        with self.assertRaises(website.Unreachable):
            website.Website("http://localhost:1").room("a")

    def test_requests_name_the_app_and_nothing_else(self):
        self.web.room(self.room)
        self.assertEqual({a[2] for a in self.site.asked}, {"ArchipelagoSolo/1.2"})


if __name__ == "__main__":
    unittest.main()
