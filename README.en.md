# Enter the Gungeon — 4-Player Multiplayer Mod

[中文说明 (Chinese README)](README.md) | [Mod vs Vanilla Co-op](docs/COOP_VS_MOD.en.md) | [Changelog](CHANGELOG.md) | [Development Guide](DEVELOPMENT.md) | [Contributing](CONTRIBUTING.md) | [Sponsor (Afdian)](https://ifdian.net/a/ouya_1)


An open-source (MIT) BepInEx multiplayer mod for *Enter the Gungeon* supporting **up to 4 players co-op** with independent player cameras and movement. Supports **LAN / Direct IP-UDP (Recommended)** and **Steam Networking Sockets**.

![4-Player Combat Screenshot](docs/feature-analysis-20260929/images/01-four-player-combat.png)

---

## Key Features

- **Up to 4 Players with Independent Cameras**: Breaks the vanilla local co-op shared-screen lock—each player can move, explore rooms, fight bosses, and coordinate loot independently.
- **Dual Network Transports (LAN Recommended)**:
  - **LAN / Direct IP-UDP (Primary / Recommended)**: Lowest latency and zero dependency on external matchmaking servers (default UDP port `7777`).
  - **Steam Online (Steam Sockets)**: Uses a native C++ bridge (`etgm_steamnet_bridge.dll`, `sns2`) for zero-port-forwarding public or friends-only lobbies.
- **Comprehensive Gameplay Sync**:
  - Live-verified sync for 257 enemies, multi-phase bosses, bullet-hell projectile pooling/GC optimizations, chests, shrines, NPCs, shops, goop, and personal/shared loot.
- **Co-op Resilience & Communication**:
  - Downed-player ghost & revive flow, disconnect slot reservation with optional host pause and original-slot reconnect, quick-signal wheel (`T`), map ping (`H`), item sharing (`F`), and full English / Simplified Chinese UI.

> **Curious how this mod differs from vanilla couch co-op?**  
> Read our plain-English deep dive: [Mod vs. Vanilla Co-op & 37 Single-Player Conflict Resolutions](docs/COOP_VS_MOD.en.md) ([中文版](docs/COOP_VS_MOD.md)), covering independent cameras, scaling differences, per-player loot/currency ledgers, and how items/modes like Super Hot Watch, Clone, 14 Shrines, Bello, Parallel Punch-Out, and Personal Pause are adapted for 4 players.

---

## Current Status & Known Limitations

Latest version: **`v0.409.2`** (`compat=409` / `wire=255` / native bridge `ABI 5`, `buildId=2026120301`; **incompatible with `v0.403.0` and earlier — all players must update to `v0.409.2`**).

| Feature | Status | Notes |
| :--- | :---: | :--- |
| 4-Player Breach Lobby & Run Start | **Supported** | Assemble in the Breach before entering the Gungeon |
| LAN / Direct IP-UDP | **Supported (Recommended)** | Lowest latency, default UDP `7777` |
| Steam Sockets / Legacy P2P | **Supported** | Convenient for remote friends without port forwarding |
| Disconnect Slot Reservation & Reconnect | **Supported** | Host can optionally pause while a disconnected player reconnects to their slot |
| **New-Player Mid-Run Hot-Join** | **Implemented (v0.388.0+)** | Same-floor hot-join over LAN or Steam; joins as a zero-death ghost spectator during combat/boss rooms and revives after clear, or warps safely near host (blocked in Past/Endtimes/loading; pending live playtest verification) |
| **Hybrid LAN + Steam Transport** | **Implemented (v0.388.0+)** | Hybrid dual-stack host accepts both LAN UDP and Steam clients simultaneously, with cross-transport reconnect and graceful fallback to LAN (pending live playtest verification) |
| 257 Enemies Sync | **Supported** | Isolated dual-instance live-verified |
| 379 Weapons Sync | **Core Supported** | Basic equip/fire sync verified; rare niche animations still being polished |

---

## Quick Installation

> **Important**: Host and all clients must run the **same compatibility version** (latest: **`v0.409.2`**, `compat=409`; **incompatible with `v0.403.0` and earlier**).

### First-Time Install (Full Package — Recommended)
1. Close *Enter the Gungeon* completely.
2. Download the latest **Full Package** (`EtG-Multiplayer-v0.409.2-full-20261216.zip`) from [GitHub Releases](https://github.com/ouya-1/etg-multiplayer-mod/releases/latest).
3. Extract it directly into your game root directory (where `EtG.exe` is located).
   - *Note*: Includes BepInEx and overwrites `doorstop_config.ini`. Back up your existing file if customized.

### Updating an Existing BepInEx Install (Plugin Package)
1. Close the game completely.
2. Download the latest **Plugin Package** (`EtG-Multiplayer-v0.409.2.zip`, or the Thunderstore package `ouya_1-EtgMultiplayerMod-0.409.2.zip`) from [GitHub Releases](https://github.com/ouya-1/etg-multiplayer-mod/releases/latest).
3. Copy **both** `EtgMultiplayerMod.dll` and the entire `etgm_native/` folder into `BepInEx/plugins/`.
   - *Do not replace only the DLL*—`etgm_steamnet_bridge.dll` and `etgm_steamnet_bridge.dll.build.txt` must match the plugin version.

---

## How to Play Together

### 1. LAN / Direct IP-UDP (Recommended)
1. **Host**: Press `F9` (or open the multiplayer menu), select **IP / UDP Direct Connect**, and start hosting (default **UDP `7777`**, configurable via `Network.ListenPort`). Ensure your firewall allows `EtG.exe` / UDP `7777`.
2. **Clients**: Select **IP / UDP Direct Connect** and enter the host's LAN IP (e.g. `192.168.1.100`) and port (`7777`). For internet direct connect, forward UDP `7777` on the host router.

### 2. Steam Online
- **Steam Sockets (Default)**: Leave Steam launch options empty; host a Friends or Public room.
- **Legacy Steam P2P Fallback**: All players close the game, add `-etgm-steam-backend p2p` to Steam Launch Options, and host a non-public Friends room. Sockets and P2P rooms cannot cross-connect.

---

## Default Keybindings

| Key | Action |
| :---: | :--- |
| `F9` | Toggle Multiplayer Panel |
| `F10` | Invite Steam Friends |
| `F7` / `F8` | Breach Lobby Quick Actions / Ready |
| `F` | Share Pickup / Item Info |
| `V` | Cycle Overlapping Pickups |
| `T` | Open Quick-Signal Wheel |
| `H` | Ping Location / Minimap |

To use a controller, open Keyboard Bindings and assign spare buttons to Quick Signals and Ping (`UI.SignalWheelKey` and `UI.PingKey`). Hold Quick Signals, aim with the right stick and release the button to send. Center the stick to cancel. Ping marks your aim point in combat or the center of the expanded map.

---

## Community

Join our QQ group to find co-op teammates, report bugs, or join playtesting:

- **QQ Group Name**: 挺进地牢联机mod测试
- **QQ Group ID**: `1124314985`

<img src="img/qq-group-qr.png" alt="QQ Group QR Code (1124314985)" width="260" />

---

## Support & Sponsorship

If this mod brings fun co-op sessions to you and your friends, consider supporting ongoing development and live playtesting on Afdian:

[![Sponsor on Afdian](https://img.shields.io/badge/Afdian-Sponsor-946ce6?style=for-the-badge)](https://ifdian.net/a/ouya_1)

- Afdian: https://ifdian.net/a/ouya_1

---

## Credits & Third-Party Notices

### Contributors

Thanks to the maintainer and AI collaborators who contributed to development, testing, and documentation:

- **ouya** (Creator & Maintainer)
- **ChatGPT**
- **Grok**
- **Gemini**
- **DeepSeek**
- **GLM**
- **Kimi**
- **HY**

### Frameworks & References

- Built on [BepInEx](https://github.com/BepInEx/BepInEx) and [HarmonyX](https://github.com/BepInEx/HarmonyX) ([third-party notices](THIRD-PARTY-NOTICES.md)).
- Special thanks to [Hero88go/GungeonOnlineCoOpMod](https://github.com/Hero88go/GungeonOnlineCoOpMod), which provided valuable reference for part of our late-stage projectile/bullet-hell optimizations.

---

## Building & License

See [DEVELOPMENT.md](DEVELOPMENT.md) and [CONTRIBUTING.md](CONTRIBUTING.md) for build instructions and contribution guidelines.

Released under the [MIT License](LICENSE). Copyright (c) 2026 ouya.

*Disclaimer: This is an unofficial community mod and is not affiliated with Dodge Roll or Devolver Digital. No game assemblies, copyrighted assets, or proprietary SDKs are included in this repository.*