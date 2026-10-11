# Pi Review Wave: 2026-10-08

## Budget Checkpoint

The user reported exhausted Pi balance and directed the next batch to wait
until 19:00 local on 2026-10-08. No new batch, wake message, provider switch,
budget-pool switch or scheduled restart was created after that instruction.
The daily 10:00/19:00 refresh schedule does not guarantee available balance.

All four unfinished worker screens showed the same terminal provider error:

```text
Error: agentrouter API error (402): {"message":"Budget pool quota has been exhausted. Please ask an administrator to increase the limit or select another budget pool.","type":"bad_response_status_code","param":"","code":"bad_response_status_code"}
```

This is distinct from the earlier transient
`Your requests to gpt-6-astra for gpt-6-astra in eastus2 have exceeded token rate limit.`
Those earlier errors were followed by useful source reads; the 402 ended the
current turns without completion reports. The coordinator inspected every
screen and fleet state, then explicitly stopped and released these four
attempts. They are failed/stopped reviews, not successful product acceptance.
Release returned `archive.status=unavailable` after stop; no complete terminal
archive is claimed. Delivered orchestration messages remain readable using
`check --all`, and their useful findings are recorded below.

Run: `run_ede7bd5829cd`. All workers were Pi in the existing folder, read-only,
without image viewing, gameplay execution, deployment or formal-save changes.
The user-owned `term_03dee252-ec46-4f86-a709-41c6af1e2a78` was untouched.

| Review | Task | Dispatch | Outcome |
| --- | --- | --- | --- |
| Bashellisk material integration | `task_8a5263d0a7f3` | `ctx_86aa0f9f3ab2` | Succeeded review; released with archive captured |
| Beholster and DoorMimic lasers | `task_8aee6a35de13` | `ctx_0d89c571068e` | Partial findings; stopped/released after 402 |
| Meduzi muzzle and Cannonbalrog eyes/smoke | `task_656d6c9ec7b6` | `ctx_c16b62846dcb` | Source review only; stopped/released after 402 |
| MineFlayer trails and DemonWall death | `task_0d2b7df27263` | `ctx_1709fd5943ad` | Partial verification; stopped/released after 402 |
| Client combat performance | `task_8de158c18955` | `ctx_a779755b1117` | Four partial reports; stopped/released after 402 |

The stopped terminal handles, in table order after Bashellisk, were
`term_517940c4-0344-4d99-afeb-687c05ffb4e4`,
`term_3c21073d-c181-4a2e-ad60-ebea42e99983`,
`term_e3bee774-8641-4669-984c-2b07ccf9e53e` and
`term_15a0644e-8325-4228-a415-0aea2ecee5b0`.
Future retries must use each existing task and its stopped dispatch with
`--retry-of`, explicit placement and fresh, bounded execution verification.
They must not reuse a settled lifecycle identity or imply the reviews finished.

## Bashellisk

The completed report is
[pi-bashellisk-integration-review-20261008.md](pi-bashellisk-integration-review-20261008.md).
Its 21-entry source/native/test hash manifest matched when archived. It records
missing sampler/resource/view material integration, contradictory B9 chunks,
borrowed-material mutation risk during native SIMPLE `SetSprite`, and stale
pooled-effect leases. The last two remain separate from the observed R90
resource rejection, whose host material was not identified.

The coordinator independently reproduced mixed material values `-2`/`37`
from A0, contradictory B0, then B1 at one sequence. A subsequent source/test
change fixes that assembly boundary; see the current material-frame section in
[bashellisk-death-20261007.md](bashellisk-death-20261007.md).
The review's older wire/test hashes are historical, not the updated candidate.
Sampler/resource/view integration and pooled leases remain open.

## Laser Partial Findings

Coordinator follow-up after these historical reports: the native independent
capacity and conflicting-fragment boundaries now have candidate fixes and
419 wire / 219 runtime checks, 81 full mutants, eight wiring checks and real
API compilation. See [r87-mimic-beam.md](r87-mimic-beam.md) for red/green
evidence and source hashes. This does not complete the interrupted Pi review
or native acceptance; the source-line descriptions below refer to pre-fix code.

Messages include `msg_d186d290f196` and the subsequent geometry/replay reports.
Current Beholster integration exists; the historical absence of integration
must not be repeated as the current diagnosis.

The coordinator confirmed `src/EtgMultiplayerMimicBeamWire.cs:134` requires
`frame.Indices.Length == count / 2 * 3`. Native
`decompiled/tk2dTiledSprite.cs:155` independently grows vertices and indices,
then uploads their full capacities. `decompiled/BraveUtility.cs:809`
`SmartListResizer` uses a minimum growth of 100 and different alignment for
indices. Ordinary active geometry growing from 12/18 to 16/24 can therefore
have capacities 100/102. The strict ratio rejects this native shape.

The worker reported an existing-runtime-assembly reproduction: the initial
frame sent successfully, followed by 40 rejected samples and 200 geometry
getter calls for capacity 100/102; the client stopped drawing at 0.351 seconds
while the host renderer remained active. This reproduction was reported by
the worker, not rerun by the coordinator. R90 host logs contained Beholster
`txVisible=9 txCease=328 geometryRejected=580` and DoorLord
`11/177/635`; a client DoorLord row had age 3.844666 and `drawn=False`.
These support investigation, not native visual acceptance.

The worker also reported a replay boundary at
`src/EtgMultiplayerMimicBeam.cs:463`: a contradictory pending header is dropped
without `Replay.RejectThrough`, unlike expiry. Sequence 20 can restart its
pending timer after a conflict and publish at original age 0.44 seconds,
past the 0.25-second first-fragment limit. Sequence 10 was the last complete
frame. This needs coordinator reproduction and regression tests.

Pending design: preserve all actual triangles, including native degenerate
padding, with independently bounded vertex/index counts. Do not trim guessed
active geometry or weaken finite/index-bound guards. Audit all codec chunk
counts, zero-length slices, replay rejection, last-complete visibility,
duplicates, loss, lower sequences and wraparound before changing the format.

## Other Visual Reviews

Meduzi/Cannonbalrog delivered heartbeats, not final findings. They traced
charge-wire kind 3, `AIAnimator` eye VFX hooks and end-of-frame smoke capture.
`msg_72c4ce20e3af` reported existing baselines 310/610 passing while investigating
native hidden phases and smoke lifetime. No new root cause or six-case review
was delivered; do not treat that heartbeat as acceptance.

MineFlayer/DemonWall `msg_7c5c28a5780f` reported checking native
`CustomTrailRenderer` construction of the equal-age, coincident four-vertex
NaN-U strip, `GameActor.GenerateDefaultBlobShadow` parent/sorting behavior,
and `tk2dSprite` renderer/mesh creation. `msg_0f9b9a1c6452` was still checking
same-sequence conflicts and late material/renderer drift. This is partial
support for existing candidates, not a completed independent review.
R90's unrecorded invalid vertex fields and unknown Renderer remain unattributed.

### Coordinator Trail Follow-up

The later coordinator review reproduced and fixed a pending-sequence conflict
hole in `MineFlayerTrailReplay`: contradictory headers and duplicate payloads
were ignored while later fragments could complete the sequence. Conflict now
discards pending storage without forgetting ordering or refreshing the last
complete frame. Exact duplicates compare decoded float bits without writes.
`build/mine-flayer-trails-20261008-180810-705` passed 721 checks, 247 complete
compiled mutants and 11 callsite guards, with shipped-API compilation and
27 source pairs/eight API hashes unchanged. Actual transport/view tests verify
no conflicted upload, original expiry and newer recovery. Full details:
`docs/r87-mine-flayer-trails-20261007.md`.

This is not a completed independent Pi review or a native missing-trail
diagnosis. No Pi retry occurred before 19:00, no formal deployment or new game
run occurred, and the pending MineFlayer/DemonWall review remains unfinished.

## Performance Partial Findings (Historical Pi Wave)

The coordinator independently confirmed the first low-risk candidate:
`src/EtgMultiplayerMod.cs:1648` formats `workGovernor.ReportLine()` every Update,
but `src/EtgMultiplayerProfiler.cs:622` consumes the cached string only through
the 30-second report gate. `src/EtgMultiplayerWorkScheduler.cs:1101` allocates a
StringBuilder and performs 42 explicit numeric `ToString` calls per report.
`msg_82c5612603ee` found no off-cycle text consumer; tests inspect live counters.
Candidate: format only on actual consumption after EndFrame, preserving every
counter, sample, field, cadence and first/reset/loading/report-disabled boundary.
No performance source was changed by this wave.

Other reported churn: projectile pending/expiry snapshots and three per-frame
player-mesh snapshots; preserve service quotas, ordering, reentrancy,
first-received TTL, 0.25-second reassembly and 0.75-second visibility leases.
Fixture argument parsing, reflection, combat-enemy walks and camera CSV string
construction also warrant matched measurements. R90 B camera evidence contained
238101 rows / 34534254 bytes. Do not reduce evidence cadence or fields.
Already-reused send targets/snapshots and guarded native property setters must
not be proposed as missing optimizations.

Conservative combat subsets:

| Run / B | Frames | p95 / p99 ms | >50 ms | GC0-coincident >50 ms | >100 ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| R87 | 17394 | 38.037 / 99.535 | 569 | 497 | 166 |
| R90 | 18787 | 44.22 / 103.84 | 796 | 570 | 261 |

Different products/routes/durations make this an unmatched comparison, not an
optimization result. GC coincidence is not pause attribution. The fixture
stamps before callbacks, so their cost can appear in the next frame interval.
Keep adjacent alive/enemies-positive combat windows, same room/floor, gap at
most 0.75 seconds, nonloading and whole-frame containment. Same-freeze ABBA,
at least two floors and 32 valid strengthened actions per peer, real network
and smoke/trail bandwidth evidence remain required.

## Coordinator Reporting Follow-up

At 17:55 local, the coordinator implemented only the confirmed reporting
candidate: `Update` no longer formats and caches governor text each frame;
`PerfLine` formats it at actual consumption after `EndFrame`. The governor,
counter/sample updates and report/evidence cadence are unchanged.
`build/work-governor-reporting-20261008-175355-847` passed 43 checks,
14 complete compiled mutations and four wiring checks, with five unchanged
input pairs. A 3601-frame deterministic clock sequence formatted two reports
and retained every sample; this is not a native FPS or allocation-byte result.
Adjacent sampling, combat profiling, live clock checks and BuildOnly passed.
Details and identities: `docs/work-governor-reporting-20261008.md`.

This was coordinator work, not completion of the interrupted Pi review.
No Pi restart occurred before the user's 19:00 boundary. The native
combat-stutter failure, full performance gate and other partial findings
above remain open.

## Acceptance Boundary

All 83 goal items remain in scope: 16 closed, 67 open including stopped SAFE-01.
R90 flow PASS is not visual/full acceptance. No review, offline reproduction or
the new B9 conflict tests close the user's laser, death-effect, muzzle, smoke,
trail or combat-stutter failures. No formal product deployment, new freeze,
native game run, save-isolation claim or reviewed-product-hash update occurred.
