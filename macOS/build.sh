#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
swift run Checks
swift build -c release --product DeskGrid
app="DeskGrid.app/Contents"
mkdir -p "$app/MacOS" "$app/Resources"
cp .build/release/DeskGrid "$app/MacOS/DeskGrid.new"
mv -f "$app/MacOS/DeskGrid.new" "$app/MacOS/DeskGrid"
cp Sources/DeskGridCore/fixtures.json "$app/Resources/"
icons=".build/DeskGrid.iconset"
mkdir -p "$icons"
ico="../src/DeskGrid.ico"
if [[ ! -f "$ico" ]]; then ico="../DeskGrid-public/src/DeskGrid.ico"; fi
swift make-icon.swift "$icons" "$ico"
iconutil -c icns "$icons" -o "$app/Resources/DeskGrid.icns"
cat > "$app/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>DeskGrid</string>
<key>CFBundleIconFile</key><string>DeskGrid.icns</string>
<key>CFBundleName</key><string>DeskGrid</string>
<key>CFBundleDisplayName</key><string>桌格</string>
<key>CFBundleIdentifier</key><string>local.deskgrid.prototype</string>
<key>CFBundleVersion</key><string>18</string>
<key>CFBundleShortVersionString</key><string>1.8.0</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>LSUIElement</key><true/>
<key>LSMinimumSystemVersion</key><string>14.0</string>
</dict></plist>
PLIST
codesign --force --sign - DeskGrid.app
codesign --verify --strict DeskGrid.app
