#!/bin/bash
# Builds windows/build/Archipelago-Solo-Windows.zip. Works on a Mac, or on Windows in Git Bash.
# Git Bash has no zip command, so there it leaves the folder, ready to copy.
set -e
cd "$(dirname "$0")"; out=build/"Archipelago Solo/App"  # unpacked into the user folder, this is where the app belongs
rm -rf build; mkdir -p "$out"
dotnet publish App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:DebugType=none -p:EnableCompressionInSingleFile=true -o "$out" --nologo -v quiet
for f in "Archipelago Solo.exe" StardewSaveFolder.dll helper/{solo_helper,relay,check_keeper,website,shared,creating,generic,hint_desk,hints}.py helper/games/hitman.py helper/guides/stardew.py; do
  [ -f "$out/$f" ] || { echo "Missing: $f"; exit 1; }
done
[ ! -e "$out/helper/fake_website.py" ] || { echo "A test file was included"; exit 1; }
cp ../hitman/peacock/solo-mission.plugin.js ../hitman/peacock/LICENSE "$out"/
rm -f "$out"/*.pdb
# Terms of what is inside, from the packages themselves.
packages=${NUGET_PACKAGES:-$HOME/.nuget/packages}; terms="$out/Licenses"; mkdir "$terms"
mv "$out/LICENSE" "$terms/solo-mission.plugin.js.txt"
cp licenses.txt "$terms/Read me.txt"
newest() { ls -d "$packages/$1"/*/ | sort -V | tail -1; }
net=$(newest microsoft.netcore.app.runtime.win-x64); skia=$(newest skiasharp.nativeassets.win32)
cp "$net/LICENSE.TXT" "$terms/dotnet.txt"; cp "$net/THIRD-PARTY-NOTICES.TXT" "$terms/dotnet third parties.txt"
cp "$skia/LICENSE.txt" "$terms/SkiaSharp and HarfBuzzSharp.txt"; cp "$skia/THIRD-PARTY-NOTICES.txt" "$terms/SkiaSharp and HarfBuzzSharp third parties.txt"
cp "$(newest avalonia.angle.windows.natives)/LICENSE" "$terms/ANGLE.txt"
command -v zip >/dev/null || { echo "Built windows/$out"; exit; }
(cd build && zip -qr Archipelago-Solo-Windows.zip "Archipelago Solo" && shasum -a 256 Archipelago-Solo-Windows.zip)
