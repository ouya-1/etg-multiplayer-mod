# Next ordinary-shot increment: native owner transfer retires the old player shot

**Status:** concrete current-product defect reproduced; corrected source copy, executable counterexample, matched after result, and compiled mutants are ready for coordinator review. **Nothing has been applied to shared product files, deployed, or accepted as native/full-scope completion.**

Task `task_55dfe118d6d8`, dispatch `ctx_99d19cd7c373`, worker `term_b107140c-c84a-408b-b446-6aef309e348b`.

Sole writable/evidence directory (all short evidence paths below are relative to this directory):

`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\sync-implementation-20261009-084000\pi-shot-next-20261011-190935-083`

Product paths below are relative to `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`.

## Executive result

An ordinary projectile that was correctly captured as the local player's shot can subsequently be caught by the native `WizardSpinShootBehavior.OnTriggerCollision` path without destruction. That real native path changes `Owner`, `Shooter`, damage/collision settings and its enemy-bullet presentation; current `UpdatePlayerShotProductionEntry` nevertheless keeps sampling the same object under the original player's ID and original gun resource descriptor. The receiver keeps the obsolete player visual, and reacquiring the same object reuses the old ID instead of starting a fresh player-shot life.

This is **post-capture native owner loss**, not the already-tested rejection of foreign owners at initial capture, the prior capture/resource callback fences, allocator wrap, or cross-floor lease fixes. The existing production 74 checks still pass on the failing current product. The matched expanded executable produces **95 checks / 15 failures before** and **95 / 0 after**, with byte-identical fixtures and only `EtgMultiplayerPlayerShotProduction.cs` changed. Eight distinct source variants compile and are killed by named runtime assertions.

The source freeze is bound, file-for-file across all 287 sources, to the supplied current DLL **E56190E175BC519061DBAAE92A676588A78CFA72910E562F26785E15AD42E457** and `build-checkpoint-world-reload-20261011-1740/result.json`. This is not a counterexample against an obsolete pre-fix snapshot.

## Exact mechanism and source chain

| Stage | Actual product/reference path | Identity and observed behavior |
|---|---|---|
| Initial ordinary-shot admission | `src/EtgMultiplayerPlayerShots.cs:275` `CaptureLocalPlayerShot`, then `CapturePlayerShotNative` | Initial owner is the exact primary/local player; capture and callback fences succeed. A nonzero shot ID and gun `kind/template/module/variant` are captured. |
| Native owner change | `decompiled/WizardSpinShootBehavior.cs:100` `OnTriggerCollision` | In the native Spawn/Prefire catch branch, a caught player projectile becomes owned by `m_aiActor` without an `OnDestruction` event. The exact method body is projected, not rewritten. |
| Incorrect continuing production | `src/EtgMultiplayerPlayerShotProduction.cs:419` `UpdatePlayerShotProductionEntry` | Current code verifies production context and active/sprite state but does not recheck the projectile's live `Owner` against the captured `context.player`. |
| Foreign sampling under stale resource identity | `src/EtgMultiplayerPlayerShots.cs:394` `ReadLocalPlayerShot`, then `BuildPlayerShotPacket` | Pose, frame index, scale and color are reread from the transferred object. Its original gun descriptor and player lease remain attached. |
| Transport | `BuildPlayerShotProductionBatch`, actual reliable/envelope and transport-policy source | The actual producer emits its normal shot packet through admitted fixture SDK endpoints. SDK outcome, loss and delivery are explicit fixture controls; this is not a real network run. |
| Consumer | Actual `HandlePlayerShots`, `HandlePlayerShotEnds`, `TickTeammateShots` and visual cleanup code in the complete compiled shot files | Wire owner, floor and binding remain valid, so no receiver admission fence can infer that this particular native object changed owners. The obsolete player visual survives until a correct terminal is sent. |
| Cleanup/reuse | `EndPlayerShotProduction` and player-shot dictionaries/terminal latch | The fix retires only that local capture, keeps its terminal reservation for the original admitted targets, and removes the exact old object-to-shot association. A later valid local capture receives a fresh wire ID. |

The unchanged 20-byte shot header contains owner slot, protocol, nonzero 32-bit sequence, floor and nonzero origin binding. Session/epoch/lifetime, exact peer, host/role and recovery fences remain in the surrounding product owner/transport contexts. The receiver key `PlayerShotKey(slot, id)` is meaningful only within its `PlayerShotOwnerLease`; the proposal does not substitute slot equality for exact owner/connection identity.

Related reviewed owner interaction: `src/EtgMultiplayerProjectiles.cs:528` `CaptureEnemyProjectile`, `:610` vicinity `WatchProjectile`/`OnNetworkProjectileDestroyed`, and `:661` vicinity `TickProjectileSync`. The enemy channel has its own AI-owner/template lookup and periodic scan. It must not be inferred from this player-channel proof that every transferred native enemy resource is resolved or that cross-channel rendered handoff has been accepted.

## Executable before/after evidence

`run-owner-transition.ps1` compiles **six complete current product files**, with no rewritten product method:

- `EtgMultiplayerPlayerShots.cs`
- `EtgMultiplayerPlayerShotLease.cs`
- `EtgMultiplayerPlayerShotProduction.cs`
- `EtgMultiplayerProtocol.cs`
- `EtgMultiplayerReliableStream.cs`
- `EtgMultiplayerTransportPolicy.cs`

It also compiles the exact Roslyn-selected `WizardSpinShootBehavior.OnTriggerCollision` source span. Both source and generated span, parser DLL hashes, offsets and exact equality checks are retained in each run's `native-span.json`. Compiler commands, compiler hash, source/fixture/library snapshots, generated native projection, binaries, raw compiler/test logs and result identities are retained.

**Explicit unavoidable fixtures:** Unity/tk2d objects and destruction, clock, resource database and DTO dependencies, native collision input/state, effect APIs, identity registry/admission and SDK/network delivery. Fixture gun 38, enemy collection and sprite index 6 are controlled resource values, not claims about an observed native game weapon or rendered asset. The native catch method's state-machine setup and actual resource/effect APIs are not executed in Unity. The actual shot producer, packet builders, envelope codec, receiver and managed cleanup paths are compiled product code.

Raw current failure, `before-02/test.log`:

```text
PLAYER-SHOT-PRODUCTION checks=74 failures=0 native=fixture harmony=0 unity=0
TRACE before-first-flush id=1 nativeOwner=AIActor localContains=True frames=1 oldFrame=True oldEnd=False nativeCollection=native-fixture-enemy-collection
TRACE emitted target=101 slot=0 binding=10 id=1 template=38 sprite=6 x=91
FAIL owner-native-catch-before-first-flush :: InvalidOperationException: Foreign native life was sampled and emitted under the old player id before first flush.
TRACE receiver key=1 retained=True oldVisualDestroyed=False visualSprite=6 visualCollection=fixture-collection
FAIL owner-native-catch-receiver-retirement :: InvalidOperationException: Receiver kept the old gun sprite and applied the AI-owned resource frame instead of retiring its player lease.
TRACE reacquisition old=1 new=1
PLAYER-SHOT-OWNER checks=95 failures=15 productRevision=131 nativeOwnerStimulus=verbatim-projection unity=fixture
```

Matched proposed result, `after-02/test.log`:

```text
TRACE before-first-flush id=1 nativeOwner=AIActor localContains=False frames=0 oldFrame=False oldEnd=True nativeCollection=native-fixture-enemy-collection
TRACE receiver key=1 retained=False oldVisualDestroyed=True visualSprite=1 visualCollection=fixture-collection
TRACE reacquisition old=1 new=2
TRACE end-latch old=1 new=2 oldEnded=True
PLAYER-SHOT-OWNER checks=95 failures=0 productRevision=131 nativeOwnerStimulus=verbatim-projection unity=fixture
```

Both compilations exit 0. Current execution exits **1**, proposed execution exits **0**. Current failure is retained as failure, not waived or relabeled as passing synchronization. `verification-final.json` confirms the sole differing matched input is the production source file; fixtures, native reference and other product inputs are identical. The 95 comprise the existing 74 production cases plus 21 owner/interaction cases, not 95 semantic mechanisms.

### Native path identity, not native execution

`native-original-binding.json` additionally binds the frozen native source to the current decompiled reference and exports the current game's method IL without executing the game assembly. Its 132 instructions include:

```text
IL_0080: isinst PlayerController
IL_00bc: callvirt System.Void Projectile::set_Shooter(SpeculativeRigidbody)
IL_00c8: callvirt System.Void Projectile::set_Owner(GameActor)
IL_015b: callvirt System.Void Projectile::MakeLookLikeEnemyBullet(System.Boolean)
IL_0161: callvirt System.Void Projectile::RemovePlayerOnlyModifiers()
```

Current game `Assembly-CSharp.dll` SHA256: `C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3`.
Frozen native source SHA256: `D7030994B97E2E9F3BAF2D3CE3C0BC5990FE0C14D16DAFF9C8563C4C9C13309F`.
Raw IL SHA256: `A0C7E94815EB1ECD8B89EA1875C491C4D6E8E2D7118907736EE8CA22B954AFBC`.
This establishes actual native method identity and relevant calls; it is not complete IL-to-source equivalence, native rendering, or gameplay acceptance.

## Proposal: one product file, no protocol change

Proposed source: `proposed-source/EtgMultiplayerPlayerShotProduction.cs`.
Patch: `player-shot-owner-transfer.patch` (only `src/EtgMultiplayerPlayerShotProduction.cs`).

1. Before rereading a live local production object, require its current owner to remain `entry.context.player`.
2. For a transferred owner, call the managed helper `RetireLocalPlayerShotWithoutReplay(PlayerShotProductionEntry entry, float now)` and do not sample that object's new pose/resource.
3. Use the existing end-production mechanism, set the local/production/pending terminal deadlines to now, and remove only the exact matching `localPlayerShots` association. Unlike normal short-lived shot destruction, there is no stale birth replay for owner loss.
4. Keep the existing producer reservation and original target identities until mandatory terminal work drains or its actual context retires. Existing SDK backpressure/retry and send-budget rules remain unchanged.
5. Share this already-existing invalid-frame retirement behavior with the new owner-loss branch, retaining an entry-current fence before mutation.

The helper does not set `Owner`, `Shooter`, damage, collision flags, native resources, readiness, AI state or authority. A compiled mutation that changes the native owner is rejected by native-state-preservation assertions. Normal short-shot replay, other live shots in the batch, foreign-at-capture rejection, resource callback fences, floor retirement and recovery admission controls pass.

`patch-validation.json` records `git apply --check`, actual application **only in a one-file owned scratch directory**, and byte-exact reconstruction of the proposed source. That disposable scratch file was deleted after hash verification; frozen inputs, proposal, patch and reconstruction record remain. No shared patch application occurred.

## Ten fault classes: exact bounded evidence and limits

| Required fault | Evidence in this increment | Limit retained |
|---|---|---|
| Reorder | `owner-fault-reordered-old-frame-after-end` delivers four delayed old frames after the owner terminal; the actual receiver latch does not recreate the old player visual. | Controlled packet scheduling, not native network timing. |
| Loss | `owner-fault-first-end-lost-retry-cleans-visual` drops first terminal datagrams, then admits an existing production retry and checks visual cleanup. | Bounded loss; not a proof against arbitrary sustained loss. |
| Conflicting duplicates | `owner-fault-conflicting-old-frame-cannot-retarget-new-id` changes old sequence/position and verifies it cannot overwrite the reacquired fresh ID. | Injected conflict at the explicit transport fixture boundary. |
| Sequence wrap | `owner-fault-sequence-wrap-retains-terminal-latch`, plus existing wrap controls. | Managed sequence wrap, no native long-duration session. |
| Expiry | Forty ticks of `WouldBlock` cannot expire an unsent owner terminal or release a foreign pose; legacy queued-age/rewind and expired-birth controls remain passing. | Controlled clock/SDK outcomes. |
| Budget exhaustion | 1024 producer reservations, blocked terminal, denied extra capture, later drain, fresh admission, and at most 12 send attempts per step; legacy capture/fanout/shared relay budgets remain passing. | Existing configured bounds, not native performance profiling. |
| Pooling | Same physical projectile object is transferred and reacquired; new ID differs and the old end latch does not hide the new life. | **Native SpawnManager/PrefabPool lifecycle and a transfer-away-and-back entirely between sampled updates remain unproven.** This is same-object reuse evidence, not full pooling acceptance. |
| Owner loss | Exact native catch projection, null owner, different `PlayerController`, mixed live batch and native state preservation. | Native Unity effects/visuals are fixtures; no game launched. |
| Floor transition | Owner-loss plus changed floor sends no old terminal; existing lease/identity floor retirement controls pass. | Actual multi-client native floor transition remains required. |
| Recovery | Blocked recovery produces no packets; new origin binding does not send old terminal and admits a fresh shot; exact target replacement/seat reuse controls pass. | Controlled identity/admission; real disconnect/reconnect and process recovery remain required. |

No fault class is declared N/A or removed from the inherited scope. These are bounded evidence statements, not terminal mechanism acceptance.

## Compiled guard variants and legacy controls

All eight variants use the same final 95-case executable input set, compile with exit 0 and execute with exit 1. None is counted as killed because of compilation failure.

| Compiled variant | Named required kill | Runtime failures |
|---|---|---:|
| `revert-product-change` | `owner-native-catch-before-first-flush` | 15 |
| `remove-owner-guard` | `owner-native-catch-before-first-flush` | 15 |
| `guard-null-owner-only` | `owner-native-catch-receiver-retirement` | 14 |
| `guard-player-type-only` | `owner-other-player-is-not-same-local-owner` | 1 |
| `allow-old-birth-replay` | `owner-native-catch-before-first-flush` | 13 |
| `keep-old-object-capture-v2` | `owner-reacquired-object-has-fresh-id` | 8 |
| `expire-unsent-terminal` | `owner-fault-long-sdk-backpressure-keeps-terminal-not-pose` | 2 |
| `touch-native-owner` | `owner-native-catch-before-first-flush` / native-state preservation | 3 |

Descriptors, exact changes, compiled-source hashes, required kills, result hashes and raw logs: `mutant-results.json`, `mutant-results-remaining.json`, and corresponding `mutant-*` directories. These are variants of this bounded contract, not eight new mechanisms.

Controls on the proposed source:

- Unmodified shared `tests/test_player_shot_production.ps1`: **74 / 0**, `expectedFailure=False`, outputs only in `production-standalone-control`. The legacy harness reports fixture codec revision 241; it is retained as a legacy regression control, not used as protocol-131 evidence. The new matched executable explicitly asserts `WireProtocol.Revision == 131` and uses that revision.
- Shared `tests/test_player_shot_lease.ps1 -IdentityProbe`: **80 / 0**, outputs only in `lease-identity-control`.
- Reliable identity/lifecycle suite with `-ExpectedProtocol 131 -Lifecycle`: **245 / 0**, `reliable-identity-proposal-lifecycle-20261011-195508-020`. The earlier default 165-check control is retained separately. `run-reliable-control.ps1` is an owned copy with only output/fixture-location relocation; `reliable-control-relocation.json` records those exact replacements. Shared script, fixture assertions and product projections were not edited.
- Complete proposed mod: **287 source files / 17 actual game-and-BepInEx references**, C# 5 full DLL compile succeeds in `full-build-proposal`. This is compilation only; no native or Harmony execution.

## Identities and replay

SHA256 identities (complete input-level descriptors are in the referenced JSON):

| Artifact | SHA256 |
|---|---|
| Current production source | `1564E3BF51F51D5C4AAC75D28020DD7142CEADD17DCB0BF93D5D2C3E0F5BDB30` |
| Proposed production source | `1C918DB6A7947B713ECDBB8CC1C9BF37FDADA17F093C958C113B5E58F820F73C` |
| Proposed full DLL | `647248DA34943B52487C872DB450BC2E6F14638465D603BFAA1DDF28CA9C7462` |
| Compiler `C:\WINDOWS\Microsoft.NET\Framework64\v4.0.30319\csc.exe` | `46809206887326D2D24DB1EFF1F3064DE972C3451ABE766B49111450A5E08E00` |
| `freeze.json` | `D80FA6E4AA5232ACB4CAA2D216646B45E430DBD30F9754E7409C0480F352D2EF` |
| `before-02/inputs.json` | `24F3B0A0C4D6FCBA18B4652F2D8BA43C5A56A2EE2A5198A7137F997DE32F19FC` |
| `after-02/inputs.json` | `7137066371C82B5562E495AB0C4F617106C6A7996572B86015401DF3170A0E6B` |
| `before-02/test.log` | `BAEEEEAFF6770AAA0600E5B0CBA8B6B520D860CBAD6F22B1FA06DF9C43A99493` |
| `after-02/test.log` | `6408D067E3ABFD39F4F94AB2743C72F60A2135627EDF4ABF419CE4BE41D3369F` |
| `player-shot-owner-transfer.patch` | `8824575D79EB7E0B01F7875C11C29B06F8AD9488BBBF29C6D1ADD97E86EDB8E3` |
| `verification-final.json` | `AA4E32E5CC3C7502BC67FC1E747304E8E6F3B4D6AD3A1C8E86F4D2223578E4F5` |

For a fresh bounded replay, save an owned PowerShell script with the following content and run it with the verified PowerShell 7 executable and `-NoProfile`. Use new run names; existing evidence is deliberately non-overwritable.

```powershell
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$owned = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\sync-implementation-20261009-084000\pi-shot-next-20261011-190935-083'
& $pwsh -NoProfile -File (Join-Path $owned 'run-owner-transition.ps1') -Source (Join-Path $owned 'current-source') -RunName 'replay-before-unique'
$beforeExit = $LASTEXITCODE # The current defect MUST remain exit 1, with 95 checks and 15 failures.
& $pwsh -NoProfile -File (Join-Path $owned 'run-owner-transition.ps1') -Source (Join-Path $owned 'proposed-source') -RunName 'replay-after-unique'
$afterExit = $LASTEXITCODE # Proposed execution must be exit 0, with 95 checks and zero failures.
```

Both retained `before-02/player-shot-owner-transition.exe` and `after-02/player-shot-owner-transition.exe` are also executable without recompilation. Invocation parameters, input/compiler identities and exact source boundaries are recorded, not inferred from terminal output alone.

## Retained failures, ownership and remaining work

- Earlier `before-01`/`after-01` and all raw final-pair failures remain. No original failed audit, historical manifest, protection/provenance decision or current checkpoint was edited.
- `run-mutants.ps1` generated five valid compiled kills, then refused an ambiguous literal while generating `keep-old-object-capture`; its generation-only incomplete directory is retained and is **not** counted as a kill. `run-mutants-remaining.ps1` uses exact Roslyn method scope for the three remaining valid variants.
- `current-source-binding.json` records an earlier failed comparison against historical `build-recovery-layout-receipt` (DLL FD8A05B7...). It was not rewritten. `verification-final.json` uses the exact supplied E56190E... current product receipt and verifies all 287 files with zero shared drift.
- Only this one new owned directory was written. Shared `src`, `tests`, `tools`, existing audits, formal plugins, config and saves were not modified. No game, deployment, images, other workers or unrelated process/cleanup actions were used. The sole disposable one-file patch scratch was removed with its retained-byte/hash/reconstruction map in `patch-validation.json`; failed/incomplete evidence remains.
- No further identity-announcement/registry bug is asserted from reading `src/EtgMultiplayerIdentityAnnouncements.cs` and `src/EtgMultiplayerIdentity.cs`; exact owner and peer fences remain unchanged. Their existing controls are evidence for their declared scope, not a proof of completeness.
- **Coordinator work remains:** independent review, shared integration after the V47 freeze, full integration/audit gates, and authorized native multi-client owner-transfer/resource/AI-channel handoff, pooled lifecycle, floor/reconnect verification. The next increment is not a whole-goal endpoint. All player-visible synchronization, including mechanisms beyond the initial eight groups and unproven native ten-fault behavior, remains required; no difficult mechanism is excluded or promoted to accepted status by this report.
