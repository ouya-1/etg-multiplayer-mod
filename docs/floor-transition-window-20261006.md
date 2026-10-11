# Floor Transition Preload Window

## Scope

The user reported this visible sequence: the host finishes loading, its
representation disappears on the client, and the client then starts loading.
The interval between disappearance and client native load is a priority
investigation, not a proven explanation of the historical loading stall.

No product or fixture code was changed during round 62. The subsequent candidate
adds field diagnostics and a default-off datagram fault proxy, as recorded below;
neither has new native-game validation yet. Existing native-generation
stage logs already run in multiplayer sessions; this is not a request to add a
duplicate global trace or to force readiness.

## Round 62 Evidence

Run: `build/real-play-20261006-130734-905/`, Mainline, seed `892748981`,
local UDP, bounded/source/single/glcore/room/product clock/window.
Product: `C9AA9DCB7B76BD99A137517EC3832D8954947B2A2A0CFFB3386B57C36E14D2A1`.
Fixture: `998281927839918781007BE72BB0B020DBEC27018F86BE7065FC89756B294558`.
This run passed five floors and four native transitions. It did not reproduce
the historical loading stall and does not validate default D3D11 or public networking.

Wall-clock events for floor 5, epoch `255972546`:

| Time | End | Event |
| --- | --- | --- |
| 13:28:43.866 | A | `World 5 destination=tt_forge seed=892788576 nativeNext=6` |
| 13:28:43.869 | B | `Accepted world 5 destination=tt_forge seed=892788576` |
| 13:28:43.870 | B | `Ghost removed for 0` |
| 13:28:45.369 | B | `GENAUTH-WAIT floor=5` |
| 13:28:49.950 | A | `Host world ready: 5 tt_forge` |
| 13:28:49.967 | A | `GENAUTH-CAPTURE floor=5 keys=364 bytes=59681` |
| 13:28:49.973 | B | `GENAUTH-RECEIVE floor=5 bytes=59681` |
| 13:28:50.184 | B | `GENAUTH-APPLY floor=5 keys=365` |
| 13:28:50.206 | B | `GameManager.LoadNextLevelAsync_CR status=created instance=6.1` |
| 13:28:55.521 | B | `FLOOR-NATIVE-READY floor=5 epoch=255972546 waited=5.3` |

The client-only disappearance-to-load interval is **6.336 seconds**.
The native-load-to-ready interval is **5.315 seconds**. The first interval
must not be reported as an already-running native loader.
Here the host representation disappeared before host readiness; this is a
similar preload window, not proof of the exact order in the user's incident.

Source logs relative to the run directory:

- `A/BepInEx/plugins/etgm_logs/etgm_pid1264.log:9454` and `:9515`.
- `B/BepInEx/plugins/etgm_logs/etgm_pid36036.log:11626` through `:11689`.

The client logged `Player 0 is attempting to get a BraveInput instance, and player 0's doesn't exist.`
at 13:28:51.043, then completed loading. Neither this message nor normal seed
messages observed through the error logger establish stall causation.

## Confirmed Code Boundary

- `src/EtgMultiplayerFloors.cs:267`: a newer descriptor starts the next blank
  namespace while the old native scene may still exist.
- `src/EtgMultiplayerFloors.cs:306`: descriptor acceptance calls `ClearEnemies()`.
  It assigns `myFloor = floor.generation`, sets `followLoadTimer = 1.5f`, and
  calls `InvalidateRemoteFloorPosition()` before invoking native loading.
- `src/EtgMultiplayerMod.cs:2956`: `InvalidateRemoteFloorPosition()` sets the
  host's `hasPos = false` and `lastPacketTime = -99f`. Remote-body lifetime uses
  position freshness (`src/EtgMultiplayerMod.cs:3942`); disappearance alone is
  not evidence of a dropped connection.
- `src/EtgMultiplayerFloors.cs:649`: native load waits for
  `ClientGenAuthorityReadyForFloor(currentFloorDescriptor.generation)`.
  Continuation/recovery preparation must also succeed.
- `src/EtgMultiplayerGenerationAuthority.cs:347`: readiness requires complete
  reassembly, matching floor/epoch and `DungeonLayoutKey`.
- `src/EtgMultiplayerWorld.cs:519`: `HandleWorldEnvelope(byte[] packet, PeerHandle source)`
  checks wire session/epoch and filters floor-scoped messages against `myFloor`.
  It does not impose a common native-scene-ready gate before dispatch.
  `HandleWorldPacket(byte[] data, PeerHandle from)` at
  `src/EtgMultiplayerMod.cs:4986` dispatches to message-specific handlers.

Thus network floor identity can advance while the client still has the old
native scene. This is a concrete audit boundary, **not yet a proven unsafe
application**: individual handlers may reject, defer, or store their data
correctly. Do not indiscriminately block all traffic until ready; generation
inputs and recovery/control traffic are needed to reach readiness.

## Next Verification

Keep the current priority on loading, then Boss desynchronization via Boss Rush.
Use existing transport/proxy facilities for reproducible, default-off delay,
jitter and loss. Freeze the plan/seed/config and record actual forwarding,
drops, queue residence and owned-helper cleanup; compile-only is not injection.

Correlate the following with epoch, wire session, target floor, native scene,
frame and monotonic elapsed time:

- Descriptor acceptance, old-state clearing, remote-body removal reason.
- Each preload blocker: native game/player unavailable, already loading,
  initial delay, generation snapshot, continuation and recovery.
- Snapshot first/last chunk, completeness, digest result and resend progress.
- Window traffic by message family: rejected, deferred, dispatched and applied;
  retain target-world identity through later scene cleanup.
- Native-load invocation, iterator progress/errors, readiness and ready receipt.

Exercise late old-floor packets, early new-floor packets, delayed descriptors,
missing snapshot chunks and delayed readiness. Verify both eventual recovery
and absence of effects on the old scene. A normal successful sample does not
close LOG1004-03, LOG1005-05, LOG1003-08 or LOG1002-09.

## Diagnostic And Weak-Network Candidate

Product `2B4410DBE8ED2F093884CF919820734CD953C4F9A93A674EC44CE9E630B69748`
was built with native references using `-BuildOnly`, not deployed. The bounded
delta review is now complete and the audit identity matches this candidate;
see `goal-audit-20261006.md` for the baseline, exact changed files and boundaries.
This review preceded the frozen round-63 Weak80 and round-64 Direct runs
recorded below; it is not their final execution status.

`src/EtgMultiplayerFloorTransitionTrace.cs` records descriptor identity, wire,
epoch, target, frame, monotonic elapsed time, preload blocker, snapshot chunks /
complete / ready, native loading and native readiness details. Stage changes
emit immediately; the same stage is limited to once per five seconds, with
64 nonterminal records and a separate terminal slot. Per-type dispatch counts
are fixed-size and saturating, with at most 16 types rendered in each record.
Floors and World call sites observe existing decisions without changing load
guards, gameplay, generation readiness or deadlines.

`Dispatch` means admission to `HandleWorldPacket`, not native application.
`PoseRoute` means entry to its pose path, not an accepted pose. Neither proves
that an early new-floor message mutated an old scene. Door resolver
audits and per-handler native effects remain open; there is no blanket traffic
gate. Stage `ready-send-attempt` is not a received/acknowledged ready packet.

Verification already completed:

- `build/floor-transition-trace-20261006-134700-853/`: 28 baseline assertions
  and 13 mutants, with controlled stubs and source wiring checks.
- `build/generation-trace-20261006-134614-816/`: 68 baseline assertions and
  19 mutants. Existing native-error diagnostic extraction: 12 assertions.
- `build/datagram-faults-20261006-140136-134/`: 41 new checks, 222 legacy
  contracts and 10 mutants. Includes actual bidirectional loopback latency /
  duplication / outage delivery, raw ingress records, deterministic scheduling,
  queue bounds and broken-log resource cleanup. No Unity execution.
- `build/probe-network-20261006-140136-062/`: 24 checks, actual three-client /
  six-port binding and release in PS7, failed cleanup/getter paths and launcher
  AST/wiring. The initial test incorrectly expected a throwing PowerShell
  ScriptProperty getter to propagate; PS returned null. The final assertion
  checks observed null, failure reporting and disposal of every link.
- Launcher-adjacent regressions: `build/probe-safety-20261006-140447-025/`
  passed 80 checks including 13 mutants; run rules passed 58 checks, authorized
  backup tests passed in `build/authorized-live-test-20261006-140447-220/`.
  These use fixture save trees, not new isolation research or native saves.
- `build/fullrun-coverage-test-20261006-140236-981/`: 104 checks and six
  mutants. The updated ledger passed 115 audit checks, retaining 83 IDs and
  13 closed / 70 open. Four modified PowerShell scripts parsed successfully;
  all five frozen proxy-integration test inputs still matched current files.

The runner now offers `Direct` (default, no proxy), `Delay80` and `Weak80`;
see the [usage guide](test-scripts-guide.md#45-可复现弱网). It reuses the existing
R1 scheduler/proxy. A new explicit `datagram` scope affects all datagrams
without decoding; its `protocol=0` is an uninterpreted marker. This avoids
silently exempting product revision 104 because the legacy parser only supports
up to 64. Legacy gameplay scope and directed rules are preserved. Datagram
scope rejects directed rules and control exemption.

Each client owns separate loopback front/back sockets. The runner registers
each proxy before arming, checks health, freezes plan/source/seed, and records
ports and actual forwarding/drop/duplicate/cancel evidence. All proxy cleanup
attempts run before existing owned-game cleanup/audits; a failure cannot skip
the latter. Proxy disposal now attempts every writer/socket even when a log
flush fails, and a thread-join timeout does not make a retry a silent no-op.

The compile/freeze/run work above was completed in rounds 63/64 below.
Same random seed does not imply identical native packet streams. Old failures,
the current loading defects and all unrelated open tasks remain open.

## Frozen Weak80 / Direct Results

Batch `build/floor-network-batch-20261006-141339-251/` freezes 1239 source
inputs and 70 save inputs. Both runs used Mainline five floors, two roles,
seed/networkSeed 892748981, WaterFixture, PrimaryDisplay, bounded generation,
source pose clock, glcore/single, room camera and product clock. All frozen
source hashes still matched after the Direct run and before product edits.
New offline-only reproduction files were not part of either runtime.

- Weak80: `build/real-play-20261006-141359-008/`, product
  `2B4410DBE8ED2F093884CF919820734CD953C4F9A93A674EC44CE9E630B69748`,
  fixture `A4757A78397DF73E84AA710F15714865AE5B32EF53D90182F8CB2120DDF96E19`.
  Two native transitions completed. Third-floor native boss clear and
  authoritative revival commit were observed, but local control recovery
  timed out. Native local revival did not follow from the observed commit.
  Proxy totals: delivered 416570, dropped 8336, duplicates 4120,
  pending before cleanup 4, after 0, disposed true, no cleanup failures.
- Direct: `build/real-play-20261006-143759-586/`, same product, fixture
  `B8B557F07AF5A66693479F7110A6206AC32255F01BEDD0E9FB7F44F6D3FC52A8`.
  Five native floors, four transitions and all four rescue cases passed.
  Both peers have five actual boss-egress PASS rows. Final native chest
  interaction led to co-op settlement, with zero fixture warps/direct loads.

Client trace durations, seconds from descriptor to native-load invocation,
then invocation to native-ready:

| World | Weak80 preload / native | Direct preload / native |
| --- | --- | --- |
| 1 | 4.763 / 4.097 | 4.712 / 4.044 |
| 2 | 5.088 / 4.345 | 5.039 / 4.302 |
| 3 | 6.731 / 4.498 | 5.571 / 4.514 |
| 4 | not reached | 5.275 / 4.535 |
| 5 | not reached | 6.402 / 5.204 |

The Weak80 world-3 trace observed 42/44 chunks at elapsed 6.500, then
44/44 and snapshot ready at native invocation. It does not prove that the
two outstanding chunks were dropped. Complete previous-floor snapshots
correctly reported ready=false for the new floor. Hundreds of dispatches
preceded invocation; these are not native-application counts.

Both runners exited and disposed their two game/two capture processes;
formal files were unchanged. Authorized save audits retain
FORMAL_SAVE_MISSING, SAVE_FILE_SET_CHANGED and FORMAL_SAVE_METADATA_CHANGED.
Neither run proves isolation, public networking, default D3D11 performance,
or resolution of the historical loading stalls.

## Handler Audit Progress

`HandleEnvironmentState` checks `EnvironmentReplayAllowed` before replaying
trap, hanging, chest, major or minor effects. `EnvironmentSceneReady`
requires a descriptor, closed generation assembly, no host/client native
loading and `NativeFloorReady` for that descriptor. Deferred records preserve
epoch/floor; object lookup is also guarded. The suspected direct environment
bypass is therefore not supported by current source.

The door audit found unguarded native resolution, revision consumption before
an unresolved application, and missing world cleanup. A pre-fix extracted
handler counterexample reproduced the unsafe preload path. The candidate
adds structural scene readiness, bounded latest-state replay and world cleanup;
59 checks/18 mutants, adjacent environment/native IL checks and native-reference
build pass. Loaded-player input locks do not block door service. Historical
old-scene mutation and loading-stall causality remain unproven; no post-fix
native run has occurred. See [door-state-preload-20261006.md](door-state-preload-20261006.md).
The separate durable-revival defect, candidate and verification are recorded
in [weak-network-revival-20261006.md](weak-network-revival-20261006.md).
