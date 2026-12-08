{
  description = "WaveTextureTool - fix, combine and polish Minecraft texture packs";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";

  outputs = { self, nixpkgs }:
    let
      systems = [ "x86_64-linux" "aarch64-linux" ];
      forAll = f: nixpkgs.lib.genAttrs systems (system: f nixpkgs.legacyPackages.${system});
    in
    {
      packages = forAll (pkgs: rec {
        wavetexturetool = pkgs.callPackage ./nix/package.nix { };
        default = wavetexturetool;
      });

      apps = forAll (pkgs: {
        default = {
          type = "app";
          program = "${self.packages.${pkgs.stdenv.hostPlatform.system}.default}/bin/wavetexturetool";
        };
      });

      # NixOS: add `inputs.wavetexturetool.overlays.default` to nixpkgs.overlays,
      # then put `pkgs.wavetexturetool` in environment.systemPackages.
      overlays.default = final: prev: {
        wavetexturetool = final.callPackage ./nix/package.nix { };
      };
    };
}
