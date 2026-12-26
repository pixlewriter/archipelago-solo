#!/bin/bash
# Builds windows/build/Archipelago-Solo-Windows.zip. Works on a Mac, or on Windows in Git Bash.
# Git Bash has no zip command, so there it leaves the folder, ready to copy.
set -e
cd "$(dirname "$0")"; out=build/"Archipelago Solo/App"  # unpacked into the user folder, this is where the app belongs
rm -rf build; mkdir -p "$out"
dotnet publish App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:DebugType=none -p:EnableCompressionInSingleFile=true -o "$out" --nologo -v quiet
for f in "Archipelago Solo.exe" StardewSaveFolder.dll helper/solo_helper.py helper/games/hitman.py; do
  [ -f "$out/$f" ] || { echo "Missing: $f"; exit 1; }
done
cp ../hitman/peacock/solo-mission.plugin.js ../hitman/peacock/LICENSE "$out"/
rm -f "$out"/*.pdb
mv "$out/LICENSE" "$out/solo-mission LICENSE.txt"
command -v zip >/dev/null || { echo "Built windows/$out"; exit; }
(cd build && zip -qr Archipelago-Solo-Windows.zip "Archipelago Solo" && shasum -a 256 Archipelago-Solo-Windows.zip)
