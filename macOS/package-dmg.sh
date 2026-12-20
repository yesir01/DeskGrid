#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
version=$(plutil -extract CFBundleShortVersionString raw DeskGrid.app/Contents/Info.plist)
image="DeskGrid-macOS-$version-arm64.dmg"
codesign --verify --strict DeskGrid.app
mkdir -p .build
work=$(mktemp -d "$PWD/.build/dmg.XXXXXX")
stage="$work/stage"
mkdir "$stage"
ditto DeskGrid.app "$stage/DeskGrid.app"
ln -s /Applications "$stage/Applications"
cp DeskGrid.app/Contents/Resources/DeskGrid.icns "$stage/.VolumeIcon.icns"
SetFile -a C "$stage"
python3 -m venv .build/dmg-env
.build/dmg-env/bin/python -m pip install --disable-pip-version-check ds-store==1.3.1 mac-alias==2.2.2
.build/dmg-env/bin/python dmg-layout.py "$stage"
hdiutil create -volname "DeskGrid $version" -fs HFS+ -format UDZO -srcfolder "$stage" "$work/$image"
hdiutil verify "$work/$image"
mount="$work/mount"
mkdir "$mount"
hdiutil attach -readonly -nobrowse -mountpoint "$mount" "$work/$image"
trap 'hdiutil detach "$mount"' EXIT
test "$(readlink "$mount/Applications")" = /Applications
test -s "$mount/.DS_Store"
test ! -e "$mount/首次打开说明.txt"
test "$(ls -1 "$mount" | wc -l | tr -d ' ')" = 2
cmp "$mount/.VolumeIcon.icns" "$mount/DeskGrid.app/Contents/Resources/DeskGrid.icns"
test "$(plutil -extract CFBundleIconFile raw "$mount/DeskGrid.app/Contents/Info.plist")" = DeskGrid.icns
codesign --verify --strict "$mount/DeskGrid.app"
test "$(plutil -extract CFBundleShortVersionString raw "$mount/DeskGrid.app/Contents/Info.plist")" = "$version"
hdiutil detach "$mount"
trap - EXIT
mv "$work/$image" "$image"
shasum -a 256 "$image" > SHA256SUMS.txt
