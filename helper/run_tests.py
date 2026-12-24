"""Runs the helper tests in parallel, one process per slow test."""
import re, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
source = (HERE / "test_solo_helper.py").read_text()
games = source[source.index("class Games"):]
names = ["Defaults", "Describe", "Yaml", "Validate", "Process"] + \
        [f"Games.{t}" for t in re.findall(r"def (test_\w+)", games)]


def run(name):
    return name, subprocess.run([sys.executable, "-W", "ignore", "-m", "unittest", f"test_solo_helper.{name}"],
                                cwd=HERE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)


with ThreadPoolExecutor(5) as pool:
    results = list(pool.map(run, names))
total = sum(int(m[1]) for _, r in results if (m := re.search(r"^Ran (\d+) test", r.stdout, re.M)))
failed = [(n, r) for n, r in results if r.returncode]
for n, r in failed:
    print(f"--- {n}\n{r.stdout[-3000:]}")
print(f"{'FAILED' if failed else 'OK'} ({total} tests, {len(failed)} groups failed)")
sys.exit(bool(failed))
