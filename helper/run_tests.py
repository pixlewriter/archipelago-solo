"""Runs the helper tests in parallel, one process per slow test. Names given to it pick the tests that start with them."""
import os, re, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
source = (HERE / "test_solo_helper.py").read_text(encoding="utf-8")
games = source[source.index("class Games"):]
names = ["Defaults", "Describe", "Yaml", "Validate", "Process"] + \
        [f"Games.{t}" for t in re.findall(r"def (test_\w+)", games)]


names = [f"test_solo_helper.{n}" for n in names]

# The shared-game tests mostly wait for rooms, so each class or slow test runs on its own.
for file in ("test_website", "test_relay", "test_shared", "test_creating", "test_hints", "test_hint_desk", "test_hint_items", "test_guide"):
    if (HERE / f"{file}.py").exists():
        text = (HERE / f"{file}.py").read_text(encoding="utf-8")
        for part in re.split(r"^(?=class )", text, flags=re.M)[1:]:
            cls = re.match(r"class (\w+)", part)[1]
            names += [f"{file}.{cls}.{t}" for t in re.findall(r"def (test_\w+)", part)]

# Creating a game for these takes 10 to 20 seconds, so each slow test runs on its own.
generic = (HERE / "test_generic.py").read_text(encoding="utf-8")
slow = ["test_defaults_create_a_game_and_progress_counts", "test_every_setting_reaches_the_game",
        "test_failed_creation_gives_a_reason_and_no_file"]
for world in re.findall(r"^class (\w+)\(Base", generic, re.M):
    names = [f"test_generic.{world}.{t}" for t in slow] + names + [f"test_generic.{world} without slow"]

if sys.argv[1:]:
    names = [n for n in names if n.startswith(tuple(sys.argv[1:]))]
    if missing := [a for a in sys.argv[1:] if not any(n.startswith(a) for n in names)]:
        sys.exit(f"No such tests: {missing}")


def run(name):
    skip = sum((["-k", t] for t in re.findall(r"def (test_\w+)", generic) if t not in slow), []) if name.endswith(" without slow") else []
    return name, subprocess.run([sys.executable, "-W", "ignore", "-m", "unittest", name.split()[0]] + skip,
                                cwd=HERE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace")


with ThreadPoolExecutor(min(8, os.cpu_count() or 4)) as pool:
    results = list(pool.map(run, names))
total = sum(int(m[1]) for _, r in results if (m := re.search(r"^Ran (\d+) test", r.stdout, re.M)))
failed = [(n, r) for n, r in results if r.returncode]
for n, r in failed:
    print(f"--- {n}\n{r.stdout[-3000:]}")
print(f"{'FAILED' if failed else 'OK'} ({total} tests, {len(failed)} groups failed)")
sys.exit(bool(failed))
