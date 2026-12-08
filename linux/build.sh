#!/bin/sh
# Build (and optionally install) WaveTextureTool on Linux with Mono.
#   ./linux/build.sh                 build into ./build
#   sudo ./linux/build.sh install    install to /usr/local (PREFIX=/usr DESTDIR=... also work)
#   sudo ./linux/build.sh uninstall
set -e
cd "$(dirname "$0")/.."
PREFIX="${PREFIX:-/usr/local}"
LIBDIR="$DESTDIR$PREFIX/lib/wavetexturetool"

build() {
    CSC="$(command -v mcs || command -v csc || true)"
    if [ -z "$CSC" ]; then
        echo "Mono's C# compiler (mcs) was not found." >&2
        echo "  Arch:   sudo pacman -S mono" >&2
        echo "  Debian: sudo apt install mono-devel" >&2
        exit 1
    fi
    mkdir -p build
    "$CSC" -target:winexe -optimize+ -win32icon:assets/WaveTextureTool.ico \
        -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.IO.Compression.dll \
        -r:System.IO.Compression.FileSystem.dll -r:System.Web.Extensions.dll -r:System.Core.dll \
        -out:build/WaveTextureTool.exe src/*.cs
    cp assets/WaveTextureTool.ico build/
    echo "Built build/WaveTextureTool.exe  (run it with: mono build/WaveTextureTool.exe)"
}

install_files() {
    [ -f build/WaveTextureTool.exe ] || build
    install -Dm644 build/WaveTextureTool.exe "$LIBDIR/WaveTextureTool.exe"
    install -Dm644 assets/WaveTextureTool.ico "$LIBDIR/WaveTextureTool.ico"
    mkdir -p "$DESTDIR$PREFIX/bin"
    printf '#!/bin/sh\nexec mono "%s/lib/wavetexturetool/WaveTextureTool.exe" "$@"\n' "$PREFIX" > "$DESTDIR$PREFIX/bin/wavetexturetool"
    chmod 755 "$DESTDIR$PREFIX/bin/wavetexturetool"
    install -Dm644 linux/wavetexturetool.desktop "$DESTDIR$PREFIX/share/applications/wavetexturetool.desktop"
    install -Dm644 assets/icon.png "$DESTDIR$PREFIX/share/icons/hicolor/256x256/apps/wavetexturetool.png"
    echo "Installed. Launch 'WaveTextureTool' from your app menu or run: wavetexturetool"
}

case "${1:-build}" in
    build) build ;;
    install) install_files ;;
    uninstall)
        rm -rf "$LIBDIR" "$DESTDIR$PREFIX/bin/wavetexturetool" \
            "$DESTDIR$PREFIX/share/applications/wavetexturetool.desktop" \
            "$DESTDIR$PREFIX/share/icons/hicolor/256x256/apps/wavetexturetool.png"
        echo "Uninstalled." ;;
    *) echo "usage: $0 [build|install|uninstall]" >&2; exit 2 ;;
esac
