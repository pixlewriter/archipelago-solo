"""Runs a stand-in website with one shared room until its input closes. Prints the site and the room's link."""
import sys, tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "helper"))
from fake_website import FakeWebsite, made_game

with tempfile.TemporaryDirectory() as folder, FakeWebsite() as site:
    from worlds import network_data_package
    places = sorted(network_data_package["games"]["Balatro"]["location_name_to_id"].values())[:5]
    players = [("Robin", "Balatro", {p: (1, 2, 0) for p in places}), ("Sam", "Meadow", {1001: (1, 2, 1)})]
    room = site.add_room(made_game(folder, players, starting={1: [min(network_data_package["games"]["Balatro"]["item_name_to_id"].values())]}))
    print(site.url, site.link(room), flush=True)
    sys.stdin.read()
