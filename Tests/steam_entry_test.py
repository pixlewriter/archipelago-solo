"""steam-entry.py on made-up files and a copy of the real one. It never writes to Steam's own file."""
import subprocess, sys, tempfile, unittest
from pathlib import Path

SCRIPT = Path(__file__).parents[1] / "scripts/steam-entry.py"
REAL = sorted(Path.home().glob("Library/Application Support/Steam/userdata/*/config/shortcuts.vdf"))


def text(key, value):
    return b"\x01" + key.encode() + b"\0" + value.encode() + b"\0"


def entry(number, name, exe):
    return (b"\0" + str(number).encode() + b"\0" + b"\x02appid\0" + b"\xa9\x08\x01\xbc" + text("AppName", name)
            + text("Exe", f'"{exe}"') + text("icon", "/old.icns") + b"\x02LastPlayTime\0\x08\x08\x01\0"
            + b"\0tags\0" + text("0", "HITMAN solo archipelago") + b"\x08" + b"\x08")


def file(*entries):
    return b"\0shortcuts\0" + b"".join(entries) + b"\x08\x08"


class SteamEntry(unittest.TestCase):
    def run_on(self, data, old="HITMAN solo archipelago"):
        with tempfile.TemporaryDirectory() as d:
            f = Path(d) / "short cuts.vdf"
            f.write_bytes(data)
            r = subprocess.run([sys.executable, SCRIPT, f, "--from", old, "--name", "Archipelago", "--exe", "/a b/Archipelago.app",
                                "--icon", "/a b/i.icns"], capture_output=True, text=True)
            return r, f.read_bytes()

    def test_only_three_values_of_one_entry_change(self):
        before, after = entry(0, "Other", "/o"), entry(2, "Last", "/l")
        r, out = self.run_on(file(before, entry(1, "HITMAN solo archipelago", "/old.app"), after))
        self.assertEqual(r.returncode, 0, r.stderr)
        self.assertEqual(out, file(before, entry(1, "Archipelago", "/a b/Archipelago.app").replace(b"/old.icns", b"/a b/i.icns"), after))

    def test_no_match_changes_nothing(self):
        data = file(entry(0, "Other", "/o"))
        r, out = self.run_on(data)
        self.assertNotEqual(r.returncode, 0)
        self.assertIn("isn't in Steam", r.stderr)
        self.assertEqual(out, data)

    def test_damaged_or_doubled_changes_nothing(self):
        one = entry(0, "HITMAN solo archipelago", "/old")
        for data in (file(one)[:-9], file(one, one), b""):
            r, out = self.run_on(data)
            self.assertNotEqual(r.returncode, 0)
            self.assertEqual(out, data)

    @unittest.skipUnless(REAL, "Steam has no shortcuts here")
    def test_the_real_file(self):
        for f in REAL:
            data = f.read_bytes()
            name = next((n for n in ("HITMAN solo archipelago", "Archipelago") if text("AppName", n) in data), None)
            if name is None:
                continue
            r, out = self.run_on(data, old=name)
            self.assertEqual(r.returncode, 0, r.stderr)
            self.assertIn(text("AppName", "Archipelago") + text("Exe", '"/a b/Archipelago.app"'), out)
            i = data.index(b"\x02appid\0")
            self.assertEqual(out[i:i + 11], data[i:i + 11])
            self.assertEqual(out[out.index(b"\x01ShortcutPath"):], data[data.index(b"\x01ShortcutPath"):])


if __name__ == "__main__":
    unittest.main()
