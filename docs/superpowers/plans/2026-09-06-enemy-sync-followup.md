# Enemy Sync Follow-up Implementation Plan

> **For agentic workers:** Use superpowers:executing-plans to implement this existing PROJECT_STATUS.md continuation task-by-task. Check off steps only after verification.

**Goal:** Restore the enemy cleanup claimed by the status document, diagnose duplicate guns, and implement the already planned client tether.

**Architecture:** Keep the existing single-file Unity/BepInEx plugin and host-authoritative UDP protocol. Use the game's own warp API and disable unwanted renderers without destroying behavior components during generation. Test the actual plugin and prefabs inside Unity with a temporary opt-in test plugin.

**Tech Stack:** C# 5, Unity 2017 legacy CLR, BepInEx 5, Harmony, PowerShell.

## Baseline

- The real project is `multiplayer_mod`, not `multiplayer/_mod`.
- Source, deployed DLL and latest logs are v0.6.16, despite the status document saying v0.6.21.
- There is no Git repository or CodeGraph index. Work in place, preserve previous source/DLL before deployment, and do not create a repository.
- `HandlePacket` rejects every datagram shorter than 24 bytes. A one-enemy snapshot is 20 bytes; a one-enemy removal is 10 bytes.
- `TickEnemyGhosts` never expires entries, including those without a first snapshot.
- `AIActor.Awake` calls `AIShooter.Initialize`, which creates a gun. Inspect real prefab children before deciding what to hide.
- No game processes were running at initial inspection.

## Task 1: Reproduce in Unity

Files: `tests/RuntimeSmokeTests.cs`, `tests/run_runtime_smoke.ps1`.
（⚠️ 2026-09-21 追注：该 runner 自该日起废弃、`RuntimeSmokeTests.cs` 已无 runner 编译；见 `tests/runtime-smoke-status.md`。下文 `[x]` 记录的是当时的真实历史，保留不改。）

- [x] Inspect source, prior logs, build script and relevant decompiled game APIs.
- [x] Write an opt-in runtime test plugin with assertions for short snapshots/removals, expiry, complete packet validation, authoritative sender and tether thresholds.
- [x] Run `powershell -NoProfile -File multiplayer_mod/tests/run_runtime_smoke.ps1 -Baseline`. First run: 4/10 checks pass; six expected failures.（历史记录；该命令 2026-09-21 起已不可用）
- [x] Confirm failures represent the missing behavior and inspect the real enemy tree. Expanded baseline: 3/12 pass, nine expected failures. The script preserves old logs and removes only its own temporary plugin.

## Task 2: Restore Enemy Sync

File: `src/EtgMultiplayerMod.cs`.

- [x] Validate the full message-specific payload before applying any entry; reject truncated packets atomically.
- [x] Accept the existing compact world packets; only accept client world state from `manualPeer`.
- [x] Record dummy creation time and expire dummies after 3 seconds without their first or subsequent snapshot.
- [x] Include destroyed host actors in REMOVE, instead of silently dropping them from the registry.
- [x] Log bounded one-shot dummy hierarchy details. Baseline shows exactly one gun in a Bullet Kin dummy and no SecondaryHand. Local generation leaves three renderers visible; hiding all of them makes the same test pass while the dummy keeps its gun.
- [x] Keep the old wire sizes and avoid component destruction in the generation path. Intermediate engine run: 12/13 pass, with only the not-yet-implemented tether failing.

## Task 3: Implement Tether

File: `src/EtgMultiplayerMod.cs`.

- [x] Add `ShouldTetherToHost(Vector2 local, Vector2 host, float positionAge, float cooldown)`.
- [x] Test strict distance >12, fresh host position, finite coordinates and cooldown.
- [x] Call the tether only for an assigned client in an active session outside the foyer/loading/death/transition states.
- [x] Use `PlayerController.WarpToPoint(target, false, true)` after checking a valid dungeon destination; do not assign the transform directly.
- [x] Clear cached host position when following floors, and prevent old-floor coordinates from triggering a warp. Use the two reserved player packet bytes for floor identity and omit positions while loading.

## Task 4: Verify and Record

Files: `build_and_run.ps1`, `PROJECT_STATUS.md`, `README.md`.

- [x] Add explicit build-only/deploy-only modes so verification does not erase logs or launch unwanted games.
- [x] Compile with the game's `mscorlib.dll`; deploy only after successful compilation.
- [x] Run the runtime tests again and inspect the fresh game/player logs for failures. Final rerun: 38/38, no exception/test-failure entries; a character-selection `select_idle`/null clip diagnostic is recorded for visual follow-up.
- [x] Confirm the test process exited, temporary test plugin was removed, and deployed DLL matches the built DLL. SHA256: `675C655136BE21FF57A56629576F7DCAC0493D89B2E4DBEEA28C3E16F5EA6A14`. Config restored byte-for-byte; BuildOnly also verified not to modify the deployed DLL.
- [x] Update the version/status accurately, separating automated checks from human visual/two-instance acceptance.

Verification checkpoints: new DLL 38/38, including a real player warp and a UDP loopback REMOVE. Expanded old-DLL comparison: 6/21, 15 expected failures; unsupported feature branches stop early. The test harness now selects a foyer character through the original game API, redirects saves before initialization, verifies real save hashes, and restores the network configuration.

Out of scope: destructibles, bullet patterns, damage arbitration, revival, global network reliability redesign and four-player acceptance.
