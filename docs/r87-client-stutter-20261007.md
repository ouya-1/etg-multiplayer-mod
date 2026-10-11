# R87 Client Combat Stutter

Status: user-observed failure, investigation and optimization in progress.
No native improvement has yet been measured. Do not close PERF acceptance.

## Native Evidence

Run `build/real-play-20261007-203248-829` ended FAIL when B was downed
in HighPriestRoom01. Eleven boss rooms and three transitions were reached;
cursed statues and Dragun were not covered. The frozen protocol112 product
was `10E82FDE8740BB7A3AD5FAB260C4679A2F90CABDBA3116D332FE16DC53820253`.
It did not include the subsequent outline-cache optimization.

Original experience output is preserved. The new schema8 analysis is
`build/real-play-20261007-203248-829/experience-20261007-205839-016`.
Its combat subset requires consecutive valid fight samples, both alive and
with enemies, same floor/room, at most 0.75 seconds apart. Each included
frame interval must fit entirely within such a window and not be loading.
Missing or malformed samples do not bridge windows.

| Combat Subset | A | B |
| --- | ---: | ---: |
| Bracketing windows | 851 | 836 |
| Frames | 18164 | 17394 |
| Included frame duration, seconds | 418.307 | 408.784 |
| p95, ms | 33.468 | 38.037 |
| p99, ms | 97.169 | 99.535 |
| Maximum, ms | 143.186 | 174.515 |
| Frames over 50ms | 537 | 569 |
| Frames over 100ms | 127 | 166 |
| Over 50ms with a GC0 counter increment | 513 | 497 |
| Over 50ms without a GC0 counter increment | 24 | 72 |

These are conservative observed combat intervals, not every combat frame.
GC coincidence neither measures the collection pause nor proves its cause.
There are substantial non-GC long frames too. LateUpdate timing is not GPU
presentation timing. Local UDP, glcore, single graphics threading, window
capture, and enabled diagnostics are not default-backend or real-network
performance acceptance.

## Implemented Candidate

`TickBossChildren` previously called native
`SpriteOutlineManager.ToggleOutlineRenderers` for each replica child every
frame. That helper allocates a descendant array with
`GetComponentsInChildren<tk2dBaseSprite>(true)` on every call.

`SetBossChildOutlineVisibility` now caches the outline descendants of each
owned replica sprite and refreshes the cache when that sprite is replaced.
It still updates outline visibility every frame, includes inactive children,
and leaves ordinary sprites and native gameplay objects untouched.
No network sample rate, visual quality, collider, or authoritative behavior
is reduced.

The actual-source test has 609 checks and six compiled mutants. It exercises
600 visibility changes with one hierarchy scan, replacement, inactive/nested
outlines, removed children, and source ownership. Adjacent retirement checks
passed: 59 lifetime and 446 retirement checks, ten mutants; coverage checks
passed: 12 checks and six mutants. This proves the removed scan pattern,
not a native frame-time or GC improvement.

`tests/test_probe_experience.ps1` passed 164 checks and 23 compiled mutants,
including combat gap, room/floor, malformed sample, frame-boundary, and
loading exclusions. It does not run the game.

## Beam Allocation Candidate

The subsequent beam changes also remain outside the frozen R87 product.
They do not change the packet layout, sample interval, mesh quality, or
gameplay authority:

- Host throttling now runs before Unity mesh array getters. The actual-source
  fixture checks that 39 throttled callbacks perform no geometry-array reads.
- The client retains five upload buffers while topology is unchanged and
  resizes them when vertex/index counts change. A 100-frame test checks
  buffer identity while geometry continues changing.
- Multipart decoding writes the validated slice directly into the pending
  frame. It previously decoded a temporary full-size frame for each fragment.
  Every index is validated before any destination write. Malformed final
  indices, mismatched destination sizes, and cease packets remain covered.
- Completed duplicate/older sequences and new owners beyond replay capacity
  are rejected before pending geometry allocation. Existing owners still
  advance at capacity, including sequence wrap; world reset clears the
  watermarks.

Earlier evidence: `build/mimic-beam-20261008-000505-499`, 315 wire checks,
108 runtime checks, 53 complete compiled mutants, eight integration checks,
and compilation against the shipped game/Unity API. Each mutant exits1,
completes its baseline check count and reports the expected assertion;
all 13 original and snapshot input hashes match. In the warmed .NET Framework
allocation test, direct decoding uses 288 bytes per fragment for a
1024-vertex frame. Restoring full-frame temporary decoding in the mutation
uses 40,416 bytes and fails the allocation guard. This measures that isolated
managed path, not Unity allocations, total packet processing, GPU work,
GC pause duration, or native frame-time improvement.

The former evidence `build/mimic-beam-20261007-215103-197` used a weaker
mutation gate. Independent review of the later adjacent run
`build/mimic-beam-20261007-235348-244` found that it accepted two Beholster
mutants exiting -1073741819 and one exiting -532462766 after their expected
failure messages. Those are not complete mutation passes.
The gate now also requires normal exit1 and a unique complete-count summary.
The retained tightening attempts `build/mimic-beam-20261008-000025-030` and
`build/mimic-beam-20261008-000155-369` rejected a state-dependent check count
and an incomplete zero-sequence case, respectively. The fixture now aggregates
the full lease invariant once, requires a nonempty ledger, and reports missing
frames/views as failures without dereferencing them or skipping later checks.
No product guard or assertion was relaxed to obtain the current result.

Adjacent regressions also passed: Beholster charge 207 checks and 15 mutants
in `build/beholster-charge-20261007-215457-456`; enemy laser sights 194 wire
and 72 runtime checks, nine integration checks and 17 mutants in
`build/enemy-laser-sights-20261007-215457-793`. These are separate charge/tell channels, not
native beam continuity evidence.

The same tested candidate now captures Beholster's actual
`BeholsterController.LaserBeam` through its native update and polling paths,
using its authored beam-module resource. That is a separate missing-visual
repair, not proof that Door Lord continuity or native combat stutter is fixed.

## Beam Assembly Expiry And Diagnostics

The current candidate fixes a separate reproducible ordering defect. Pending
assemblies previously expired only during Tick. A final fragment arriving
after 0.25 seconds but before that Tick could publish stale geometry.
After Tick discarded an incomplete frame, the same fragments could also
start another assembly because its sequence had not been retained.

Receive now expires that owner's old assembly before accepting a fragment.
Both receive-side and Tick expiry record the rejected sequence in the bounded
replay ledger. This does not erase the last complete frame or change its
original receive time. Newer frames, including wrapped sequences, can still
complete; expired fragments cannot restart or renew visibility. Invalid
ingress clocks cannot allocate or finish geometry. The existing inclusive
0.25-second boundary, 0.35-second display freshness, actor/body/gun visibility
checks, geometry quality, packet layout and sampling cadence remain unchanged.

The existing ten-second aggregate diagnostic now separates visible/cease
send attempts and completed receives, geometry rejects and assembly expiries.
At most eight tracked-owner details are emitted per interval. Host details
record the last capture status and vertex count; client details distinguish
the ordering watermark from the complete frame sequence and report age,
owner/display gates and renderer enablement. `tx` still means successful
world-wrapper submissions, not per-peer SDK receipts or delivery. `drawn`
means the owned renderer is enabled, not that pixels appeared on screen.
These logs do not retroactively establish a cause for R87.

`build/mimic-beam-20261008-041119-587` passes 315 wire checks, 141 runtime
checks, 69 complete compiled mutants, eight source integration guards and
shipped-game API compilation. Independent result/log inspection verified
normal exit1, full baseline counts and targeted failures for every mutant;
all 13 source/snapshot pairs match. The preceding
`build/mimic-beam-20261008-040934-032` stopped at
`Mutation target not unique: diagnostic-per-frame-logs`: the mutation
incorrectly expected a next-log timestamp instead of the actual elapsed-time
comparison. The target was corrected without relaxing the assertion.
Adjacent charge checks pass 310/45 at
`build/beholster-charge-20261008-041008-105`; enemy laser sights pass
194 wire/72 runtime checks and 17 mutants at
`build/enemy-laser-sights-20261008-041008-324`.

This remains an offline candidate. The 034526 integration build predates
these beam edits; no new full build, protocol bump, freeze, deployment or
native launch occurred. R87's single authored Door Lord beam source and
aggregate rx554/created1/zero later views do not identify the disappearing
frames or prove that this ordering defect caused the user-observed failure.
Per-peer beam send scheduling, native continuity, diagnostic overhead and
combat performance still need evidence.

## Bashellisk Body Motion Candidate

The replica head already moves continuously, while the body previously
applied the latest 20 Hz head-relative offsets and angles immediately.
The candidate in `EtgMultiplayerReplicaParts.cs` filters those relative
offsets and shortest-path angles with a 16-per-second exponential response.
It does not filter world head position a second time, change packet cadence,
or extrapolate body offsets. Authored scale and height remain immediate,
including sign flips.

First samples, long receive gaps, render gaps, topology or actor changes,
large jumps, death and world reset retain explicit reset/cleanup behavior.
This is local smoothing, not a claim of source-timestamp alignment between
the independent head and body streams.

`build/replica-body-motion-20261007-220822-668` passed 512 checks,
15 compiled mutants and shipped-game API compilation. The fixture exercises
the actual receiver/render path with 120 Hz renders and 20 Hz body samples,
moving heads, part spacing, packet loss, angle wrap, frame-rate variation
and lifecycle boundaries. It does not establish native smoothness, input
latency or frame-time improvement. Tail-first death effects remain a
separate open native acceptance.

## Remaining Work

- Continue allocation and receive-burst attribution. Per-frame CPU counters,
  room-camera diagnostic formatting, and boss-presentation tracing also need
  matched measurement; diagnostic overhead is not established as the cause.
- Review and build the complete next candidate, freeze source/DLL/fixture/
  configuration/save inputs, and use the existing unified native runner.
- Measure matching combat intervals and the required same-freeze ABBA
  performance comparison. Preserve visual correctness and all survival gates.
- Keep the separate Beholster, Bashellisk, Meduzi, Cannonbalrog, MineFlayer,
  and BossDoorMimic user failures open. Better timing alone does not fix them.

## Run Boundary

All four owned game/capture processes were disposed without cleanup failure.
The five formal files were unchanged. Save audit retained
`FORMAL_SAVE_MISSING`, `SAVE_FILE_SET_CHANGED`, and
`FORMAL_SAVE_METADATA_CHANGED`: zero changed contents, four missing files,
four added files, and three metadata changes. This is not save isolation.
Both revised OMP visual-review tasks have settled and their owned terminals
were released. Their reports do not close user feedback automatically:
HighPriest was engaged but unfinished, not unexercised; preloaded statues
are not a visited encounter; matching sampled head/amulet frames do not
alone establish the complete intro; visible beam samples do not establish
continuity. Native-source renderers hidden by the mirror must not be
mistaken for the displayed replicas. Compact R87 evidence retention and
final qualification remain pending.

## Input Identity Audit

After the run, all 1409 batch snapshots still matched the freeze manifest.
All 49 run inputs matched `source-hashes.json`; 48 matched reviewed batch
content, and the generated `network-plan.json` matched the configured
Direct loopback UDP profile, seed 892748981, and requested launch.

Both launch receipts and both runtime plugin copies matched the product
hash above. Both runtime fixture copies and launch receipts matched
`4F31F2763F22938F371F9FF88B7985559DE85952153C1A035B7E3E0CA855321F`.
The A and B BepInEx logs record loading EtG Multiplayer 0.9.6 and Isolated
Real Play Probe 1.0.0. No in-process binary hash was recorded, so these are
matching freeze, launch, on-disk runtime, and loader observations, not an
independent memory-image hash.
