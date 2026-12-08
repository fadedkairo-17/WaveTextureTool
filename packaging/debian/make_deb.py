#!/usr/bin/env python3
"""Build the WaveTextureTool .deb and Linux tarball from an already-built WaveTextureTool.exe.

Works on any OS (no dpkg needed), so the .deb can be made on Windows too.
The .exe is plain .NET IL, so the same file runs on Windows and on Linux with Mono.
    python packaging/debian/make_deb.py [version]
"""
import gzip, hashlib, io, os, sys, tarfile, time

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
VERSION = sys.argv[1] if len(sys.argv) > 1 else "1.1.1"
NOW = int(time.time())

def rd(rel):
    with open(os.path.join(ROOT, rel), "rb") as f:
        return f.read()

exe = rd("WaveTextureTool.exe") if os.path.exists(os.path.join(ROOT, "WaveTextureTool.exe")) else rd("build/WaveTextureTool.exe")
launcher = b'#!/bin/sh\nexec mono /usr/lib/wavetexturetool/WaveTextureTool.exe "$@"\n'
files = [  # (path in package, data, mode)
    ("usr/lib/wavetexturetool/WaveTextureTool.exe", exe, 0o644),
    ("usr/lib/wavetexturetool/WaveTextureTool.ico", rd("assets/WaveTextureTool.ico"), 0o644),
    ("usr/bin/wavetexturetool", launcher, 0o755),
    ("usr/share/applications/wavetexturetool.desktop", rd("linux/wavetexturetool.desktop").replace(b"\r\n", b"\n"), 0o644),
    ("usr/share/icons/hicolor/256x256/apps/wavetexturetool.png", rd("assets/icon.png"), 0o644),
]

def add(tar, name, data=None, mode=0o644):
    ti = tarfile.TarInfo(name)
    ti.uid = ti.gid = 0
    ti.uname = ti.gname = "root"
    ti.mtime = NOW
    if data is None:
        ti.type, ti.mode = tarfile.DIRTYPE, 0o755
        tar.addfile(ti)
    else:
        ti.size, ti.mode = len(data), mode
        tar.addfile(ti, io.BytesIO(data))

def targz(entries):
    buf = io.BytesIO()
    with gzip.GzipFile(fileobj=buf, mode="wb", mtime=NOW) as gz:
        with tarfile.open(fileobj=gz, mode="w", format=tarfile.GNU_FORMAT) as tar:
            for e in entries:
                add(tar, *e)
    return buf.getvalue()

# data.tar.gz with parent directories first
dirs = set()
for path, _, _ in files:
    parts = path.split("/")[:-1]
    for i in range(1, len(parts) + 1):
        dirs.add("/".join(parts[:i]))
data_entries = [("./",)] + [("./" + d,) for d in sorted(dirs)] + [("./" + p, d, m) for p, d, m in files]
data_tgz = targz(data_entries)

size_kb = sum(len(d) for _, d, _ in files) // 1024 + 1
control = f"""Package: wavetexturetool
Version: {VERSION}
Section: games
Priority: optional
Architecture: all
Installed-Size: {size_kb}
Depends: mono-runtime, libmono-system-windows-forms4.0-cil, libmono-system-drawing4.0-cil, libmono-system-io-compression4.0-cil, libmono-system-io-compression-filesystem4.0-cil, libmono-system-web-extensions4.0-cil, libmono-system-core4.0-cil, libgdiplus, fonts-dejavu-core
Recommends: zenity | kdialog, xdg-utils
Maintainer: fadedkairo <https://github.com/fadedkairo-17>
Homepage: https://github.com/fadedkairo-17/WaveTextureTool
Description: Fix, combine and polish Minecraft texture packs
 WaveTextureTool fixes texture packs that won't load (extra folder inside
 the zip, broken pack.mcmeta, bad file names), repairs eating/item and
 texture glitches, combines packs, changes the pack version and more,
 with an animated day/night beach interface.
""".encode()
md5sums = "".join(f"{hashlib.md5(d).hexdigest()}  {p}\n" for p, d, _ in files).encode()
control_tgz = targz([("./",), ("./control", control, 0o644), ("./md5sums", md5sums, 0o644)])

def ar_member(name, data):
    hdr = f"{name:<16}{NOW:<12}{0:<6}{0:<6}{'100644':<8}{len(data):<10}`\n".encode()
    assert len(hdr) == 60
    return hdr + data + (b"\n" if len(data) % 2 else b"")

os.makedirs(os.path.join(ROOT, "dist"), exist_ok=True)
deb = os.path.join(ROOT, "dist", f"wavetexturetool_{VERSION}_all.deb")
with open(deb, "wb") as f:
    f.write(b"!<arch>\n")
    f.write(ar_member("debian-binary", b"2.0\n"))
    f.write(ar_member("control.tar.gz", control_tgz))
    f.write(ar_member("data.tar.gz", data_tgz))
print("built", deb, os.path.getsize(deb), "bytes")

# portable tarball: unpack, then `sudo ./linux/build.sh install`
tgz = os.path.join(ROOT, "dist", "wavetexturetool-linux.tar.gz")
with tarfile.open(tgz, "w:gz") as tar:
    def put(rel, arc, mode=0o644):
        data = rd(rel)
        if rel.endswith((".sh", ".desktop", ".cs", ".nix", "PKGBUILD")):
            data = data.replace(b"\r\n", b"\n")
        add(tar, "wavetexturetool/" + arc, data, mode)
    put("WaveTextureTool.exe" if os.path.exists(os.path.join(ROOT, "WaveTextureTool.exe")) else "build/WaveTextureTool.exe", "build/WaveTextureTool.exe")
    put("assets/WaveTextureTool.ico", "build/WaveTextureTool.ico")
    for rel in ["assets/WaveTextureTool.ico", "assets/icon.png", "linux/wavetexturetool.desktop", "README.md"]:
        put(rel, rel)
    put("linux/build.sh", "linux/build.sh", 0o755)
    for name in sorted(os.listdir(os.path.join(ROOT, "src"))):
        put("src/" + name, "src/" + name)
print("built", tgz, os.path.getsize(tgz), "bytes")
