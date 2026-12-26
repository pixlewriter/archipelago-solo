"""Runs the helper tests in parallel, one process per slow test."""
import re, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
source = (HERE / "test_solo_helper.py").read_text()
games = source[source.index("class Games"):]
names = ["Defaults", "Describe", "Yaml", "Validate", "Process"] + \
        [f"Games.{t}" for t in re.findall(r"def (test_\w+)", games)]


names = [f"test_solo_helper.{n}" for n in names]

# Creating a game for these takes 10 to 20 seconds, so each slow test runs on its own.
generic = (HERE / "test_generic.py").read_text()
slow = ["test_defaults_create_a_game_and_progress_counts", "test_every_setting_reaches_the_game",
        "test_failed_creation_gives_a_reason_and_no_file"]
for world in re.findall(r"^class (\w+)\(Base", generic, re.M):
    names = [f"test_generic.{world}.{t}" for t in slow] + names + [f"test_generic.{world} without slow"]


def run(name):
    skip = sum((["-k", t] for t in re.findall(r"def (test_\w+)", generic) if t not in slow), []) if name.endswith(" without slow") else []
    return name, subprocess.run([sys.executable, "-W", "ignore", "-m", "unittest", name.split()[0]] + skip,
                                cwd=HERE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)


with ThreadPoolExecutor(5) as pool:
    results = list(pool.map(run, names))
total = sum(int(m[1]) for _, r in results if (m := re.search(r"^Ran (\d+) test", r.stdout, re.M)))
failed = [(n, r) for n, r in results if r.returncode]
for n, r in failed:
    print(f"--- {n}\n{r.stdout[-3000:]}")
print(f"{'FAILED' if failed else 'OK'} ({total} tests, {len(failed)} groups failed)")
sys.exit(bool(failed))
