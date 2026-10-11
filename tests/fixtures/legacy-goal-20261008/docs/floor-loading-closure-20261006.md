# Floor Loading Acceptance and Round 67

## Acceptance Scope

On 2026-10-06 the user accepted closing the non-reproduced loading feedback
after a weak-network run and richer diagnostics. Round 67 completed without
the historical native loading stall. LOG1003-08, LOG1004-03 and LOG1005-05
are therefore ACCEPTED on this explicit basis, not on a claim that the old
root cause was located. No further Direct run is scheduled merely to try to
reproduce that stall. A matching new counterexample can reopen the defect.

LOG1002-09 remains PARTIAL: its loading portion is accepted, but menu
reconnection, failure deadlines and usable exit/recovery paths are separate
requirements. Abbey's locks, hidden route and Old King remain open.
LOG1005-08 closes separately on the captured counterexample, source-level
repair/regression and round-67 native rescue/control-restoration evidence;
see [revival evidence](weak-network-revival-20261006.md).

## Frozen Native Run

- Run: `build/real-play-20261006-160107-875/`, round 67, PASS, exit 0.
- Freeze: `build/floor-network-batch-20261006-160041-211/`.
  All 1248 source/snapshot entries and 70 saved inputs matched after the run,
  before the diagnostic changes below.
- Product:
  `D4553611AC7230A3F7ED752446494C3A2E55A12110EE4E9B720A9C2BBF127575`.
  Fixture:
  `23C31CE1AAE183E5556FF53F50377B291E015AEC99225264B04B738ECCDAE177`.
- Mainline, five worlds, two roles, seed/network seed 892748981, original
  authorized save backup, PrimaryDisplay, bounded scheduler, source pose
  clock, room camera, glcore/single, product clock and window capture.
  Neither controlled water nor a natural fireplace detour was executed.
- Weak80 local UDP: 80 ms delay, 30 ms jitter, 2% loss and 1% duplication.
  Actual proxy totals: 532426 delivered, 10726 dropped, 5283 duplicates.
  Pending 0 before and after disposal; no proxy failure.
- Both peers completed five native worlds, four ordinary elevator
  transitions, all four designated rescues, five actual boss egresses and
  the native final chest followed by coop settlement.

Client trace, epoch 266384578, wire prefix `47ed8b4f`:

| World | Descriptor to Native Invoke (s) | Native Invoke to Ready (s) | Snapshot Chunks |
| --- | ---: | ---: | ---: |
| 1 | 4.922 | 4.045 | 32/32 |
| 2 | 6.399 | 4.343 | 43/43 |
| 3 | 5.527 | 4.526 | 44/44 |
| 4 | 6.432 | 4.521 | 44/44 |
| 5 | 7.528 | 5.205 | 58/58 |

Source: `B/BepInEx/plugins/etgm_logs/etgm_pid33744.log` in the run.
The pre-load window is measured separately from native load. Handler
dispatch counts do not establish native-object application.

## Diagnostic Addition After the Run

Only `src/EtgMultiplayerFloorTransitionTrace.cs` changed in product source
relative to the round-67 freeze. This is logging only, not a loader fix:

- `stageElapsed` distinguishes the current blocker from total elapsed time.
- `packetGateAge` and `dispatchAge` distinguish observed packet gates from
  actual handler admission. Rejected packets do not refresh dispatch age.
- `missingChunks` and `missingFirst8` expose the missing count and at most
  eight exact snapshot indices; an absent snapshot is explicitly unknown.
- `nativeStages` reuses the existing bounded native-iterator summary,
  including current/cached PC, sample/step age and async completion/activation
  state when available. Unknown or collected iterators remain explicit.

State resets per descriptor. Existing five-second same-stage throttling,
64 ordinary records plus a terminal record, saturating packet counts and
16 rendered packet types remain. Suppressed records do not inspect native
iterators. No packet acceptance, timeout, input, generation or load behavior
was changed.

Verification:

- `build/floor-transition-trace-20261006-163240-626/`: 42 checks, 19 mutants.
- `tests/test_floor_loading_diagnostics.ps1`: 12 checks.
- `build/generation-trace-20261006-163431-606/`: 68 checks, 19 mutants,
  preserving native MoveNext/yield/exception semantics and freshness.
- `build/generation-trace-native-il-20261006-163431-634/`: 28 IL checks.
- `build_and_run.ps1 -BuildOnly`: BUILD-OK NOT-DEPLOYED, existing warnings.
- Updated ledger: `tests/test_goal_audit.ps1`, 121 checks, 83 tasks,
  16 closed. Original requirement archive and ID order preserved.
- `build/fullrun-coverage-test-20261006-163735-978/`: 104 checks, 6 mutants.

All these checks are offline, `nativeUnityExecution=false`. The enriched
logger has not been exercised in a new Unity run; round 67 used the preceding
product. Current diagnostic product:
`2BE493612623FF3719CE180B5A3C9DC82128ED8B1BC9E361DDBF3D322C3C8BFB`;
trace source:
`DABD668356CA6E8FAD2270804776F3D86C8B493CC5A2DE049BF336D45609128D`.
Before documentation updates, the complete freeze comparison found only
that source, its two offline test files and the built DLL changed. The next
native batch must freeze the new inputs; old run identities remain intact.

## Experience and Cleanup

Report: `experience-20261006-162545-075/report.md` within the run.
After first-floor readiness, non-loading frames:

| Metric | Host A | Client B |
| --- | ---: | ---: |
| Frames | 91534 | 105377 |
| Equivalent FPS | 67.50 | 77.20 |
| Frame p95 / p99 (ms) | 26.13 / 36.29 | 22.49 / 36.36 |
| Maximum frame (ms) | 337.88 | 307.56 |
| Frames over 50 / 100 ms | 570 / 384 | 855 / 230 |
| GC0 collections | 501 | 820 |
| RTT p50 / p95 / max (ms) | 221 / 240 / 584 | 218 / 227 / 256 |
| Peak queued bytes | 3501 | 79396 |
| Cumulative receive-budget exhaustion peak | 72 | 299 |

Runtime exception scan: zero lines; fault query completed. Room camera
records fit all corners (A 1184, B 1196), not time-aligned boss parity proof.
Strengthened actions: zero, so no ABBA/input-response acceptance.
These diagnostic graphics and loopback network results do not establish
default D3D11, real public network, four-player or broad performance quality.

`process-finalization.json`: four owned GAME/CAPTURE processes disposed,
no failures. `formal-files-after.json`: all five formal files unchanged.
Installed plugin:
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
`save-after-audit.json`: changed 0, missing 8, added 8, metadataChanged 3.
`FORMAL_SAVE_MISSING`, `SAVE_FILE_SET_CHANGED` and
`FORMAL_SAVE_METADATA_CHANGED` remain recorded; this is not isolation proof.
SAFE-01 remains stopped. Full83 coverage is UNCOVERED, complete=false.
