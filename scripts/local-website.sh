#!/bin/zsh
# Runs Archipelago's own website code on this computer, for trying shared games without archipelago.gg.
# Usage: scripts/local-website.sh [port]. Everything stays in .build/website; ~/Archipelago is only read.
cd "${0:h}/.."; set -e
port=${1:-8765}; site=$PWD/.build/website; source=${ARCHIPELAGO_DIR:-$HOME/Archipelago}
mkdir -p "$site"
if [[ ! -x $site/venv/bin/python ]]; then
  "$source/venv/bin/python" -m venv "$site/venv"
  "$site/venv/bin/pip" install -q -r "$source/WebHostLib/requirements.txt" -r "$source/requirements.txt" "setuptools<81"
fi
# Add-on games are left out on purpose: archipelago.gg doesn't have them either.
rsync -a --delete --exclude /venv --exclude /custom_worlds --exclude /output --exclude /logs --exclude /Players --exclude '/*.yaml' \
  --exclude '/*.db3' --exclude '*.apsave' --exclude __pycache__ --exclude .git --exclude /run_here.py --exclude /WebHostLib/static/generated "$source/" "$site/source/"
mkdir -p "$site/source/custom_worlds"
cat > "$site/source/run_here.py" <<'PY'
import logging, multiprocessing, os, sys
import ModuleUpdate
ModuleUpdate.update = lambda *a, **k: None  # installs nothing

if __name__ == "__main__":
    multiprocessing.freeze_support()
    multiprocessing.set_start_method("spawn", force=True)
    logging.basicConfig(level=logging.INFO)
    from WebHostLib import app
    port, timeout = int(sys.argv[1]), int(sys.argv[2])
    del sys.argv[1:]
    # An address of its own keeps the site from asking the internet for this computer's.
    app.config.update(PORT=port, HOST_ADDRESS="localhost", SECRET_KEY=os.urandom(16), SELFGEN=False, HOSTERS=1,
                      PONY={"provider": "sqlite", "filename": os.path.abspath("ap.db3"), "create_db": True})
    from WebHost import get_app
    ready = get_app()
    from WebHostLib import models
    if timeout:  # how long rooms stay awake, in seconds
        models.Room.timeout.default = timeout
    from WebHostLib.autolauncher import autohost
    autohost(ready.config)
    from waitress import serve
    serve(ready, host="127.0.0.1", port=port, threads=10)
PY
cd "$site/source"
exec "$site/venv/bin/python" -W ignore run_here.py "$port" "${ROOM_TIMEOUT:-0}"
