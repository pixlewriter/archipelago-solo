"""Works out which item pickups are left on a mission, from the HITMAN mod's own Peacock plugin."""
import ast, json, re, urllib.request

MISSION_URL = "http://127.0.0.1/_wf/solo/mission"


class Book:
    def __init__(self, plugin):
        # Every game gives missions new IDs, but the last part stays the same.
        self.missions = {tail: name for name, tail in
                         re.findall(r'^\s*"?([^":\n]+)"?: \{ contractId: "[^"]*-([^"-]+)"', plugin, re.M)}
        self.items = [
            {"name": ast.literal_eval(name), "locations": json.loads(here), "locationsNonMaster": json.loads(extra)}
            for name, here, extra in re.findall(
                r'''\{ apId: \d+, name: ("(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'), otherIds: \[.*?\], '''
                r'locations: (\[.*?\]), locationsNonMaster: (\[.*?\])', plugin)]

    def mission(self, contract):
        return self.missions.get((contract or "").rsplit("-", 1)[-1])

    def left(self, mission, missing, difficulty):
        names = set()
        for i in self.items:
            if mission in i["locations"] or (difficulty != "hard" and mission in i["locationsNonMaster"]):
                if {f"Itempickup - {i['name']}", f"Itempickup - {mission} - {i['name']}"} & missing:
                    names.add(i["name"])
        return sorted(names, key=str.casefold)


def current_contract(url=MISSION_URL):
    """The mission being played, or None in menus or when Peacock can't say."""
    try:
        with urllib.request.urlopen(url, timeout=2) as r:
            return json.load(r).get("contractId")
    except (OSError, ValueError, AttributeError):
        return None
