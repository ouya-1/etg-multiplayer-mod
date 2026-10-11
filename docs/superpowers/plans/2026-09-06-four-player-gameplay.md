# Four-Player Gameplay Implementation Plan

> **For agentic workers:** Use superpowers:executing-plans with test-driven changes and fresh runtime verification. Completing a milestone does not complete the user's overall goal.

**Goal:** A host and three clients can actually play Enter the Gungeon cooperatively through combat, interactions, floor transitions and player death, using direct UDP with only the host publicly reachable. Include the user's Lost Castle 2-inspired mechanisms: branch-route voting, equipment dropped into the world for teammates, and a run-results view with individual damage statistics.

**Architecture:** Preserve host authority and the game's own simulation APIs. Separate physical UDP connections from logical player slots so every client receives all three remote players through the host. Keep native game rules for projectiles, damage, rooms and interactions, with network events and explicit ownership around them.

**Tech Stack:** Unity 2017 legacy CLR, C# 5, BepInEx 5, Harmony, UDP, engine-hosted tests and isolated-save multi-process scenarios.

## v0.6.22 Baseline Evidence

- v0.6.22 has 38 passing single-process engine assertions, not four-player gameplay.
- Host-to-client enemy visuals work, but the host does not relay client player state or identity.
- Client player/ghost dictionaries are keyed by transport endpoint, so relayed players would overwrite the host.
- SLOT_ASSIGN and IDENTITY are one-shot; lost packets can permanently break a join or character identity.
- SPAWN is one-shot and stale dummies are removed without recovery.
- Enemy bullets, client damage, interactions and network death/revival remain absent. GodMode is forced on.
- No game processes, Git repository or CodeGraph index existed at this continuation's initial check.

## Completion Gates

| Requirement | Required Evidence | State |
|---|---|---|
| One host plus three clients over a host-only reachable topology | Four actual processes, three unique assigned slots, one physical host connection per client | Verified locally in two four-process runs; WAN/loss testing still required |
| Everyone sees all other players with correct characters and motion | Three distinct ghosts per process, positions/identity observed after real UDP relay | Verified for the four base characters on floors 1/2; combat visuals still missing |
| Shared initial floor and subsequent floors | Per-process room-layout fingerprints, seeds and floor counters after transitions | Normal floors 1/2 verified; branches and broader gameplay remain unverified |
| Enemy existence and motion recover from dropped spawn events | Actual prefab/ID convergence after an intentionally missing spawn and reconnect | Initial SPAWN loss and local timeout recovery verified in v0.6.24; full reconnect still pending |
| All four players can hit enemies and take damage from host enemies | Real projectile/collision tests, host health arbitration, damage on each client with GodMode off | Native gun hits and enemy bank projectile armor/health damage verified in v0.6.26, including controlled latency/loss; full combat patterns and bosses remain |
| World interactions remain authoritative | Table/breakable/chest/drop/shop state convergence and duplicate-action tests | Missing |
| Branch-route voting | Four clients see the same eligible exits, votes and resolution; a selected route causes exactly one shared transition, including tie/timeout/disconnect cases | Missing |
| Equipment sharing through world drops | One player's equipment leaves their inventory, appears once on all clients, and can be picked up once by another player with its state preserved | Missing |
| Per-player run results | Host-accepted actual damage and kill/revive counters are attributed to stable slots; all four see the same end-of-run table | Damage/kill data synchronized; results UI, revival data and stable rejoin attribution still missing |
| Death and run lifecycle are cooperative | Downed/death/revive/team-wipe/reset checks in multiple processes | Missing |
| Network behavior tolerates ordinary latency/loss | Delayed/lossy UDP scenarios covering joins, play, transitions and recovery | v0.6.26 basic combat/two-floor scenario passed at 80 +/-20ms one-way and 3% loss; interactions, long outage and actual WAN remain |
| Build/deploy/test artifacts are repeatable and safe | Clean builds, isolated saves, config restoration, hashes, process cleanup | Existing; reverify each milestone |
| Overall four-player acceptance | A reproducible four-player gameplay run covering the above, not merely passing narrow assertions | Not achieved |

## Milestone 1: Real Four-Player Session

Files:
- Modify `src/EtgMultiplayerMod.cs`: logical-slot ghost rendering and packet routing.
- Create `src/EtgMultiplayerSession.cs`: slot authority, relay, roster, retry and peer lifecycle as a partial plugin class.
- Modify `build_and_run.ps1`: compile the plugin source set.
- Create `tests/SessionRuntimeTests.cs`: real UDP regression cases in the existing smoke-test plugin.
- Create a four-process scenario plugin and launcher under `tests/`.

The physical map remains `Dictionary<IPEndPoint, Peer> peers`. Rendering uses `Dictionary<int, Peer> remotePlayers`, with ghost objects also keyed by slot.

```csharp
// Clients receive every logical player through the same physical host endpoint.
// Hosts overwrite the packet slot with the endpoint's assigned slot before relay.
private void ApplyRemotePlayerPacket(byte[] packet, int slot);
private void RelayPlayerPacket(byte[] packet, int assignedSlot, IPEndPoint origin);
private void TickPeerMaintenance(float dt);
```

- [x] Write failing tests for client-to-client relay, independent host/client records, slot ownership, lost assignment retry, capacity, roster removal and slot reuse. v0.6.22: 9 expected network failures.
- [x] Implement canonical slot routing; clients never open peer-to-peer connections.
- [x] Retry slot/identity/roster state and remove disconnected connections and ghosts.
- [x] Make session/floor controls idempotent and repeatable; do not reset load timers on duplicates. Three replay failures reproduced and fixed.
- [x] Stop command-line port selection from saving test ports to the shared configuration.
- [x] Run the existing engine regressions plus the new real-UDP cases. 60/60 passed before the transition-readiness extension.
- [x] Run four actual game processes with separate saves and logs; verify lobby, characters, three ghosts each, movement and shared floor transitions. Two passing runs, 29/29 per process.

## Milestone 2: Recoverable World State

- [x] Retain authoritative enemy GUIDs and answer missing-ID requests.
- [x] Recreate live enemies after an initially lost spawn or stale visual cleanup.
- [x] Send all live enemies in bounded packets instead of silently truncating after 100.
- [x] Scope world events to the session/floor and make repeated spawn/remove events safe.
- [x] Verify missing-spawn recovery and fresh-floor convergence in actual game processes.

## Milestone 3: Combat

- [x] Inspect original projectile, bullet-bank and hit callbacks before choosing hooks.
- [x] Reuse native projectile simulation and collision rules for host enemy attacks. Basic bank projectile path verified; additional attack families remain in final acceptance.
- [ ] Show remote firing/aim and authorize client hits against host enemy IDs.
- [ ] Implement health/death replication and remove forced GodMode; retain an explicit debug option.
- [x] Test actual damage and kills from all three clients, and enemy damage received by each player. v0.6.26 tests enforce native half-heart and armor damage for every participant.
- [x] Accumulate actual host-applied damage and kill attribution per player, deduplicating repeated hit messages. Keep these authoritative counters for the final results view. Basic gun/roll hit sources currently supported.

## Milestone 4: World Interactions and Lifecycle

- [ ] Host-authoritative destructibles, table states, drops, pickups, chests and shops.
- [ ] Prevent duplicated rewards when clients act concurrently or packets are retried.
- [ ] Reuse native equipment dropping/pickup controls, with authoritative drop IDs, inventory removal, world appearance and one-time transfer to another teammate.
- [ ] Detect real branch exits and present synchronized route voting before invoking the original level-loading API. Resolve one route deterministically; define explicit timeout/tie behavior and update eligibility on disconnect.
- [ ] Network downed/death/revival/team wipe and restart behavior.
- [ ] Define and implement join/rejoin behavior during an active run, without loading the wrong floor.
- [ ] Add synchronized end-of-run results for all four players, showing at least damage dealt and kills, with deaths/downed states and revives when those mechanics are available.

## Milestone 5: Acceptance

- [ ] Four-process playable run with real combat, an equipment handoff, a branch vote, two floor transitions and a death/revival cycle.
- [ ] Verify results-table damage against actual enemy health deltas and ensure every process reports identical totals.
- [ ] Repeat with latency, loss and temporary disconnection.
- [ ] Review current source and runtime evidence against every completion gate above.
- [ ] Record exact remaining limitations in PROJECT_STATUS.md; keep the overall goal active until no required gameplay work remains.

## Test Commands

```powershell
.\multiplayer_mod\build_and_run.ps1 -DeployOnly
.\multiplayer_mod\build\compile-fixture-check.ps1            # 离线夹具编译
.\multiplayer_mod\tests\run_four_player.ps1 -Scenario vitals  # 真实四端（起游戏）
# ⚠️ `tests\run_runtime_smoke.ps1` 自 2026-09-21 起废弃（只打印横幅 + exit 2），见 `tests/runtime-smoke-status.md`。
```

The multi-process launcher will use a unique run directory, condition-based barriers, isolated saves and owned-process cleanup. Test coordination files may synchronize scenario steps, but must never substitute for UDP gameplay state.

## Four-Process Findings

- `build/four-player/20260906-033820-199`: all four base characters entered floor 1, each with three ghosts; all four room-layout hashes were `3935634432`, with 54 enemy IDs recorded per process.
- Four screenshots and per-player TSV observations exist under that run directory.
- Transition to floor 2 exposed native physics/pool initialization exceptions from `HandleEnemySpawn` cloning AIActor/AIBulletBank while the client was loading.
- The scenario also advanced before the native spinfall intro completed. Its readiness condition now waits for real movement input, current-room membership and a valid floor cell.
- The initial failing run required deferring network enemy creation until the local world was ready; this repair has now been implemented and verified.
- Transition-readiness and offline-host regression fixes pass 64/64 single-process checks, followed by the two successful four-process runs below.
- Completed reruns: `build/four-player/20260906-044351-730/` and `20260906-050829-028/`. All four processes passed 29/29; both floors' slots, identities, positions, room hashes, seeds and complete observed enemy-ID sets matched.
- Corrected the test readiness condition after inspecting native state: the second-floor elevator is a PIT cell with a standable platform. Native input/room/floor readiness remains mandatory; test formation locations are four distinct 2x2 ground areas.
- Deferring enemy instantiation eliminated the transition exceptions. Both successful runs retain screenshots, TSV evidence, process monitoring and isolated-save verification.
- Final build/deploy SHA256: `8FAF6D366FC5B3B7776F4DA1D9B8BEC998AE74892BFC64F21153DC30DBE690B0`. Three PowerShell scripts parse successfully; final test processes/plugins are removed and configuration restored.
- v0.6.24 now completes Milestone 2 and the outgoing-hit portion of combat. See `2026-09-06-authoritative-combat.md` for its 107 engine checks and four-process native firing evidence.
- v0.6.26 now verifies native incoming bank projectiles, remote AI target proxies, shared health/armor/damage taken and the team HUD. Engine regressions: 144/144. Four processes: host 106/106, clients 100/100 each, both direct and 80 +/-20ms one-way/3% loss runs. Evidence: `20260906-181216-988/`, `20260906-181754-234/`.
- Next required work: stable participant identities and complete floor descriptors, cooperative death/revival/results, remote weapon visuals, authoritative interactions, equipment transfers and real route voting. See `2026-09-06-cooperative-lifecycle-and-interactions.md`. The overall goal is active and not achieved.

## Original API Entry Points For Later Work

- Damage arbitration/statistics: `HealthHaver.ApplyDamage(float, Vector2, string, CoreDamageTypes, DamageCategory, bool, PixelCollider, bool)`; accumulate actual health deltas, not untrusted requested damage.
- Player projectile observation: `PlayerController.PostProcessProjectile` / `DoPostProcessProjectile`.
- Enemy projectile observation: `AIBulletBank.OnProjectileCreatedWithSource`, `CreateProjectileFromBank`; also inspect `AIShooter.PostProcessProjectile`.
- Equipment transfer hooks: `PlayerController.ForceDropGun`, `DropPassiveItem`, `DropActiveItem`; preserve native item restrictions and instance state.
- Exit/result integration to inspect: `ElevatorDepartureController`, `ExitController`, `GameManager.LoadCustomLevel`, `AmmonomiconDeathPageController`.
