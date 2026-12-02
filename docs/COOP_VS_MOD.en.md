# Plain-English Deep Dive: How This Multiplayer Mod Differs from Vanilla Co-op

> [Back to README](../README.en.md) | [中文大白话版](COOP_VS_MOD.md)

Think of it this way: **vanilla co-op is like two players squeezing onto one couch in front of a single TV**—one shared camera, Player 2 locked to the Cultist, and one shared wallet. **This multiplayer mod is like four friends bringing their own PCs into the same room**—each PC thinks it is running a local `SINGLE_PLAYER` session, while the host acts as the authoritative referee stitching everyone's worlds together.

---

## 1. The Core Architectural Secret: Running `SINGLE_PLAYER` Locally

In the decompiled *Enter the Gungeon* codebase (`GameManager.cs`), `GameType` only has two values: `SINGLE_PLAYER` and `COOP_2_PLAYER`. Entering `COOP_2_PLAYER` hard-locks dozens of couch-co-op assumptions: hiding character flags in the Breach, pulling the camera toward the midpoint of both players, and merging consumables onto `PrimaryPlayer`.

Instead of fighting those hard-coded rules, `etg-multiplayer-mod` keeps **every connected client in `GameType.SINGLE_PLAYER`** (`SecondaryPlayer == null`). Remote teammates are rendered locally as lightweight replicas (`EtgMultiplayerShadowPlayer`), while the host runs authoritative AI, damage, loot, and world transactions.

---

## 2. At-a-Glance Feature & Mechanic Comparison

| Area | Vanilla Co-op (`COOP_2_PLAYER`) | Multiplayer Mod (`v0.388.2`) |
| :--- | :--- | :--- |
| **Players & Characters** | Fixed 2 players; P2 is forced to play **The Cultist** (with `CoopPassiveItem`). | **Up to 4 players**; everyone freely picks any unlocked character. |
| **Camera & Movement** | Shared camera pulling both players together; cannot explore separate rooms. | **Independent cameras** per PC; players can split up across rooms freely (zoom synced during boss intros). |
| **Connectivity & Drop-in** | Local couch co-op only; no networking, no reconnect, no mid-run join. | **Hybrid LAN UDP (`7777`) + Steam Sockets (`sns2`)**; disconnect slot reservation, cross-transport reconnect, and same-floor hot-join. |
| **Enemy & Boss Scaling** | Enemy HP **1.25×**, Boss DPS cap **1.625×**, enemy bullet speed **0.9×**, optional screen shake **0.3×**. | **1.0×** single-player baseline (aggregates team bullet-speed passives); host-authoritative damage & 10 Hz enemy HP sync. |
| **Money, Keys & Blanks** | Shared wallet & keys on `PrimaryPlayer`; shared blanks. | **Independent wallets & keys** backed by an idempotent coin ledger; blanks recomputed on host from initiator's items. |
| **Loot & Sharing** | Ground drops go to whoever grabs them first. | Deterministic per-player loot rolls (excluding Master Rounds); press **`F`** to share pickups and **`V`** to cycle overlapping drops. |
| **Death & Revival** | Ghost mode (`IsGhost`); revive only via chests, boss kills, or Friendship Cookie. | Chest revival (when `living == 1`), boss revival, **teammate `HeroSacrifice` rescue**, and **zero-death ghost spectating** for hot-joiners. |
| **The Past** | Having the Cultist forces the `fs_coop` PvP duel (`CoopPastController`). | **Sequential individual Pasts** with pre-Ark loadout snapshots (`EtgMultiplayerSequentialPasts`), plus a multi-player Cultist Duel tournament. |
| **Team Comms** | Talking across the couch. | Built-in quick-signal wheel (**`T`**), map/world pings (**`H`**), loot-share alerts, and a 4-player scoreboard. |

---

## 3. Resolving Single-Player vs. Multiplayer Conflicts (37 Categories)

Many vanilla items, shrines, NPCs, challenges, and engine hooks assume only one player exists in the world. Across `src/` (696 C# files), the mod resolves these conflicts systematically:

### 3.1 Items, Guns, Passives & Companions (18 Categories)

- **Super Hot Watch (`SuperhotItem`)**: Prevents one idle player from freezing time for everyone; all peers report movement/roll ratios to the host, which computes a unified team time scale (`EtgMultiplayerSuperhot.cs`).
- **Clone & Gun Soul**: Defers floor-1 reset / bonfire reset until **all** teammates are down (`EtgMultiplayerClone.cs`, `EtgMultiplayerGunSoulReset.cs`).
- **Radial Slow (`RadialSlow` / Liquid Valkyrie)**: Tracks all active slow sources per enemy via `EtgmRadialSlowSources` and applies `Mathf.Min` so one player's timer ending doesn't cancel another's (`EtgMultiplayerRadialSlowComposition.cs`).
- **Targeted Strikes, Goop, Folding Table & Turrets**: Client uses are forwarded to the host to spawn authoritative explosions, goop, covers, and AI actors (`EtgMultiplayerActiveEffects.cs`).
- **Teleporter Prototype & Escape Rope**: Host picks the destination room/floor (and syncs dynamic `CreepyEye_Room` geometry) so the team never splits (`EtgMultiplayerTeleporterPrototype.cs`).
- **Active Shield, Team Heals & Friendship Cookie**: Shields register invulnerability windows on the host; heals apply across all living peers; Friendship Cookie targets the nearest downed network slot (`EtgMultiplayerActiveShield.cs`, `EtgMultiplayerFriendshipCookie.cs`).
- **Corpse Explosion & Chest Teleporter**: Host executes authoritative corpse blasts and single-point chest carry rolls on floor transitions (`EtgMultiplayerActiveEffects.cs`, `EtgMultiplayerChestCarry.cs`).
- **Visual Equipment (Jetpack, Cigarettes, Cheese Wheel, Box, Bloodied Scarf, Rage Face, Battle Standard, Downwell Boots, Paradox Cosmic)**: Syncs local meshes, shaders, particles, and trails to remote shadow players.
- **Black Hole Gun (`BlackHoleDoer`)**: Syncs gravity wells and aggregates planet counts across all players to trigger Supernova (`EtgMultiplayerBlackHoleAuthority.cs`).
- **Big Shotgun & Devolver**: Routes enemy erasure and transmogrification GUIDs through the host (`EtgMultiplayerBigShotgun.cs`, `EtgMultiplayerDevolver.cs`).
- **Life Orb, Predator Lock-On & Talking Gun**: Host credits damage back to clients for Life Orb charge; Predator targets enemy replicas; Talking Gun bubbles replicate across screens.
- **Melee Swings, Knife Shield, Reload Blanks, Blue Guon Stone, Chain Lightning & Explosions**: Client hits and bullet clears target replicas and route damage/attribution to the host.
- **Blanks, Table Tech Rage & Roll Damage**: Blanks send capability item IDs for host recomputation; tables track flip origin; client dodge-rolls temporarily unmask enemy collision (`EtgMultiplayerBlanks.cs`, `EtgMultiplayerTableRage.cs`, `EtgMultiplayerRollDamage.cs`).
- **Spice, Seven-Leaf Clover, Amazing Chest Ahead & Bank Bag**: Host aggregates team-wide Spice stage (capped at 4) and passive holding flags (`EtgMultiplayerSpice.cs`, `EtgMultiplayerClover.cs`).
- **Number 2 (`CoopPassiveItem`) & Coin Magnet**: Number 2 activates when all other teammates are downed; pickups attract toward the nearest connected player globally (`EtgMultiplayerNumberTwo.cs`, `EtgMultiplayerCoinAttract.cs`).
- **Companions, Wolf Hits, Orbitals, Hovering Guns & Petting**: Prevents companions from being synced as enemies or defaulting to P1; routes client Wolf attacks to host; syncs orbitals, hovering guns, and petting animations (`EtgMultiplayerCompanions.cs`, `EtgMultiplayerWolfHits.cs`).
- **Baby Dragun Transformation**: Host borrows context to detach and spawn `BabyDragunHost` during Advanced Dragun (`EtgMultiplayerBabyDragun.cs`).

### 3.2 Shops, Shrines, Rooms, Modes & Engine Hooks (19 Categories)

- **Bello Shopkeeper, Stealing & Per-Player Stock**: Clients report in-shop gunfire; host manages Bello anger/teleporting and salts RNG per player slot for independent shop shelves and recovery (`EtgMultiplayerBelloReaction.cs`, `EtgMultiplayerNpcShopRecovery.cs`).
- **Sell Creep & Sherpa Boss Rush**: Syncs sold-item animations and 3-stage pit opening; blocks clients from paying Hegemony Credits to Sherpa (`EtgMultiplayerSellPresentation.cs`, `EtgMultiplayerNpcCoopFixes.cs`).
- **14 Shrines & Persistent Shrine Counters**: Host arbitrates single-use shrine consumption (`MsgShrineUse` / `MsgShrineState`), chest/enemy spawn coordinates, and cross-floor Beholster/Y.V./Blank counters (`EtgMultiplayerShrineRules.cs`, `EtgMultiplayerShrineMeta.cs`).
- **NPCs (Muncher, Witch Cauldron, Winchester, Gunsling King, Lost Adventurer, Jail Key, Ox Arm, Blockner, Patches & Mendy)**: Conversation leases prevent input deadlocks; Muncher/Cauldron use an authoritative trade ledger; Winchester isolates camera/minimap locks; Gunsling King & Lost Adventurer factor in party exploration (`EtgMultiplayerNpc*`).
- **Rainbow Chests, Rainbow Mode & Heart Dispenser**: Rainbow chests spawn per-player loot groups; clients follow host's `rainbow` floor flag; Heart Dispenser tracks 4 separate slots (`EtgMultiplayerRainbowLoot.cs`, `EtgMultiplayerHeartStorage.cs`).
- **Curse Pots, Lord of the Jammed, Jammed Enemies & Magnificence**: Syncs pot occupation bitmasks; uses the **4-player average Curse** for Jammed rolls and LotJ (`>= 10`); aggregates team Magnificence (`EtgMultiplayerCursePots.cs`, `EtgMultiplayerJammed.cs`, `EtgMultiplayerMagnificence.cs`).
- **Old Crest, Truth Chest, Demon Face & Mirror Shatter**: Client-request / host-commit transactions keep secret-floor unlocks, rewards, and visuals aligned (`EtgMultiplayerCrestOffering.cs`, `EtgMultiplayerTruthChest.cs`, `EtgMultiplayerDemonFaceWater.cs`, `EtgMultiplayerMirrorShatter.cs`).
- **Key Doors, Pressure Plates, Exit Elevators & Map Teleport**: One key opens for all; pressure plates sync hold state; exit elevators wait for all living teammates; map teleports require host validation (`EtgMultiplayerDoorLock.cs`, `EtgMultiplayerExits.cs`, `EtgMultiplayerMapTeleport.cs`).
- **Mine Carts (4-Player) & Grip Master**: Spawns/syncs up to 4 seats or carts; Grip Master delegates banishment back to the caught client (`MineCartSeats.cs`, `EtgMultiplayerGripMasterBanish.cs`).
- **Payday Drill, Secret Floors, Rat Maze & Parallel Punch-Out!**: Drill & Rat Trapdoor sync dynamic runtime rooms; Rat Maze arbitrates team pathing; Punch-Out! runs **in parallel per player** and awards the team's best key count (`EtgMultiplayerDrillRooms.cs`, `EtgMultiplayerRatMaze.cs`, `EtgMultiplayerParallelPunchoutState.cs`).
- **Challenge Mode Modifiers**: Isolates challenges per room, disables announcement slow-mo, syncs Friendly Fire ricochets, Darkness/Don't Blink/Zone Control/Adrenaline across all room participants (`EtgMultiplayerChallenge*`).
- **Special Boss Mechanics**: Syncs Dragun spotlights/bridge, Wallmonger camera, Meduzi gaze, Boss Statue trails, Fuselier traps, Forge Hammer, and status crystals (`EtgMultiplayerSpecialBosses.cs`).
- **Past Cutscenes & Gunslinger Relay**: Isolates client Past save-writes/time-locks and coordinates full-team Gunslinger unlock restarts (`EtgMultiplayerPastScene.cs`, `EtgMultiplayerGunslingerRelay.cs`).
- **No Focus-Loss Pause & Personal Pause / Ammonomicon**: Runs in background; ESC and Ammonomicon lock only local input without freezing world time (`EtgMultiplayerPersonalPause.cs`, `EtgMultiplayerPersonalBook.cs`).
- **Background Input Guard & Draw Smoothing**: Blocks mouse aim/scroll on unfocused windows; applies ~45ms visual interpolation only between `onPreCull` and `onPostRender` (`EtgMultiplayerBackgroundInputGuard.cs`, `EtgMultiplayerDrawSmoothing.cs`).
- **Coordinated Restart & 4-Player Scoreboard**: Host broadcasts `MsgRestartFoyer` to return the whole party together without disconnecting (`EtgMultiplayerRestart.cs`, `EtgMultiplayerTeamSettlement.cs`).
- **Freeze / Burn / Poison Attribution**: Routes client status applications to host with owner attribution (`EtgMultiplayerFreezeHits.cs`, `EtgMultiplayerHealthEffects.cs`).
- **Wwise Authored Audio Sync**: Streams animation/impact/projectile-destroy audio events to client emitter leases (`EtgMultiplayerAuthoredAudioCapture.cs`).
- **Third-Party Mod ID Mapping**: Handshakes stable string keys (`journal:...`) so differing load orders never mismatch custom items, floors, or goop (`EtgMultiplayerCompatCatalogHello.cs`).
