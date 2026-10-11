# Boss Rush candidate, 2026-10-06

## Status

Unified entry is `tests/run_real_play_probe.ps1 -FullRun -FullRunRoute BossRush -FloorCount 5`.
Compile and offline validation pass. Native entry, payment, all-boss progression and
visual parity are NOT yet verified. No task is closed by this candidate.
Water acceptance and the user's loading closure remain closed.

Product SHA256: `4296895473FB509E5A899E085F77ADD278E537FDCB3B71C7A2728A267754363B`.
Installed product remains `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
No deployment. FullRun's reviewed-product gate is retained.

## Incremental Review

Compared against all 1248 inputs of `build/floor-network-batch-20261006-160041-211`.
The prior logger delta is separately documented in `floor-loading-closure-20261006.md`.
Boss Rush adds `src/BossRushRoutes.cs`, `src/EtgMultiplayerBossRushFloors.cs`
and `src/EtgMultiplayerFoyerBossRush.cs`. Reviewed changes to existing product files:
`EtgMultiplayerCheckpointTransfer`, `EtgMultiplayerFloors`, `EtgMultiplayerFoyerGate`,
`EtgMultiplayerFoyerLobby`, `EtgMultiplayerHostCheckpointState`,
`EtgMultiplayerHostContinuation`, `EtgMultiplayerMod`, `EtgMultiplayerProtocol`,
`EtgMultiplayerRecoveryState`, `EtgMultiplayerRestart` (all under `src/`, `.cs`).

Floor byte 27 carries mode 0/2/3; only canonical native flow/prefab/scene triples
are accepted. Same-scene ordinary generation is not Boss Rush readiness.
Native flow loading, client following, checkpoint capture/timeout and continuation
share the destination adapter. Wire revision is 105, host recovery format 10;
client journal format remains 10. Old incompatible framing is rejected.
Normal Boss Rush quick restart uses native options; Super Boss Rush restart is
not verified and is not an exposed unified fixture route.

The foyer gate observes payment and physical membership, freezes the native
shortcut selection through preparation, then permits the original collision
callback. It does not pay, depart or load on behalf of the native controller.
The fixture walks pressure plates, speaks through native input, boards with the
party, traverses every generated boss room, and waits for native victory.
No direct loader, warp, forced death, forced door, ready or victory call is added.

## Offline Evidence

All entries below are offline, not Unity or installed-Harmony execution.

| Evidence under `build/` | Result |
| --- | --- |
| `bossrush-floors-20261006-165840-490` | 207 checks, 16 mutants; old same-scene readiness counterexample |
| `npc-contributions-20261006-165840-538` | 173 checks, 25 mutants; actual checkpoint codec/version |
| `foyer-bossrush-20261006-171151-989` | 135 checks, 13 mutants; native collision plus prepare/cancel |
| `heartbeat-pose-20261006-171052-699` | 92 checks, 2 mutants; ordinary foyer path |
| `bossrush-native-il-20261006-171152-017` | 47 actual native/product IL checks |
| `npc-native-il-20261006-170029-235` | 174 checks |
| `next-round/v01-recovery-20261006-170741-806-875d439e` | 144 checks |
| `next-round/r2-contracts-20261006-172805-779` | 11 old counterexamples, 11 current contracts |
| `fullrun-coverage-test-20261006-172530-555` | 45 focused Boss Rush checks, 5 mutants |
| `bossrush-probe-20261006-173451-400` | 58 checks, 9 mutants; actual fixture validator/capture predicate and IL |
| `real-play-20261006-173430-558` | Full fixture COMPILE_ONLY, launched 0; not yet route-specific identity verification |
| `real-play-20261006-173842-055` | BossRush/Direct, 5 worlds, full planned parameters; COMPILE_ONLY, launched 0 |

The route-specific compile records fixture SHA256
`7D3A6D8C22CD6F6296EA04D6412CF1CAC2BDD36B87200BFA73E92C3BF65B4DA0`.
The updated goal audit passes 121 checks with the same 83 IDs and 16 closed tasks.
All 15 PowerShell examples in the updated manual parse successfully.

## Capture And Review

Per peer and boss room: one request per UTC second, plus phase changes, at least
250ms apart, at most 240 requests. Native intros remain intact. Compare the same
world, room/base, entity and stage using `bossrush-frames.jsonl`, actual
`captures/*.json` captured time/request age, and associated enemy/projectile samples.
Request time alone is not image-frame time; capture delay is not proof of desync.

Per user request, inspect batches during the run and promptly delete reviewed
ordinary burst PNGs. Keep a small set of defect comparison images, the metadata,
logs and findings; record retained/deleted image identities. Do not delete inputs,
saves or unrelated user images. Missing/deleted pixels must not later be claimed
as inspectable visual acceptance evidence.

First frozen native scenario is BossRush/Direct with the existing reviewed save,
seed 892748981, 2 peers, explicit PrimaryDisplay, room camera, glcore/single,
product clock, window capture, generation trace and performance counters.
This is neither default-backend performance nor real-public-network acceptance.

## Round 68 And Fresh-Client Correction

`build/real-play-20261006-174009-772` ended FAIL in the foyer, before any boss.
Host `unlocked=True choices=5`; fresh client `unlocked=False choices=0`.
The fixture incorrectly required the host's shortcut unlock on every peer:
`BOSSRUSH requires a naturally unlocked host-save shortcut`.
This is an entry-fixture counterexample, not observed boss desynchronization.
The original freeze is `build/bossrush-batch-20261006-173947-616`
(1262 source inputs, 70 save inputs); product identity above is unchanged.

Only the host now checks unlocks and physically rotates its selector. Fresh
clients still navigate and assemble on the native platform, without unlocking,
paying or selecting anything locally. Product native-payment/party gates remain.
`build/real-play-20261006-174437-732` is BossRush COMPILE_ONLY, launched 0.
`build/bossrush-probe-20261006-174450-857` passes 69 checks and 11 mutants,
including locked-host rejection and fresh/unlocked clients B/C/D. This is offline.

Round 68 disposed all four owned game/capture processes without errors; all five
formal files remained unchanged. Save audit: changed 0, missing 8, added 4,
metadata changed 3 (Analytics), preserving `FORMAL_SAVE_MISSING`,
`SAVE_FILE_SET_CHANGED`, `FORMAL_SAVE_METADATA_CHANGED`; not isolation proof.
There were no PNGs to inspect/delete. Runtime exception query completed with 0
lines. No floor-ready frames means no gameplay-performance sample. Startup
p95/p99: A 38.84/275.85ms, B 428.31/2084.50ms; maxima 2371.86/2084.50ms;
frames over 50/100ms: A 75/51, B 7/5. Full modes and metrics remain in
`experience-20261006-174127-024/report.md` under the run. No task acceptance.

## Round 69 And Native Room Entrance

`build/real-play-20261006-174618-874` ended FAIL with
`BOSSRUSH foyer walk below rotator`. Both peers passed the corrected unlock check.
The fixture queried a path from the main foyer directly to `(98.9,22.5)` in the
separate elevator room. Native paths reported `complete=False`; the host reached
approximately `(64.5,22.5)` and stopped at the main room's right wall.
This does not demonstrate a boss or product navigation defect.

The fixture now identifies the reachable `WarpPointHandler` whose native paired
receiver is in the elevator room, and walks through its trigger. It does not
invoke `WarpToPoint`, assign targets, call the trigger handler or start its warp
coroutine. Native room arrival and input restoration are required before selector
navigation. `build/real-play-20261006-175712-418` is COMPILE_ONLY, launched 0;
`build/bossrush-probe-20261006-175750-168` passes 74 checks/11 mutants.
New entrance wiring checks inspect compiled fixture calls, not Unity execution.

The run used freeze `build/bossrush-batch-20261006-174547-199` and fixture
`F0B80686D8B0326CC35ACC08D3232B0415F9E6417B97910260A6C3A27EABF9E1`.
Source hashes were checked before launch; the extra save-manifest verification
initially used the wrong filename and was nonterminating. The existing freeze
helper had verified inputs; the additional `save-input-manifest.json` check
verified all 70 source/snapshot pairs after launch. This timing is not a new
prelaunch verification claim.

All four owned processes disposed without errors; five formal files unchanged.
Save audit changed 0/missing 4/added 8/metadata changed 3, preserving the same
three audit failure labels as round 68. No native floor-ready or boss samples.
Full report: `experience-20261006-174815-775/report.md` under the run.
Startup A/B p95 16.03/12.29ms, p99 81.05/34.94ms, maxima 2134.59/2067.39ms;
over 50/100ms A 102/53, B 19/5. RTT p50/p95/max A 96/150/150ms,
B 107/107/107ms; receive budget cumulative peaks 1/4, kernel bytes 327/2020.
Runtime exception query completed with 0 lines. Not gameplay performance.

Inspected A obstacle images 1 and 8 and B image 8. Retained only A/B image 8 as
entry-failure evidence, not synchronized visual acceptance. Deleted 14 other
PNGs, including unreviewed images without claiming their inspection.
`screenshot-cleanup.json` records all 16 identities, hashes and actions.

## Round 70 And Trigger Geometry

`build/real-play-20261006-180158-618` ended FAIL with
`BOSSRUSH walking through native room entrance`. The fixture found native
`Foyer_Archway_Lower_Right` paired to `Gungeon_Foyer_ElevatorMan`, but navigated to
the body's center `(51.3,39.4)` and did not transfer. No Boss or native floor
entered; no PNGs generated. This is not Boss desynchronization evidence.
Freeze `build/bossrush-batch-20261006-180127-407` verified all 1262 source and
70 save source/snapshot pairs before launch. Fixture hash
`423D40C8820E65B9079D3DEC4B4DFE955BF5A7EF158BDB8876D4D1AED491927B`.

The next fixture uses enabled, player-compatible trigger geometry, not the
primary/body collider center, and compensates the player collider offset.
It records collider geometry and five-second bounded wait diagnostics; one
near-entry screenshot is requested if waiting persists. No collision geometry,
native callback, target pairing or player position is modified.
`build/real-play-20261006-180849-406` is COMPILE_ONLY/launched 0;
`build/bossrush-probe-20261006-180907-635` passes 80 checks/16 mutants,
including primary-vs-trigger, disabled/incompatible collider and offset cases.
This correction still requires native execution.

All four owned processes disposed without errors, formal five files unchanged.
Save changed 0/missing 8/added 12/metadata changed 3; the three audit failure
labels remain. Full experience: `experience-20261006-180356-002/report.md`.
Startup A/B p95 11.76/12.06ms, p99 50.05/31.10ms, maxima 2122.18/2076.30ms,
over 50/100ms A 70/48, B 17/5. RTT A 97/437/437ms, B 109/109/109ms;
kernel receive peaks 253/2377 bytes, receive-budget cumulative peaks 1/3.
Runtime exception query completed with 0 lines. No post-floor-ready performance
or strengthened-action samples; no performance or visual acceptance.

## Round 71 And User-Supplied Save

`build/real-play-20261006-181047-346` ended FAIL: the corrected native trigger
worked for A, reaching the elevator room at 50.44s. B's fresh save left
`Foyer_Archway_Lower_Right_Board` active; actual collisions stopped B at its
lower edge. The user confirmed the differing saves and pointed to
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\全解锁存档\SlotA.save`.
No Boss was reached; this is not Boss visual desynchronization.
Fixture hash `0D2E64A3073AFDECE8684F44F0189D3C7DF4D26AAE1411EF974BA7E7379E197B`.

Four owned processes disposed without errors, five formal files unchanged.
Save changed 0/missing 12/added 4/metadata changed 3, preserving
FORMAL_SAVE_MISSING, SAVE_FILE_SET_CHANGED, FORMAL_SAVE_METADATA_CHANGED.
Inspected B obstacle image 8, retained it as the single closed-door receipt,
deleted the other seven unreviewed images without claiming acceptance.
The cleanup manifest preserves hashes/actions. No Boss screenshots existed.

Full experience: `experience-20261006-181245-799/report.md`.
Startup A/B p95 13.70/12.49ms, p99 54.77/36.09ms, maxima 2116.40/2225.99ms;
over 50/100ms A 85/52, B 19/5. No post-floor-ready or strengthened-action
samples. Not gameplay performance acceptance.

The next batch uses the user-supplied save on both peers, SHA256
`828EA95C14B60367BB18EFF46BD532DA1DE260CE277034E1991F9C970D81E8D9`.
Added `ClientSaveDirectory` alongside the existing host option. Explicit role
inputs replace default progression seeding, not options; each source is copied
to a per-role frozen snapshot and runtime with all three hashes checked.
Sources remain untouched. The compile-only result reports both fresh flags
false. This enables the Boss visual diagnostic, not different-progress
foyer compatibility acceptance; that independent scope remains open.
No product changes, flag writes, board removal or direct warp were introduced.
`test_probe_run_rules.ps1` passes 125 checks including actual role-selection
and fallback expressions for A/B/C/D, host/client overrides and FreshHost.
`build/real-play-20261006-182754-044` compiled with no launch; both SlotA copies
match the supplied save. A final manifest-placement adjustment follows that
compile so compile-only runs also retain `explicit-save-inputs.json`.

## Round 72 And Native Payment

`build/real-play-20261006-183005-422` ended FAIL:
`BOSSRUSH native payment conversation`, after both peers entered the native
elevator room using copies of the supplied unlocked save. Freeze
`build/bossrush-batch-20261006-182934-084` verified 1262 source and two save
inputs before launch. Both explicit SlotA receipts match the source hash above;
the source remains unchanged. Fixture hash
`0FA6CD2B6DA992E1C2BF088B4ED41DE635C9FFD7095DDF1692868466EE81ADD7`.
Product and formal plugin hashes are unchanged.

Host selected Boss Rush, then repeatedly started ordinary Sherpa interaction.
Native `ShortcutElevatorController.HandleRushTriggerEntered` instead starts
`announceBossRush` when the player crosses `BossRushTriggerZone`. The fixture
omitted this approach. It now walks through the compatible native trigger,
observes rather than invokes its callback, and releases the observer/movement
on success, exception, timeout or cancellation. Dialogue state, options and
bounded entry/payment images provide evidence for the next native attempt.
It does not set payment valid or send the native announcement event.

`build/real-play-20261006-183755-272` is COMPILE_ONLY/launched 0.
`build/bossrush-probe-20261006-183829-271` passes 133 checks/22 mutants,
including actual coroutine contact filtering, timeout/scene/input guards and
cleanup. This is offline verification, not Unity payment acceptance.

The user authorized skipping payment in the Boss Rush diagnostic after three
failed native-payment attempts. Round 72 counts as attempt 1. Rounds 68-71
failed before payment and do not count. No bypass is enabled yet. A bypass
must be labeled as diagnostic-only, leave native party boarding intact, and
must not count as native-payment acceptance or alter the formal plugin/save.

Four owned processes disposed without errors; five formal files unchanged.
Save changed 0/missing 4/added 4/metadata changed 3, retaining
FORMAL_SAVE_MISSING, SAVE_FILE_SET_CHANGED, FORMAL_SAVE_METADATA_CHANGED.
Deleted both pre-Boss obstacle PNGs; image 2 was inspected, image 1 was not.
`screenshot-cleanup.json` preserves identities, hashes and inspection status.
No Boss images or visual acceptance resulted.

Full experience: `experience-20261006-183313-679/report.md`.
Startup A/B p95 12.86/12.92ms, p99 27.87/13.99ms, maxima 2094.22/2226.15ms;
over 50/100ms A 87/50, B 20/5. RTT p50/p95/max A 106/106/454ms,
B 195/195/195ms; kernel peaks 246/2813 bytes, cumulative receive-budget
peaks 1/4. Fault query completed, runtime exception lines 0. No floor-ready
or strengthened-action samples; no gameplay performance acceptance.

## Rounds 73-74: Payment Exception

`build/real-play-20261006-184000-780` and
`build/real-play-20261006-184406-907` both ended FAIL with
`BOSSRUSH native payment conversation`. These are payment attempts 2 and 3,
after round 72. Both reached the native announcement trigger; the native FSM
reported `Not Enough Minerals` and returned to Idle without payment.
The inspected dialogue images confirm insufficient metacurrency, not a
Boss synchronization defect. All-unlocked saves do not imply funded currency.
R74 fixture: `D7CFDBFD9DB6BBFDF3DB66278B57743CD2902D29CEF61AE1AEECC09DF64B227E`.

Each run disposed four owned processes without errors and left all five
formal files unchanged. Each save audit has changed 0/missing 4/added 4/
metadata changed 3 and retains FORMAL_SAVE_MISSING, SAVE_FILE_SET_CHANGED,
FORMAL_SAVE_METADATA_CHANGED. R73 retains only its inspected insufficient-
currency image; its inspected ordinary timeout image was deleted. R74's
three images were deleted, announcement inspected and two uninspected;
neither deleted nor uninspected images are visual acceptance. Both cleanup
manifests retain filenames, hashes and inspection status.

Experience reports remain in each run. Startup A/B:
- R73 p95 11.56/11.93ms, p99 28.52/12.35ms, maxima 2222.32/2294.89ms;
  over 50/100ms 77/50 and 8/5; RTT 99/99/470 and 187/187/187ms;
  kernel peaks 218/2704 bytes, cumulative receive-budget peaks 1/2.
- R74 p95 11.47/11.89ms, p99 28.41/12.36ms, maxima 2269.42/2265.75ms;
  over 50/100ms 80/53 and 11/5; RTT 97/97/452 and 194/194/194ms;
  kernel peaks 218/2813 bytes, cumulative receive-budget peaks 2/5.
Both fault queries completed with zero runtime exception lines. No floor-ready,
Boss camera or strengthened-action samples; no gameplay performance acceptance.

The user's three-failure condition is now satisfied. Added default-off
`-BossRushSkipPayment`, restricted to FullRun BossRush. Only the host fixture
may set the selected normal Boss Rush elevator's payment validity. Native
selection, party boarding, departure, loading, combat and victory remain
unchanged. No product edit, permanent unlock/currency write or formal deployment.
The run receipt and per-peer payment/entry files label the exception.
Coverage separates diagnostic route completion from native payment, which
must stay UNCOVERED when bypassed.

`build/real-play-20261006-185131-844`: COMPILE_ONLY/launched 0, bypass requested;
fixture `11255EBD71738BDB4FF568A1318977FDEB918113376A6203723AF5B5F7C1CCFA`.
`build/bossrush-probe-20261006-185211-195`: 145 checks/29 mutants.
`build/fullrun-coverage-test-20261006-185132-112`: 51 checks/5 mutants.
`test_probe_run_rules.ps1`: 138 checks. All offline, not Unity acceptance.
The next fresh freeze uses the explicit exception; native-payment acceptance
remains open and no extra native-payment retry is scheduled for this diagnostic.

## Round 75: Native Entry Reached

`build/real-play-20261006-185709-366` used the explicit payment exception.
Both peers recorded DIAGNOSTIC_BYPASS, boarded natively and reached native
floor 1. No direct departure or loader was called by the fixture. This proves
the exception reached its intended entry, not native-payment acceptance.

The run then failed before combat with
`System.Reflection.TargetParameterCountException: parameters do not match signature`
in `RealPlayProbe.Call` / `Run.MoveNext`. The fixture called
`NativeBossRushFloorMatches` with two arguments; the actual product signature
requires three. Added the current `GetLastLoadedLevelDefinition()` argument.
No product change. The compiled old call is rejected by the new actual-DLL
reflection-contract regression; the corrected compiled call passes.
`build/real-play-20261006-190219-798`: COMPILE_ONLY/launched 0.
`build/bossrush-probe-20261006-190255-052`: 149 checks/29 mutants plus the
round-75 arity counterexample, nativeUnityExecution=false.

Four owned processes disposed without errors, five formal files unchanged.
Save audit changed 0/missing 4/added 8/metadata changed 3 retains the three
previous audit failure categories; not isolation acceptance. Four pre-Boss
entry PNGs were deleted, uninspected and not visual acceptance; hashes retained
in screenshot-cleanup.json. No Boss frames were captured.
The per-run experience report records startup/loading A/B p95 17.09/12.05ms,
p99 85.70/17.28ms, maxima 2290.60/2205.55ms, over 50/100ms 95/56 and 19/10;
RTT 107/461/461 and 190/190/190ms, kernel peaks 913/15491 bytes,
cumulative receive-budget peaks 1/6. Fault queries completed, no runtime
exception lines in the product-log scan; the fixture exception above remains
the run failure. No post-ready timing/action or valid Boss-camera samples.

## Round 76: Consecutive-Room Boarding Lock

`build/real-play-20261006-190410-166` used frozen
`build/bossrush-batch-20261006-190350-061`, product
`4296895473FB509E5A899E085F77ADD278E537FDCB3B71C7A2728A267754363B`,
fixture `40E103ABA978DD2DD8B3390A3800033DDEE3B3005E181CF1229153E7A0B8B246`.
Both peers entered the native Boss Rush flow and cleared GatlingGullRoom05.
The second room, BulletBrosRoom01, remained phase 1/mask 3/ack 1 for over
180 seconds. Client input was unlocked and its distance from the assigned
landing increased to 20-34 units. The run ended FAIL:
`PROBE_FAILED B: FAIL combat progression incomplete; FAIL System.TimeoutException: Combat room did not clear BulletBrosRoom01`
through `WalkCombatRoom.MoveNext` and `Start.MoveNext`.

Actual source explains a matching failure path: TickBossAssemblies continues
visiting completed phase-2 rooms. ApplyBossBoarding unconditionally cleared
the shared `etgm-boss-assembly` override, even when localBossBoardingKey was
owned by a newer room. The new source releases the override and resets the key
only when that gate owns it. Arrival distance, identities, native boarding,
acknowledgements, input control, deadlines and intro prerequisites are unchanged.
This is a proven source-level consecutive-room defect and matches R76; the
corrected native sequence remains unverified, and it does not establish the
root cause of every historical Twins report.

`test_boss_boarding_ownership.ps1` extracts the actual ApplyBossBoarding and
BossArrivalMatches methods. R76 frozen source fails
`FAIL: completed room cannot release pending room lock`; the correction passes
97 checks and 7 mutations at `build/boss-boarding-ownership-20261006-193933-686`.
It covers both visitation orders, host/client slots 0-3, three successive rooms,
native-arrival wait, acknowledgement retry, owned release, unrelated input
locks and original admission guards. Adjacent boss doors pass 71 checks /
16 mutations (`build/boss-assembly-doors-20261006-193459-519`); intro selection
passes 23 mutations (`build/boss-intro-selection-20261006-193956-917`).
Native Boss Rush IL passes 47 checks
(`build/bossrush-native-il-20261006-193956-942`). All offline, not Unity proof.

BuildOnly succeeded, NOT-DEPLOYED. Reviewed candidate:
`54D230FE628BA79AF47523D520354BAA598E26FBE2A0F6005F5D2A72778BFA78`.
Compared every frozen product source: only EtgMultiplayerBossAssembly.cs and
the built DLL changed. Source before/after:
`0874505DEFED3A31F5B05EE5D4FD5BE3AEBAAAA000408E88B71818AE4FCEB2E6` /
`80B7B21F7C05A179430DE3FBC5C7208851AE31C86805CBAC819ECB4235CA8812`.
Protocol 105 and host/client recovery 10 remain unchanged.

### Images And Audits

Viewed paired Gull and Twins frames; an initial apparent Gull-room mismatch
was the actual native room variant, not established desynchronization.
Twins pairs retained at A/B `bossrush-frame-w1-r2-002.png` and `...-089.png`.
Helper capture times were 19:07:58.053/.283 and 19:09:24.176/.142, respectively;
the first pair is not an identical simulation frame. Static idle Twins plus
assembly logs prove the stall, not all intro/animation/healthbar parity.
1252 PNGs were inventoried: deleted 1248 (481.52 MiB), retained these four.
All helper PNG duplicates were removed; metadata, logs and hashes remain in
screenshot-cleanup.json. Uninspected deleted frames are not acceptance.
Also deleted 35 old helper duplicates from R69/71/72/73/74/75, keeping selected
root problem images and per-run capture-copy-cleanup.json.

Four owned game/capture processes disposed without errors; five formal files
unchanged. Save changed 0/missing 8/added 4/metadata changed 3, preserving
FORMAL_SAVE_MISSING, SAVE_FILE_SET_CHANGED, FORMAL_SAVE_METADATA_CHANGED.
No isolation acceptance. Fault queries completed with zero scanned product
runtime exception lines; the fixture failure remains.

Post-ready experience A/B: 21041/18186 frames, equivalent 70.14/60.67 FPS,
p95 23.85/27.84ms, p99 31.09/81.18ms, maxima 110.68/102.09ms;
over 50/100ms A 109/13, B 333/2; GC0 107/331.
RTT p50/p95/max A 93/93/449ms, B 17/185/185ms; kernel peaks 1954/12956 bytes,
cumulative receive-budget peaks 14/33. Camera geometry valid 0, invalid
271/274; full-room framing is unverified despite visible screenshots.
Strengthened actions 0: not ABBA, default-renderer or public-network acceptance.

Before the next freeze, `build/real-play-20261006-194229-412` compiled the
unchanged full BossRush fixture against the new product, COMPILE_ONLY/launched 0.
`build/bossrush-probe-20261006-194303-671` passes 149 checks/29 mutants;
`build/next-round/r2-contracts-20261006-194210-728` passes 11 historical
counterexamples and 11 current protocol/recovery contracts. Goal audit passes
123 checks, retaining all 83 IDs, 16 closed and 67 open.
The optional R75 old-probe comparison correctly rejects cross-product receipts;
its earlier same-product arity counterexample remains the historical evidence,
not a re-run with a mismatched product. No provenance gate was bypassed.

## Round 77: Assembly Recovered, Clear Diverged

`build/real-play-20261006-194418-070` used freeze
`build/bossrush-batch-20261006-194356-545`, product `54D230FE628BA79AF47523D520354BAA598E26FBE2A0F6005F5D2A72778BFA78`,
fixture `6CF6796F84B7607F6D6EEEC6AAE537AF2D6ABCE5A19504541EAE53F7D70DCE34`.
Gull cleared, then Twins reached phase 2 / mask 3 / ack 3, native portrait,
input restoration and combat. This crosses the R76 ownership counterexample;
it does not close every historical normal-room Twins requirement.

Host cleared at 266.18s; client timed out at 339.90s:
`PROBE_FAILED B: FAIL combat progression incomplete; FAIL System.TimeoutException: Combat room did not clear BulletBrosRoom01`
through `WalkCombatRoom.MoveNext` / `Start.MoveNext`. Client keys
6,7,8,9,11,12,13,14 are eight invisible ordinary replicas, not living Twins:
ParentRoom none, physical BulletBrosRoom01, active/hittable true, visible false,
dead/gone/companion false, floor 1, about 2603 poses. GUIDs
01972dee89fc4404a5c408d50007dad5 (HP15),
128db2f0781141bcb505d8f00f9e4d47 (HP30),
4d37ce3d666b4ddda8039929225b7ede (HP13).
Host retained ten tracked states but no corresponding current-room rows;
old diagnostics omitted outside-room actors. Body/transform/activity mismatch
is a hypothesis, not an established cause. CombatEnemies and clear criteria
are unchanged. New bounded 32-actor/5-second diagnostic rows include outside-room
states in BossRush, native transform/body center/rooms, activity and visibility.

Five paired image groups remain: A/B r0-012, A/B r0-080, A r2-010/B r2-011,
A r2-050/B r2-054, A r2-194/B r2-199 (bossrush-frame-w1 prefix).
All ten were inspected. Intro pairs around 19:46:49.224 and
19:48:08.209/.212 show the client minimap while host hides it.
Gull corpse lifetime/glow and transient projectile differences are not yet
established defects. Final 19:51:00.201/.184 pair shows native corpses/reward,
not eight visibly alive bosses. Deleted 1294 of 1304 PNGs, 489.55 MiB,
including all helper copies; hashes/metadata/cleanup actions remain.
Uninspected deleted frames do not count as acceptance.

Four owned processes disposed without errors, five formal files unchanged.
Save changed 0/missing 4/added 4/metadata changed 3 retains
FORMAL_SAVE_MISSING, SAVE_FILE_SET_CHANGED, FORMAL_SAVE_METADATA_CHANGED.
Post-ready A/B frames 18466/17358, equivalent FPS 63.14/59.26;
p95 28.03/31.04ms, p99 43.71/94.43ms, max 126.16/137.50ms,
over 50/100ms 155/39 and 275/115, GC0 137/269.
RTT p50/p95/max 91/107/125 and 20/142/142ms; kernel peaks 2020/19339 bytes,
cumulative receive-budget peaks 15/37. Fault queries completed, no scanned
product runtime exception lines; fixture FAIL remains. Strengthened actions 0.
Not ABBA, default-renderer, public-network or whole-Boss acceptance.

### Next Candidate

BossRush native CurrentFloor is -1. Camera rows therefore failed the positive
world identity gate (244/254 invalid), despite cornersInside true. Fixed fixture
identity to hostFloorCounter/myFloor, retaining the analyzer gate. Enemy visual
sampling now includes physical room fallback for ParentRoom-less replicas;
old empty visual rows did not prove actor absence. Request samples remain
distinct from the later window-capture frame.

Only product change since R77 is EtgMultiplayerBosses.cs: save the specific
Minimap and its prior TemporarilyPreventMinimap value, collapse/hide during
client intro, restore the owned instance before GameManager-null cleanup.
Duplicate begin/end and replacement-scene ownership remain safe.
Native GenericIntroDoer and GatlingGullIntroDoer both hide/restore this flag.
Built candidate `C2FD299C72AB7F19D9098EE56E2F7ACA46B7CF5BCAA2D28E554C00418A443179`,
source `9AA6178CB77F1D924A801EC85962FDD1885BE91EC09D3A9D2E9FBA45C49D603E`.
All R77 product inputs compared; only that source and built DLL differ.
Formal remains `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

Offline evidence, not Unity acceptance:
- `build/boss-intro-minimap-20261006-200740-288`: 28 checks, 8 mutants,
  R77 source fails `intro hides minimap`.
- `build/probe-room-camera-20261006-200740-269`: 38 checks, 12 mutants.
- `build/boss-intro-native-il-20261006-200933-022`: 18 native/built IL contracts.
- `build/real-play-20261006-200933-104`: complete fixture COMPILE_ONLY, launched 0.
- `build/bossrush-probe-20261006-200954-924`: 153 checks, 29 mutants.
- `build/bossrush-native-il-20261006-201001-977`: 47 native/built IL contracts.
- `build/next-round/r2-contracts-20261006-201146-976`: 11 historical and 11 current contracts.
- `build/real-play-20261006-201147-046`: explicit FullRun BossRush diagnostic
  compile, two unlocked-save copies, COMPILE_ONLY/launched 0; all 83 coverage
  remains UNCOVERED. Goal audit 124 checks, 16 closed/67 open.

## Round 78: Native Inactivity Mismatch

Run `build/real-play-20261006-201314-369`, frozen inputs
`build/bossrush-batch-20261006-201246-032`, product `C2FD299C72AB7F19D9098EE56E2F7ACA46B7CF5BCAA2D28E554C00418A443179`.
FAIL: `PROBE_FAILED B: FAIL combat progression incomplete; FAIL System.TimeoutException: Combat room did not clear BulletBrosRoom01`.
No live processes remain; all four owned game/capture processes disposed without errors.
Five formal files unchanged. Save audit: changed 0, missing 4, added 4,
metadataChanged 3; FORMAL_SAVE_MISSING, SAVE_FILE_SET_CHANGED and
FORMAL_SAVE_METADATA_CHANGED remain recorded, not isolation acceptance.

At A124/129s and after clear A249.34s, keys5..14 have activeSelf/hierarchy=false,
ParentRoom none, body/center (0,0), but transform positions inside BulletBrosRoom01.
At B327.13s the corresponding ordinary replicas are active, invisible, hittable
and still receiving poses. The old host hittable test omitted activeInHierarchy.
This is not ten remaining live Twins. It is separate from the already crossed
consecutive-room assembly lock defect. No visibility-only clear shortcut is used.

Inspected paired images retained: A/B `bossrush-frame-w1-r0-012.png`,
A/B `bossrush-frame-w1-r2-010.png`, A `bossrush-frame-w1-r2-187.png` and
B `bossrush-frame-w1-r2-186.png`. Gull captureUTC is identical
`2026-10-06T12:15:41.2127938Z`; Twins intro HUD clocks20:16:55.144/.145.
Both intro pairs now hide the minimap. This is narrow native evidence, not all
Boss visual acceptance. Cleanup manifest records 1232 PNG deletions (463.87MiB),
six retained inspected originals, no helper PNG copies. Uninspected deletions
are not evidence of visual correctness.

Experience report `experience-20261006-201950-227/report.md`: post-ready
A/B 19257/16893frames,67.15/58.86 equivalent FPS; p95 26.89/32.55ms,
p99 36.16/99.74ms, max115.94/139.55ms; >50/100ms A124/52,B274/166;
GC0 122/255. RTT p50/p95/max A105/110/425,B15/184/184ms;
kernel queues2240/13216bytes, cumulative receive-budget peaks18/37.
Camera valid238/249, invalid1/0, corner failures0. Strengthened actions0,
not ABBA/default/public-network acceptance. Fault queries complete, scanned
runtime exception lines0; fixture failure remains FAIL.

### Inactivity Candidate

`7C490A4CB7D400AF5527742ECE659340C2E292BF756C132A56A5C6E1287D3207`:
all frozen R78 product inputs compared; only EtgMultiplayerMod.cs,
EtgMultiplayerWorld.cs, EtgMultiplayerProtocol.cs and built DLL changed.
Snapshot bit64 carries inactivity separately from gone/visible; mask127.
Live/pending/late-spawn paths preserve ordered state and identity. Replica
SetActive is idempotent, wrapped in the restored spawningDummy scope; collision
is reprised after a state change. Host inactive objects are not hittable.
No sample/old floor/host application is rejected by existing guards.
Protocol106 deliberately rejects older peers; host/client recovery formats stay10.
Fixture CombatEnemies excludes actual inactive hierarchy only; invisible active
enemies still block clear. Native unseal, boss observation and control checks stay.

Offline evidence, not Unity acceptance:
- Old encoder fails `inactive authority is not published as active`.
- `build/enemy-presence-20261006-203823-996`: actual encoder/decoder/pending/
  application/filter extraction,563 checks/27 mutants;128 flag combinations,
  stale/duplicate/wrapped order, reactivation, late spawn, scope and exceptions.
- `build/enemy-replica-lifecycle-20261006-204018-655`:21 checks/8 mutants.
- `build/native-enemy-obstacles-20261006-204018-650`:15 checks/6 mutants.
- `build/bossrush-native-il-20261006-204043-759`:50 compiled/native contracts.
- `build/next-round/r2-contracts-20261006-204118-722`:11 old/11 current contracts.
BuildOnly NOT-DEPLOYED; formal hash remains83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4.
Next fresh BossRush freeze retains authorized payment bypass and native gameplay.
