#!/bin/zsh
# Saves a picture of every screen to build/pics, using sample data. Starts nothing real.
cd "${0:h}/.."; mkdir -p build/pics
swift build 2>&1 | sed $'s/\x1b\\[[0-9;]*m//g' | grep -E '^/.*(error|warning): ' | sort -u | cut -c1-260 | head -20
SOLO_DEMO=1 SOLO_HELPER="$PWD/helper/solo_helper.py" SOLO_PICTURES="$PWD/build/pics" "$(swift build --show-bin-path)/SoloApp" >build/demo.log 2>&1 &
app=$!
for i in {1..40}; do kill -0 $app 2>/dev/null || break; sleep 1; done
kill $app 2>/dev/null; tail -3 build/demo.log; ls build/pics
