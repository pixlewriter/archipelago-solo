#!/bin/zsh
# Installs build/Archipelago.app, renames the Steam entry and keeps the old app as a backup.
# Changes nothing while the old app, a game or a helper program is open.
set -e
cd "${0:h}/.."; H="$HOME/HITMAN-Archipelago"; py="$HOME/Archipelago/venv/bin/python"
old="$H/HITMAN solo archipelago.app"; new="$H/Archipelago.app"
V=("$HOME/Library/Application Support/Steam/userdata/"*/config/shortcuts.vdf(N))
now=$(date "+%Y-%m-%d %H.%M.%S")

[[ -d build/Archipelago.app ]] || { echo "Build the app first."; exit 1; }
[[ ${#V} -eq 1 ]] || { echo "Expected one Steam shortcut file, found ${#V}."; exit 1; }
open=$(pgrep -fl 'MacOS/Hitman WOA|MacOS/HITMAN solo|Contents/MacOS/Archipelago$|Balatro.app/Contents|MacOS/shapezio|tModLoader.dll|StardewModdingAPI|MacOS/Stardew|MultiServer.py|chunk0.js|PeacockPatcher|World of Assassination Client' || true)
[[ -z "$open" ]] || { echo "Close these first:"; echo "$open" | cut -c1-120; exit 1; }

b="$H/Save backups/before Archipelago $now"; mkdir -p "$b"
cp -p "$V[1]" "$b/shortcuts.vdf"
[[ -d "$H/Games" ]] && cp -Rp "$H/Games" "$b/Games"
for g in balatro shapez terraria stardew; do python3 scripts/saves.py backup $g >/dev/null; done
echo "Backed up to $b"

if pgrep -x steam_osx >/dev/null; then
  open "steam://exit"
  for i in {1..30}; do pgrep -x steam_osx >/dev/null || break; sleep 1; done
  if pgrep -x steam_osx >/dev/null; then echo "Steam didn't close, so nothing was changed."; exit 1; fi
  sleep 2
fi

[[ -d "$new" ]] && mv "$new" "$H/Old launcher backup/Archipelago $now.app"
ditto build/Archipelago.app "$new"
codesign --verify --strict "$new"
if [[ -d "$old" ]]; then
  "$py" scripts/steam-entry.py "$V[1]" --from "HITMAN solo archipelago" --name Archipelago --exe "$new" \
    --icon "$new/Contents/Resources/AppIcon.icns" && mv "$old" "$H/Old launcher backup/HITMAN solo archipelago $now.app"
fi
open -a Steam
echo "Installed $new"
