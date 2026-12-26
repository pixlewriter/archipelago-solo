import os, unittest
from pathlib import Path
import item_list

JS = '''
var contractMap = {
  "Paris": { contractId: "00000000-0000-0000-0000-000000000200", contractCreationId: "x", locationParent: "P" },
  "Isle of Sgail": { contractId: "1d241b00-f585-4e3d-bc61-b62a373801d3", contractCreationId: "x", locationParent: "S" }
};
var itemPickupMap = {
  "a": { apId: 1, name: "Crowbar", otherIds: [], locations: ["Paris", "Isle of Sgail"], locationsNonMaster: [], locationSpecificApIds: {} },
  "b": { apId: 2, name: "Brick", otherIds: [], locations: ["Isle of Sgail"], locationsNonMaster: ["Paris"], locationSpecificApIds: {} }
};
'''


class ItemListTests(unittest.TestCase):
    def setUp(self):
        self.book = item_list.Book(JS)

    def test_finds_mission_from_the_seeded_contract_id(self):
        self.assertEqual(self.book.mission("82659506-0000-0000-0000-b62a373801d3"), "Isle of Sgail")
        self.assertIsNone(self.book.mission("82659506-0000-0000-0000-123456789abc"))
        self.assertIsNone(self.book.mission(None))

    def test_lists_only_missing_items_on_this_mission_sorted(self):
        missing = {"Itempickup - Crowbar", "Itempickup - Brick", "Disguise - Paris - Chef"}
        self.assertEqual(self.book.left("Isle of Sgail", missing, "normal"), ["Brick", "Crowbar"])
        self.assertEqual(self.book.left("Isle of Sgail", missing - {"Itempickup - Brick"}, "normal"), ["Crowbar"])

    def test_master_leaves_out_items_that_are_not_there(self):
        missing = {"Itempickup - Crowbar", "Itempickup - Brick"}
        self.assertEqual(self.book.left("Paris", missing, "normal"), ["Brick", "Crowbar"])
        self.assertEqual(self.book.left("Paris", missing, "hard"), ["Crowbar"])

    def test_checks_split_by_mission(self):
        missing = {"Itempickup - Paris - Crowbar"}
        self.assertEqual(self.book.left("Paris", missing, "normal"), ["Crowbar"])
        self.assertEqual(self.book.left("Isle of Sgail", missing, "normal"), [])

    def test_real_mod_file(self):
        path = Path.home() / "Peacock-AP/plugins/archipelago.plugin.js"
        book = item_list.Book(path.read_text())
        self.assertEqual(len(book.missions), 22)
        names = {i["name"] for i in book.items}
        self.assertEqual(len(book.items), path.read_text().count("locationsNonMaster: "))
        self.assertIn(chr(34) + "Rude Ruby" + chr(34), names)
        self.assertEqual({m for i in book.items for m in i["locations"] + i["locationsNonMaster"]} - set(book.missions.values()), {""})  # one unused entry in the mod

    def test_watcher_updates_the_list(self):
        import argparse, watch_items
        shown = []
        w = watch_items.Watcher(argparse.Namespace(no_popup=True, connect="x"), self.book)
        w.show_list = lambda title, items: shown.append((title, items))
        w.handle({"cmd": "DataPackage", "data": {"games": {"H": {"item_name_to_id": {}, "location_name_to_id": {
            "Itempickup - Crowbar": 11, "Itempickup - Brick": 12}}}}})
        w.handle({"cmd": "Connected", "slot": 1, "slot_info": {"1": {"game": "H"}}, "players": [{"slot": 1, "alias": "A"}],
                  "missing_locations": [11, 12], "checked_locations": [], "slot_data": {"difficulty": "normal"}})
        self.assertEqual(shown, [])  # nothing until a mission starts
        w.set_contract("x-b62a373801d3")
        w.set_contract("x-b62a373801d3")
        w.handle({"cmd": "RoomUpdate", "checked_locations": [12]})
        w.handle({"cmd": "RoomUpdate", "hint_points": 3})
        w.set_contract(None)
        self.assertEqual(shown, [("Isle of Sgail", ["Brick", "Crowbar"]), ("Isle of Sgail", ["Crowbar"]), ("", [])])


if __name__ == "__main__":
    unittest.main()
