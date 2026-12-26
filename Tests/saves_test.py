"""saves.py on temporary folders. It never looks at the real ones."""
import os, sys, tempfile, unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parents[1] / "scripts"))
import saves


class Saves(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.dir = Path(tmp.name)
        self.normal = self.dir / "my gäme"
        (self.normal / "deep").mkdir(parents=True)
        (self.normal / "a.sav").write_text("one")
        (self.normal / "deep/b.sav").write_text("two")
        self.launcher = self.dir / "launcher"
        self.launcher.write_text("start")
        self.places = [self.normal, self.launcher, self.dir / "not there"]

    def test_clean_when_nothing_changed(self):
        before = saves.snapshot(self.places)
        os.utime(self.normal / "a.sav", (1, 1))  # only looked at, not changed
        self.assertEqual(saves.compare(before, saves.snapshot(self.places)), [])

    def test_names_every_difference(self):
        before = saves.snapshot(self.places)
        (self.normal / "a.sav").write_text("ONE")
        (self.normal / "deep/b.sav").unlink()
        (self.normal / "new.sav").write_text("three")
        (self.dir / "not there").mkdir()
        self.launcher.write_text("other")
        self.assertEqual(saves.compare(before, saves.snapshot(self.places)), sorted([
            f"changed: {self.normal}/a.sav", f"removed: {self.normal}/deep/b.sav", f"added: {self.normal}/new.sav",
            f"added: {self.dir}/not there/", f"changed: {self.launcher}"]))

    def test_backup_is_a_full_copy(self):
        made = saves.backup("x", self.places, self.dir / "backups")
        self.assertEqual((made / "1 my gäme/deep/b.sav").read_text(), "two")
        self.assertEqual((made / "2 launcher").read_text(), "start")
        (self.normal / "a.sav").write_text("later")
        self.assertEqual((made / "1 my gäme/a.sav").read_text(), "one")

    def test_backup_never_overwrites_an_earlier_one(self):
        made = [saves.backup("x", self.places, self.dir / "backups") for _ in range(3)]
        self.assertEqual(len(set(made)), 3)

    def test_every_game_has_places(self):
        self.assertEqual(set(saves.places()), {"balatro", "shapez", "terraria", "stardew"})


if __name__ == "__main__":
    unittest.main()
