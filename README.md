# HITMAN solo archipelago

A Mac app that creates, continues and runs solo HITMAN Archipelago games.
Design: `../docs/2026-12-24-solo-app-design.md`.

- `Sources/SoloCore`: games, settings, start/stop order, and the programs it runs
- `Sources/SoloApp`: the screens
- `helper/solo_helper.py`: reads settings from the installed HITMAN mod, creates games, reads progress

Commands:

    helper/run_tests.py          (run with ~/Archipelago/venv/bin/python)
    scripts/swift-tests.sh
    tests/integration.py         (run with ~/Archipelago/venv/bin/python)
    scripts/demo-pictures.sh     pictures of every screen, using sample data
    scripts/build.sh             builds the app into build/

Three rules that protect progress:

1. The client must connect before HITMAN opens. Peacock keeps finished checks in one
   profile for all games and swaps them only when HITMAN logs in.
2. Never start the server on a save that can't be read: it would replace it with an empty
   game. `GameStore.prepare` checks this and keeps `Progress backup.apsave` in the game's folder.
3. Never request Peacock's `/_wf/archipelago/checks`. Reading it empties it.
