{ lib, stdenv, mono, libgdiplus, fontconfig, makeWrapper, zenity, xdg-utils }:

stdenv.mkDerivation {
  pname = "wavetexturetool";
  version = "1.1.1";

  src = lib.cleanSource ../.;

  nativeBuildInputs = [ mono makeWrapper ];

  buildPhase = ''
    runHook preBuild
    sh linux/build.sh build
    runHook postBuild
  '';

  installPhase = ''
    runHook preInstall
    install -Dm644 build/WaveTextureTool.exe $out/lib/wavetexturetool/WaveTextureTool.exe
    install -Dm644 assets/WaveTextureTool.ico $out/lib/wavetexturetool/WaveTextureTool.ico
    install -Dm644 assets/icon.png $out/share/icons/hicolor/256x256/apps/wavetexturetool.png
    install -Dm644 linux/wavetexturetool.desktop $out/share/applications/wavetexturetool.desktop
    makeWrapper ${mono}/bin/mono $out/bin/wavetexturetool \
      --add-flags $out/lib/wavetexturetool/WaveTextureTool.exe \
      --prefix LD_LIBRARY_PATH : ${lib.makeLibraryPath [ libgdiplus fontconfig ]} \
      --prefix PATH : ${lib.makeBinPath [ zenity xdg-utils ]}
    runHook postInstall
  '';

  meta = {
    description = "Fix, combine and polish Minecraft texture packs (animated day/night beach UI)";
    homepage = "https://github.com/fadedkairo-17/WaveTextureTool";
    platforms = lib.platforms.linux;
    mainProgram = "wavetexturetool";
  };
}
