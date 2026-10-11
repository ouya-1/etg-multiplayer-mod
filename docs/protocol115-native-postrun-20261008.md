# Protocol 115 Native And Pi Follow-up

Checkpoint: 2026-10-08, after the 19:19 native run and the dedicated client
stutter and modding-guide reviews. This supersedes the pre-launch status,
not the historical evidence, in `protocol115-candidate-review-20261008.md`.
No product or fixture changes were made during or after this run.

## Native Outcome

Run: `build/real-play-20261008-191941-864`.

- Product: `81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
- Fixture: `645DD28F8F0E7B1234D575E63EF9EC764D3DF1FE122D0839C7BFA881E5E85AFD`.
- Terminal exit 1:
  `PROBE_FAILED B: FAIL combat progression incomplete; FAIL System.InvalidOperationException: Combat bot downed; survival not passed`.
- The run ended during the Dragun fight. No victory or Dragun death is proved.
  Do not resume or restart session 80517.
- This was two-peer local UDP BossRush, single/glcore, room-camera diagnostics.
  It is not ordinary-route, default-graphics, real-network or ABBA acceptance.

`review/coordinator-terminal-audit.json` inside the run verifies 49 frozen
inputs: 48 mapped sources and one generated network plan. The fixture hash
matches. Four owned GAME/CAPTURE processes were disposed without cleanup
failures. All five formal files remain unchanged; the installed plugin is
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

Both unlock sources and snapshots match their inputs; both played copies have
changed. Formal-storage audit: zero changed contents, eight missing entries,
four added entries, three metadata changes. Preserve `FORMAL_SAVE_MISSING`,
`SAVE_FILE_SET_CHANGED`, and `FORMAL_SAVE_METADATA_CHANGED`. Unchanged formal
files do not prove isolation.

## Dedicated Client Stutter Review

The user's observation that the client still looks much more stuttery remains
an open failure. Task `task_d4c3c3a4e67c`, dispatch `ctx_b69ad08312d0`,
delivered six reports and valid completion; its owned terminal was released.
The complete messages are in
`review/pi-postrun-wave/ctx_b69ad08312d0.messages.json` inside the run.

The coordinator independently executed the fully read, read-only recipe from
`msg_55537a475681`. `review/paired-combat-reproduction.json` preserves its exact
code and exit status; the adjacent `.txt` preserves all window boundaries and
results. This is a post-run analysis, not a new benchmark or native test.

Selection uses typed/finite TSV rows, monotonically advancing frame clocks,
nearest frame real-time/UTC anchors, adjacent alive fighting samples with
enemies in the same floor/room and gap <=0.75 seconds, then intersects A/B.
It trims 2ms from each boundary. The active subset also intersects consecutive
finalizer camera gates permitting normal/manual-control rendering, excludes
frozen gates, trims another 2ms, and requires the complete non-loading frame
interval to fit. Quantiles use nearest rank. It does not equate camera mode,
render dimensions or simulation work between peers.

There are 23 coarse paired windows totaling 550.0019679069519 seconds and
277 active intersections totaling 508.7318551540375 seconds.

| Active Paired Population | Host A | Client B |
| --- | ---: | ---: |
| Fully contained frames | 19748 | 20171 |
| Sum of contained frame intervals, seconds | 499.427 | 499.311 |
| Median, ms | 22.342 | 21.254 |
| p95 / p99, ms | 37.229 / 102.499 | 39.988 / 104.022 |
| Maximum, ms | 152.045 | 168.945 |
| Frames >50ms / >100ms | 681 / 260 | 784 / 304 |
| Time contained in >50ms intervals, seconds | 64.422 | 74.610 |

The client has 103 more >50ms intervals and 10.188 more seconds contained in
such intervals, despite a lower median. These are LateUpdate frame intervals,
not GPU-present measurements or GC-pause durations. Extra whole-frame hitches
are established; their cause and replicated-motion smoothness remain separate
questions. Average frame rate cannot dismiss the user's observation.

### Camera Workload Asymmetry

Pi's paired DemonWall window is UTC 11:37:08.690..11:37:32.870.
Host finalizers: 915, including 851 native/manual and 64 frozen, with
480x270 macro-pixels. Client: 731, including 716 fixture-controlled
2560x1440 macro-pixels and 15 native. The area ratio is 28.444, not a measured
GPU-cost multiplier. This is fixture behavior, not proof of default-product
camera behavior.

The coordinator independently counted the HighPriest window,
UTC 11:38:13.104..11:39:01.014: A has 1707 finalizers, all 994x560;
B has 1617 at 994x560 and 59 frozen at 480x270, with 30 size transitions.
`tests/RealPlayRoomCamera.cs` confirms native manual/frozen gates can yield
control differently, while the finalizer restores logical state but retains
the chosen physical render pose for the frame. Equal window sizes are not
equal render workloads. This demonstrates a confound and visible zoom
discontinuity risk, not the sole cause of all reported stutter.

### Remaining Timing And Cost Leads

- `src/EtgMultiplayerSampleHistory.cs:98` forces non-increasing sample times
  to newest+0.1 seconds. `src/EtgMultiplayerMod.cs:3513` uses application-time
  history while freshness uses arrival time. Same-update batches can therefore
  advance history into the future; native occurrence/cost is not yet measured.
- `src/EtgMultiplayerSampleHistory.cs:143` extrapolates from the newest sample
  rather than rendering a delayed, bracketed pair. Parent motion and latest
  child offsets use different clocks. These are motion-quality hypotheses,
  not proved causes of the measured frame stalls.
- Repeated `IsPerpendicular` setters invoke native `ForceBuild`; native arrays
  may be reused, so a setter call is not proof of per-call array allocation.
  Some paths intentionally need the rebuild to restore material state.
- Current-Update work is compared with a previous-frame interval in emitted
  burst telemetry. Do not treat plugin>frame records as valid per-frame cost
  attribution. Saturated histogram buckets are lower bounds, not exact tails.
- A proposed bounded frame-ID/UTC motion-to-present trace must retain workload,
  diagnostics and quality, and requires a newly reviewed fixture. No such run
  or instrumentation change has been performed.

## Other Confirmed Failures And Leads

All paths below are current product source or logs under this native run.
Source defects are not automatically explanations for downing or every hitch.

- Bashellisk: `A/BepInEx/LogOutput.log:3366` observation and
  `B/BepInEx/LogOutput.log:4299` admission fail with
  `Bashellisk catalog material entry unavailable`. The exact offending table
  slot is not recorded. Do not simply skip null slots or weaken admission.
- Wall: `A/BepInEx/LogOutput.log:7782` reports
  `DemonWall captured resource not represented`. The offending identity remains
  unproved; the prior seventh-part change is not native acceptance.
- Statue: eight client `Statue trail authored node count mismatch enemy=4`
  errors begin at `B/BepInEx/LogOutput.log:11928`. Level changes before live VFX
  replacement and repeated view recreation are plausible source mechanisms;
  the rejected packet's exact generation is not logged.
- Goop Applied: `src/EtgMultiplayerWorld.cs:633` host client-packet routing
  omits Applied, while the hosting branch in the client-world receiver is
  unreachable on the normal enveloped host path. The aggregate handler exists.
- Goop false completion: baseline 11 reports wanted=2617/covered=2615 at
  `B/BepInEx/LogOutput.log:8664`, then Applied at line 8668. Independent review
  of `src/EtgMultiplayerGoopBaseline.cs:1510` confirms keep state is cleared on
  incomplete coverage; the next empty install tick can replace coverage with
  0/0 while retaining old seen/written counts.
- Goop budget: `src/EtgMultiplayerGoopBaseline.cs:1289` samples seconds but
  line 1465 compares against `GoopBaselineMaxChunkMilliseconds * 4f`.
  With the constant 4f, that is 16 seconds, not 16ms. The 192-cell bound remains;
  keep construction/final coverage also need a complete budget review.
  Reported peak 79.9ms is cumulative, not many independently measured stalls.

The original 19:00 source-review messages are preserved in
`review/pi-source-wave-1900/`. New network/runtime/performance reviews and
the guide review are preserved in `review/pi-postrun-wave/`.
The zero-loss overlapping-beam-generation starvation reproduction, fragment
validation allocation, scoped effect lease and other source findings remain
open alongside these native failures. None was patched during the frozen run.

## Visual Review Qualification

The original OMP review's broad PASS claims were withdrawn: a spiral is not
a muzzle flash, an absent body is not a complete segmented death, and one
visible beam is not continuity. Its Dragun-death interpretation was retracted.

Retry `ctx_52d1f5f79070` settled and was released, but its ASCII-derived visual
claims and KEEP2580/2824 canonical proposal were not accepted. It does not
prove dense actual-pixel review or compact retention; its low-confidence
deletions and blanket whole-room keeps are unsuitable. No images were viewed
by the coordinator or deleted. Retention and qualified visual acceptance
remain open; worker lifecycle success is not content acceptance.

## Scope

The modding-guide findings are recorded separately in
`modding-guide-reuse-20261008.md`. The requested Isaac-style architecture
comparison is analysis only and is not authorization to replace this design.

All 83 requirements remain applicable, with 16 closed / 67 open. Ordinary
and hidden routes, NPCs, special enemies, statistics, endings, real networks,
four-player cases, and same-freeze ABBA with two floors and 32 valid
strengthened actions on each peer remain required. This record closes no
native boss, stutter, storage-isolation or full-goal requirement.
