"""The checks a game made, kept on disk until the room has them."""
import json, os, time
from pathlib import Path


class CheckKeeper:
    """`waiting` hasn't been confirmed by the room. `sent` has, and is remembered because a room that
    crashes can lose its last minute. Every change is on disk before the call returns. If the disk refuses, the
    change is still kept here, and `unsaved` stays true until a later try works."""

    def __init__(self, file):
        self.file = Path(file)
        self.waiting, self.sent, self._finished = set(), set(), False
        self.unsaved = False
        try:
            d = json.loads(self.file.read_text(encoding="utf-8"))
            self.waiting, self.sent = {int(i) for i in d["waiting"]}, {int(i) for i in d["sent"]}
            self._finished = bool(d["finished"])
        except FileNotFoundError:
            pass
        except (ValueError, KeyError, TypeError):
            self.waiting, self.sent, self._finished = set(), set(), False
            self.file.rename(self.file.with_name(f"unsent damaged {time.strftime('%Y-%m-%d %H.%M.%S')}.json"))

    def add(self, ids):
        self._change(self.waiting | (set(ids) - self.sent), self.sent)

    def confirm(self, ids):
        self._change(self.waiting - set(ids), self.sent | set(ids))

    def lost(self, ids):
        """The room no longer has these."""
        self._change(self.waiting | set(ids), self.sent - set(ids))

    def only(self, ids):
        """Forgets places this player doesn't have."""
        self._change(self.waiting & set(ids), self.sent & set(ids))

    @property
    def finished(self): return self._finished

    @finished.setter
    def finished(self, value):
        if value != self._finished:
            self._finished = value
            self.save()

    def _change(self, waiting, sent):
        if (waiting, sent) != (self.waiting, self.sent):
            self.waiting, self.sent = waiting, sent
            self.save()

    def save(self):
        try:
            self._write()
            self.unsaved = False
        except OSError:
            self.unsaved = True

    def _write(self):
        new = self.file.with_suffix(".new")
        with open(new, "w", encoding="utf-8") as f:
            json.dump({"waiting": sorted(self.waiting), "sent": sorted(self.sent), "finished": self._finished}, f)
            f.flush()
            os.fsync(f.fileno())
        replace(new, self.file)


def replace(new, file):
    """On Windows, an antivirus program can hold the old file for a moment."""
    for attempt in range(20):
        try:
            return os.replace(new, file)
        except PermissionError:
            if attempt == 19:
                raise
            time.sleep(0.1)
