#!/bin/sh
# Builds Axelay-Native-x86_64.AppImage from a self-contained linux-x64 publish folder.
#   tools/release/linux/make-appimage.sh <publish folder> <output folder>
# Run from the repository root on Linux (or WSL). Needs curl (or wget); downloads appimagetool 1.9.1 once into the output folder.
# No game data goes in: the player's ROM builds it on first run. libpulse is not bundled: OpenAL uses the host's sound server.
set -eu
PUB="$1"
OUT="$2"
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(cd "$HERE/../../.." && pwd)"
TOOL_URL=https://github.com/AppImage/appimagetool/releases/download/1.9.1/appimagetool-x86_64.AppImage

[ -x "$PUB/Axelay.Game" ] || { echo "no Axelay.Game in $PUB (publish with -r linux-x64 --self-contained)"; exit 1; }
[ -f "$PUB/Stage.mgfxo" ] || { echo "compiled shaders missing from $PUB"; exit 1; }
[ -f "$PUB/libSDL2-2.0.so.0" ] || { echo "libSDL2-2.0.so.0 missing from $PUB"; exit 1; }

mkdir -p "$OUT"
OUT="$(cd "$OUT" && pwd)"
APPDIR="$OUT/AppDir"
rm -rf "$APPDIR"
mkdir -p "$APPDIR/usr/lib/axelay/tools/boot-rom" "$APPDIR/usr/share/applications" "$APPDIR/usr/share/icons/hicolor/scalable/apps"
cp -a "$PUB/." "$APPDIR/usr/lib/axelay/"
chmod +x "$APPDIR/usr/lib/axelay/Axelay.Game"
cp "$ROOT/tools/boot-rom/spc-boot.bin" "$APPDIR/usr/lib/axelay/tools/boot-rom/"
cp "$ROOT/LICENSE" "$ROOT/THIRD-PARTY-NOTICES.md" "$HERE/PLAY.txt" "$APPDIR/usr/lib/axelay/"
cp "$HERE/AppRun" "$APPDIR/AppRun"
chmod +x "$APPDIR/AppRun"
cp "$HERE/axelay-native.desktop" "$APPDIR/"
cp "$HERE/axelay-native.desktop" "$APPDIR/usr/share/applications/"
cp "$HERE/axelay-native.svg" "$APPDIR/"
cp "$HERE/axelay-native.svg" "$APPDIR/usr/share/icons/hicolor/scalable/apps/"
ln -sf axelay-native.svg "$APPDIR/.DirIcon"

TOOL="$OUT/appimagetool-x86_64.AppImage"
if [ ! -x "$TOOL" ]; then
    if command -v curl >/dev/null; then curl -fsSL -o "$TOOL" "$TOOL_URL"; else wget -q -O "$TOOL" "$TOOL_URL"; fi
    chmod +x "$TOOL"
fi
# Extract-and-run: works without FUSE (CI runners, WSL).
APPIMAGE_EXTRACT_AND_RUN=1 ARCH=x86_64 "$TOOL" --no-appstream "$APPDIR" "$OUT/Axelay-Native-x86_64.AppImage"
echo "made $OUT/Axelay-Native-x86_64.AppImage"
