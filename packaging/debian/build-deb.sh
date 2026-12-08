#!/bin/sh
# Builds dist/wavetexturetool_<version>_all.deb on Debian/Ubuntu.
#   sudo apt install mono-devel     (to compile)
#   ./packaging/debian/build-deb.sh
#   sudo apt install ./dist/wavetexturetool_*_all.deb
set -e
cd "$(dirname "$0")/../.."
VERSION="${VERSION:-1.1.1}"
ROOT="$(mktemp -d)"
trap 'rm -rf "$ROOT"' EXIT

sh linux/build.sh build
PREFIX=/usr DESTDIR="$ROOT" sh linux/build.sh install >/dev/null

mkdir -p "$ROOT/DEBIAN" dist
SIZE="$(du -sk "$ROOT/usr" | cut -f1)"
cat > "$ROOT/DEBIAN/control" <<EOF
Package: wavetexturetool
Version: $VERSION
Section: games
Priority: optional
Architecture: all
Installed-Size: $SIZE
Depends: mono-runtime, libmono-system-windows-forms4.0-cil, libmono-system-drawing4.0-cil, libmono-system-io-compression4.0-cil, libmono-system-io-compression-filesystem4.0-cil, libmono-system-web-extensions4.0-cil, libmono-system-core4.0-cil, libgdiplus, fonts-dejavu-core
Recommends: zenity | kdialog, xdg-utils
Maintainer: fadedkairo <https://github.com/fadedkairo-17>
Homepage: https://github.com/fadedkairo-17/WaveTextureTool
Description: Fix, combine and polish Minecraft texture packs
 WaveTextureTool fixes texture packs that won't load (extra folder inside
 the zip, broken pack.mcmeta, bad file names), repairs eating/item and
 texture glitches, combines packs, changes the pack version and more,
 with an animated day/night beach interface.
EOF
dpkg-deb --root-owner-group --build "$ROOT" "dist/wavetexturetool_${VERSION}_all.deb"
echo "Built dist/wavetexturetool_${VERSION}_all.deb"
