# Archipelago

A Mac app that creates, continues and runs solo Archipelago games of HITMAN, Balatro,
Stardew Valley, Terraria and shapez. Design: `../docs/2026-12-25-archipelago-app-design.md`.

- `Sources/SoloCore`: games, settings, start/stop order, and the programs it runs
- `Sources/SoloApp`: the screens
- `Sources/SoloCore/Setups`: how each game is found, prepared and opened with its own saves
- `Sources/SoloCore/Layouts`: the settings sections of each game
- `helper/solo_helper.py`: reads settings from Archipelago, creates games, reads progress; `helper/games` has each game's rules

Commands:

    scripts/all-tests.sh         every test suite
    scripts/saves.py             checks that trying a game leaves the normal saves alone
    scripts/demo-pictures.sh     pictures of every screen, using sample data
    scripts/build.sh             builds the app into build/

Only `~/HITMAN-Archipelago/Archipelago.app` uses the real runs. Any other copy uses `build/test-runs`.

Rules that protect progress:

1. The client must connect before HITMAN opens. Peacock keeps finished checks in one
   profile for all games and swaps them only when HITMAN logs in.
2. Never start the server on a save that can't be read: it would replace it with an empty
   game. `GameStore.prepare` checks this and keeps `Progress backup.apsave` in the game's folder.
3. Never request Peacock's `/_wf/archipelago/checks`. Reading it empties it.
4. A new game must keep its saves in the run's own `Saves` folder. Prove it with `scripts/saves.py`
   before anyone plays it.
