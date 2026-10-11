# Enemy Attacks and Player Vitals

> **For agentic workers:** Continue the full four-player goal with superpowers:executing-plans and test-driven changes. This is not a replacement for route voting, shared equipment, revival or final results acceptance.

**Goal:** Native host enemy projectiles are visible and dangerous to every client, with synchronized player health/armor and damage-taken data.

**Architecture:** The host runs the original enemy/bullet scripts and publishes actual projectile state, including movement changes. Client replicas retain native collision behavior but do not run independent enemy bullet scripts. Player-owned native health outcomes are reported with projectile identity and sequence, validated/deduplicated at the host, and republished as shared vitals/statistics. Preserve existing world epoch/floor isolation.

**Tech Stack:** C# 5, Unity 2017 legacy CLR, BepInEx, Harmony, native Projectile/SpeculativeRigidbody/HealthHaver APIs, UDP.

## Baseline

- v0.6.24: 107 engine checks plus two four-process runs with native player gun hits, remote kills and shared outgoing damage.
- Incoming enemy projectiles, remote enemy targeting, health/armor replication and cooperative death remain incomplete.
- `AIBulletBank.CreateProjectileFromBank` exposes actual projectile creation and the bullet name. AIShooter/gun paths and pooled projectile reuse also need capture.
- `Projectile.OnSpawned` can run before the owner is assigned. Capture bank/gun completion and retain a registry fallback; do not infer ownership from an uninitialized projectile.
- `AIActor.TargetRigidbody` supports OverrideTarget. Bullet-bank position/velocity helpers must also respect remote target bodies.
- Native projectile collision calls HealthHaver, preserving dodge/invulnerability and armor behavior.

## Projectile Replication

- [x] Add real-bank projectile capture and transport tests, with enforced native player-hit assertions.
- [x] Record projectile instances with monotonic IDs, owner enemy IDs and resolvable prefab descriptors.
- [ ] Broaden capture coverage for gun-created and unusual pooled lifecycles. Basic bank and repeated live shots are covered.
- [x] Publish bounded, self-describing projectile state packets and explicit removals.
- [x] Reuse native projectile visuals/colliders on clients, disable independent movement scripts, and drive motion from host state.
- [ ] Handle unknown owner definitions, dropped snapshots, despawn-before-state, world transitions and local-hit tombstones.
- [x] Verify actual native collision damages an unprotected local player; native health protection also has enforced regression tests.
- [ ] Broaden dodge-roll collision, unknown-owner and burst-packet tests. Direction-change records, stale-state rejection and removal-before-spawn are verified; this does not prove all bullet patterns.

## Shared Vitals and Targeting

- [x] Capture actual player health/armor deltas around native damage and observe native projectile destruction after contacts.
- [x] Report contacts reliably by monotonic projectile ID; consume once at the host and reject wrong world scopes.
- [x] Publish sequenced health/armor for each assigned player; preserve native local health rules.
- [ ] Verify lethal damage/death flags as part of the complete downed/revival lifecycle.
- [x] Update authoritative damage-taken statistics from accepted cumulative deltas rather than replayed snapshots.
- [x] Give host AI valid remote target bodies and route its native aim/lead calculations to them.
- [x] Keep proxies out of host projectile damage collisions so client-owned collision outcomes remain the authority for that player's native health rules.
- [x] Preserve native decoy/charm overrides and restrict network target selection to the enemy's room.

## Four-Process Acceptance

- [x] Retain outgoing damage, dropped-SPAWN and dropped-hit-ACK regression coverage.
- [x] Host fires real bank projectiles toward each player with GodMode off; gun-fired enemy attack coverage remains follow-up.
- [x] Every client renders the projectile, receives native armor/health damage and converges to shared vitals/statistics.
- [x] Repeat a contact/report under packet loss and prove no duplicate damage-taken totals.
- [x] Capture nonblank projectile screenshots and state evidence.
- [x] Verify scope cleanup across the next floor, restored configuration, unchanged real saves and owned-process cleanup.

Final v0.6.26 evidence: 144/144 engine checks; direct run
`20260906-181216-988` and 80 +/-20ms one-way/3% loss run
`20260906-181754-234`, host 106/106 and each client 100/100. These are
controlled attack scenarios, not full playable-run acceptance.

## Still Required Afterwards

- Non-projectile beams/area hazards and any unsupported projectile descriptors.
- Full downed/death/revival/team-wipe lifecycle.
- Broader effects/companion attribution, stable rejoin identities and lossy/WAN acceptance.
- Branch voting, equipment transfers and the final per-player results UI.
