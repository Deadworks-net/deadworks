{
  inputs = {
    nixpkgs.url = "github:NixOS/nixpkgs/nixos-26.05";
    fenix = {
      url = "github:nix-community/fenix";
      inputs.nixpkgs.follows = "nixpkgs";
    };
  };

  outputs =
    { fenix, nixpkgs, ... }:
    let
      system = "x86_64-linux";
      pkgs = nixpkgs.legacyPackages.${system};
      rustToolchain = fenix.packages.${system}.stable.withComponents [
        "cargo"
        "clippy"
        "rust-analyzer"
        "rust-src"
        "rustc"
        "rustfmt"
      ];
    in
    {
      devShells.${system}.default = pkgs.mkShell {
        packages = [
          pkgs.bun
          pkgs.clang-tools
          pkgs.desktop-file-utils
          pkgs.dotnet-sdk_10
          pkgs.nodejs
          pkgs.pkg-config
          pkgs.wrapGAppsHook3
          pkgs.xdg-utils
          rustToolchain
        ];

        buildInputs = with pkgs; [
          glib-networking
          gtk3
          libayatana-appindicator
          openssl
          webkitgtk_4_1
        ];

        shellHook = ''
          export GIO_EXTRA_MODULES="${pkgs.glib-networking}/lib/gio/modules''${GIO_EXTRA_MODULES:+:$GIO_EXTRA_MODULES}"
          export LD_LIBRARY_PATH="${pkgs.libayatana-appindicator}/lib''${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
          # Nix saves the caller's value before adding the shell's data paths.
          if [ -z "''${nix_saved_XDG_DATA_DIRS:-}" ]; then
            XDG_DATA_DIRS="''${XDG_DATA_DIRS:+$XDG_DATA_DIRS:}/usr/local/share:/usr/share"
          fi
          export XDG_DATA_DIRS="''${GSETTINGS_SCHEMAS_PATH:+$GSETTINGS_SCHEMAS_PATH:}$XDG_DATA_DIRS"
        '';
      };
    };
}
