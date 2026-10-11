# Recoverable World and Authoritative Combat

> **For agentic workers:** Continue the full four-player gameplay plan. Use superpowers:executing-plans, test-driven changes and fresh engine/four-process verification. This milestone does not complete the entire user goal.

**Goal:** Remote players can recover missing enemies, hit host-owned enemies with native projectiles, and receive reliable, correctly attributed damage statistics.

**Architecture:** Keep UDP and the existing partial plugin. World-dependent packets carry a session/floor envelope. Clients request unknown enemy IDs; the host answers with its stored prefab GUID. Client collision callbacks report damage, while the host alone applies damage and records actual health deltas. Retried hit requests are deduplicated.

**Tech Stack:** C# 5, Unity 2017 CLR 2.0, BepInEx, Harmony, native projectile/health/physics APIs.

## Baseline Evidence

- v0.6.23 passes 64 engine checks and two four-process floor-1/floor-2 scenarios.
- Enemy snapshots truncate at 100 entities; SPAWN has no recovery and world messages have no epoch/floor scope.
- `SpeculativeRigidbody.CanCollideWith` rejects disabled bodies. All components except tk2d are currently disabled on a client dummy.
- `Projectile.HandleDamage` calls `HealthHaver.ApplyDamage` with the projectile's owner name and native modified damage.
- `HealthHaver.ApplyDamageDirectional` performs type multipliers, caps, armor, invulnerability and actual health subtraction. Statistics must measure the applied delta.
- In v0.6.23 GodMode was forced on. That was not acceptable as final combat acceptance.

## Step 1: World Recovery

Files: `src/EtgMultiplayerMod.cs`, `src/EtgMultiplayerSession.cs`, new `src/EtgMultiplayerWorld.cs`, new `tests/WorldRuntimeTests.cs`.

- [x] Reproduce missing-ID requests, stale-visual recovery, REMOVE tombstones, envelope scope and >100 snapshot coverage. Ten failures observed before implementation.
- [x] Add an epoch/floor envelope around world packets and reject wrong-scope packets before applying any state.
- [x] Store enemy GUIDs and floor ownership; answer requests only from assigned connections.
- [x] Cache poses received before definitions, request missing IDs at a bounded rate, and apply cached poses after safe creation.
- [x] Make late SPAWN after REMOVE harmless, while allowing recovery after local timeout cleanup.
- [x] Chunk snapshots/removals within the existing small UDP packet budget.
- [x] Keep creation readiness distinct from safe rendering during background generation.
- [x] Extend four-process tests to deliberately drop initial SPAWN callbacks and verify actual request/response recovery. Passing run: `build/four-player/20260906-063858-284/`.

## Step 2: Damage and Statistics

Files: new `src/EtgMultiplayerCombat.cs`, new `tests/CombatRuntimeTests.cs`, four-process scenario extensions.

- [x] Write a failing native-projectile/client-collider case before enabling replica physics.
- [x] Enable only the collision components required for local projectile hits; keep client enemy AI and shooting disabled. Mirror host hitbox eligibility and reject damage to inactive host bodies.
- [x] Intercept replica damage without mutating local authoritative health, report the native damage parameters, and retain requests until acknowledged.
- [x] Deduplicate requests per connection/session using a bounded replay window; reject wrong scopes, malformed values and unknown enemies.
- [x] Apply damage through the host's original HealthHaver API and accumulate actual health loss/kills by player.
- [x] Observe native host-local player damage without crediting unrelated environmental damage to a player. Basic projectile/roll sources are supported; broader effect ownership remains follow-on work.
- [x] Replicate authoritative statistics so all participants receive the same counters; these are the data source for the later results UI.
- [x] Remove forced GodMode and honor the explicit debug setting. `-etgm-godmode false` is used by the combat scenario; legacy configuration values are preserved.
- [x] Prove a native client projectile causes host health loss once, a retry does not double damage, and overkill/caps do not inflate totals. 107/107 engine regressions pass, including separate unarmored health damage with GodMode off.
- [x] Prove all three real clients can damage host enemies and see synchronized counters in a multi-process run. `build/four-player/20260906-091050-628/`: 45/45 each, native Gun.Attack, dropped first ACK per client, remote kill, totals `6/6/6/42`, sum 60 across both floor checkpoints.

## Verification Notes

- The first four-process firing attempts exposed ordinary native aim variance/close-range muzzle blending in the test fixture. The scenario uses zero spread and a longer muzzle-aligned aim point, still firing through each player's original Gun.Attack and actual collision callbacks.
- The target is a stationary native host enemy for deterministic damage verification. This is not an active-enemy bullet-pattern or full-combat acceptance run.
- Native armor absorbs player damage before health; the GodMode-off regression checks the original armor/health rule instead of assuming every hit removes a heart.
- Per-player counters remain keyed by current slots. Stable participant identity across replacement/rejoin and broader effect attribution must be addressed before final results acceptance.
- Repeat run `build/four-player/20260906-092322-560/` also passed 45/45 on every process. Both runs had no exception/failure entries; stats remain `6/6/6/42` and one remote kill after entering floor 2.
- Final deployed/build SHA256: `3B1413BE31EEC39F30CD3C380027E21634BAAC57C3F443B2FD41980EF1EB6A5B`. Test processes/plugins are removed, configuration restored and real save hashes checked.

## Follow-on Work, Still Required

- Host enemy projectiles must render and damage every client, including nontrivial bullet patterns.
- Remote gun/aim visuals, effects and health/death/revival semantics need complete acceptance.
- Player-effect attribution beyond basic hits must remain explicit; do not silently credit generic environmental damage.
- Shared equipment transfers, route voting and the final per-player results screen remain part of the full user goal.
- Public-network/loss/rejoin and full gameplay acceptance remain outstanding until demonstrated.
