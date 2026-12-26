#!/bin/zsh
# Builds "build/Archipelago.app". Usage: scripts/build.sh [icon.icns]
set -e
cd "${0:h}/.."
icon="${1:-scripts/AppIcon.icns}"
app="build/Archipelago.app"
swift build -c release >build/release.log 2>&1 || { grep error: build/release.log; exit 1; }
new="build/.new.app"; mkdir -p "$new/Contents/MacOS" "$new/Contents/Resources"
cp "$(swift build -c release --show-bin-path)/SoloApp" "$new/Contents/MacOS/Archipelago"
cp scripts/patcher-wrapper.sh "$new/Contents/Resources/"
mkdir -p "$new/Contents/Resources/games"
cp helper/solo_helper.py helper/generic.py "$new/Contents/Resources/"
cp helper/games/*.py "$new/Contents/Resources/games/"
cp "$icon" "$new/Contents/Resources/AppIcon.icns"
chmod +x "$new/Contents/Resources/patcher-wrapper.sh"
cat > "$new/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Archipelago</string>
<key>CFBundleIdentifier</key><string>local.archipelago-solo</string>
<key>CFBundleExecutable</key><string>Archipelago</string>
<key>CFBundleIconFile</key><string>AppIcon</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>1.0</string>
<key>CFBundleVersion</key><string>1</string>
<key>LSMinimumSystemVersion</key><string>15.0</string>
<key>NSHighResolutionCapable</key><true/>
<key>NSAppTransportSecurity</key><dict><key>NSAllowsLocalNetworking</key><true/></dict>
</dict></plist>
PLIST
codesign --force --sign - "$new"
codesign --verify --strict "$new"
if [ -d "$app" ]; then mv "$app" "build/.old-$(date +%s).app"; fi
mv "$new" "$app"
echo "Built $PWD/$app"
