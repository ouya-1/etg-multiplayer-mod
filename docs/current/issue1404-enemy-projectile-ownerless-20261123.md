# Enemy Projectile Owner Capture

Issue [#1404](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/1404), PR [#1405](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/1405). Baseline `origin/main` `a101ab4f` (compat335/wire255). Scope is ownerless ordinary enemy projectiles whose existing bank/current-gun description resolves; the full enemy synchronization review remains open.

## Finding

The Wiki enemy index includes Wizard/Wizbang, and its landing-function map lists `WizardSpinShootBehavior::ContinuousUpdate`. Read-only inspection of the installed `enemies_base_001` asset binds `WizardRed` GUID `c4fba8def15e47b297865b18e36cbef8`: serialized `Spin Shoot` config has six rounds and the default bank resource `8x8_enemy_projectile_dark`.

In `decompiled/WizardSpinShootBehavior.cs`, `ContinuousUpdate` obtains that bank entry, calls `SpawnManager.SpawnProjectile`, and assigns `Shooter`, not `Owner`. `Projectile.Shooter` only writes its shooter reference and collision exception. The active-host sweep can see active projectiles, but `CaptureEnemyProjectile` previously required `Owner as AIActor` before resolving either the actor bank or current gun, so it dropped this valid registered enemy shot.

The Wiki page for `AIShooter::ShootAtTarget(ProjectileModule,...)` says it sets Owner; the current decompiled method sets Shooter and invokes `PostProcessProjectile` without assigning Owner. Source is the behavior authority here. The inspected Gatling Gull walk/fan behaviors use `ShootInDirection`, which sets Owner; this patch does not claim to cover an unresolved volley-only template route.

## Change And Verification

`CaptureEnemyProjectile` now falls back to `projectile.Shooter.aiActor` only when `Owner` is null. Existing active-enemy lookup, companion rejection, player-shot channel exclusion, and bank/gun template resolution remain in place. No wire or compatibility revision changes.

`tests/test_player_shot_variant_catalog.ps1 -BaselineRevision a101ab4f` extracts the production capture method. Current-main control: 99 checks, exactly the two new ownerless bank/gun cases fail. Candidate: 99/0. Historical `4af56f5e` control remains available: candidate 99/0; its 98-check baseline has 46 failures, including old failures and both new cases, which remain unchanged.

`tools/build_review_candidate.ps1 -Target Product -SourceDirectory <worktree>/src`: 551 C# sources, 63 PNGs, 18 references, 0 errors, 101 warnings. The private output retained only `result.json`; no DLL was retained. `tests/test_forge_hammer_static.py` separately ran 6 tests and failed 2 exact-string assertions in unchanged Forge Hammer/trap code; this adjacent static suite is not changed here.

No game, Steam, native, or pixel test ran. No WINDOW was used; N/T is not applicable. The test runners removed generated source/executables and retained only logs/results in their explicit TEMP directories; the private build output retained only its result file. Reparse/owner/active-process checks found no generated consumer remaining. CodeGraph was unavailable in the isolated tree, so no index was created.

## Remaining Scope

The WizardRed capture path is one confirmed enemy-sync defect, not full enemy coverage. Continue comparing the Wiki enemy and landing-function maps against all current enemy projectile producers and consumers; preserve unresolved projectile families and native gaps separately. PR #1405 is open and #1404 remains open until merge; native acceptance is unverified.
