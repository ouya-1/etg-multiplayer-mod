# Enter the Gungeon — 4-Player Multiplayer Mod

[中文说明 (Chinese README)](README.md) | [Changelog](CHANGELOG.md) | [Development Guide](DEVELOPMENT.md) | [Contributing](CONTRIBUTING.md)

An open-source (MIT) BepInEx multiplayer mod for *Enter the Gungeon* supporting **up to 4 players online** via **Steam Networking Sockets** or **Direct IP / UDP**.

![4-Player Combat Screenshot](docs/feature-analysis-20260929/images/01-four-player-combat.png)

## Features

- **Up to 4 Players Online**: Integrated lobby browser, friend rooms, public rooms, and direct IP/UDP connection.
- **Zero-Config Steam Networking**: Uses Steam Networking Sockets (`sns2`) by default through a native C++ bridge—no port forwarding or virtual LAN required.
- **Independent Exploration & Co-op Combat**: Players are not locked to a shared local screen; explore rooms, fight enemies/bosses together, and coordinate pickups and loot.
- **Revive & Disconnect Protection**: Downed-player ghost/revive flow, plus disconnect slot reservation and optional pause.
- **Full English & Simplified Chinese UI**: Localized menus, teammate HUD, map markers, and quick-signal wheel.

> **Project Status**: Currently at **`v0.388.2`**. Core 4-player gameplay, 257 enemies, major bosses/items, and bullet-hell performance optimizations have been live-verified. Because *Enter the Gungeon* has hundreds of unique synergies and edge cases, some niche interactions, frame-perfect weapon animations, and mid-floor hot-join remain works in progress.

## Quick Installation

> **Important**: All players (host and clients) must run the **exact same mod version** (latest: **`v0.388.2`**).

### First-Time Install (Full Package)
1. Close *Enter the Gungeon* completely.
2. Download the latest **Full Package** (`EtG-Multiplayer-vX.Y.Z-full-*.zip`) from [GitHub Releases](https://github.com/ouya-1/etg-multiplayer-mod/releases/latest).
3. Extract it directly into your game directory (the folder containing `EtG.exe`).
   - *Note*: The full package includes BepInEx and overwrites `doorstop_config.ini`. Back up your existing file if you customized it.

### Updating an Existing BepInEx Install (Plugin Package)
1. Close the game completely.
2. Download the latest **Plugin Package** (`EtG-Multiplayer-vX.Y.Z.zip`) from [GitHub Releases](https://github.com/ouya-1/etg-multiplayer-mod/releases/latest).
3. Copy **both** `EtgMultiplayerMod.dll` and the entire `etgm_native/` folder into `BepInEx/plugins/`.
   - *Do not replace only the DLL*—the native Steam bridge (`etgm_steamnet_bridge.dll` and `etgm_steamnet_bridge.dll.build.txt`) must match the plugin version.

## Network Modes

- **Steam Sockets (Default)**: Leave Steam launch options empty.
- **Legacy Steam P2P Fallback (Friends-only troubleshooting)**: All players must close the game, add `-etgm-steam-backend p2p` to Steam Launch Options, and host a non-public room. Remove the flag to return to Sockets.
- **IP / UDP Direct Connect**: Available directly from the in-game multiplayer menu.

## Building from Source

See [DEVELOPMENT.md](DEVELOPMENT.md) for prerequisites, PowerShell 7 build commands, and native bridge compilation steps.

## License

Released under the [MIT License](LICENSE). Copyright (c) 2026 ouya.

*Disclaimer: This is an unofficial community mod and is not affiliated with Dodge Roll or Devolver Digital. No game assemblies, copyrighted assets, or proprietary SDKs are included in this repository.*
