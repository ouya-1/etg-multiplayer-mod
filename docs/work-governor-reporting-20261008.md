# Work Governor Reporting Candidate

## Current Status

2026-10-08 17:55 local: offline candidate only. The recurring client combat
stutter remains open. No game, Pi worker, formal deployment, protocol update,
freeze or native acceptance occurred in this step.

The coordinator continued the interrupted Pi performance finding from
`docs/pi-review-wave-20261008.md`. The previous lease checkpoint was real
progress; this step does not replace the full 83-item goal or the concentrated
boss repair, review and unified native-test sequence.

## Source Change

Previously `EtgMultiplayerPlugin.Update` called
`PerfSetWorkGovernorLine(workGovernor.ReportLine())` after every `EndFrame`.
Only `PerfLine("PERF")` consumed that cache, behind the existing 30-second
`PerfFrame` report gate. Actual source search found no off-cycle cache reader.
`FrameWorkGovernor.ReportLine` constructs a StringBuilder and contains 42
explicit numeric `ToString` calls.

The change removes that Update call and the unused cache/setter. `PerfLine`
now appends `workGovernor.ReportLine()` directly. The complete governor source
is unchanged, including all scheduling, accounting, budget and output fields.
`EndFrame` still precedes `ProfileFrame`. The report interval, first-window
priming, reset, profiling/report toggles, loading exclusion, frame ring,
histograms, frame-series dumps, CPU sampling and log failure behavior are not
changed. No diagnostic cadence or evidence fields were reduced.

An independent diff against the first red snapshot confirms only these
reporting changes in `src/EtgMultiplayerMod.cs` and
`src/EtgMultiplayerProfiler.cs`.

## Focused Evidence

Run `tests/test_work_governor_reporting.ps1` in PS7, without parameters.
It does not launch the game or support skipping mutations.

- Original product: `build/work-governor-reporting-20261008-174814-824`,
  39 checks, 24 failures. Unsent, disabled, loading and first-window frames
  still formatted governor text.
- First fixed baseline: `build/work-governor-reporting-20261008-174955-548`,
  39 checks, zero failures.
- Final: `build/work-governor-reporting-20261008-175355-847`,
  43 checks, 14 compiled source mutants, four wiring checks.
- All 14 mutants exited 1, completed all 43 checks, produced the specified
  failing assertion and no `UNEXPECTED`. One development run correctly
  rejected an inaccurate expected-failure label for the reset mutant;
  the label was corrected to `reset boundary remains quiet`, with no assertion
  removed or weakened.
- Five source/snapshot pairs and both generated-source hashes were
  independently checked with zero drift.

The harness extracts the actual Update reporting tail, `ProfileFrame`,
`PerfFrame`, `PerfLine`, `PerfReset`, `PerfBucket`, `PerfQuantile` and all seven
related reporting constants. It compiles the complete actual governor, adding
only a report-entry counter. A whole-Update check also rejects formatting
outside the extracted tail. Clock, Unity loading state, unrelated telemetry
and log sinks are stand-ins, not a claim of whole-Mod or Unity execution.

Coverage includes exact and near deadlines, disabled reports/profiling,
reenabling, reset, initial and mid-session loading, large gaps, duplicate
timestamps, failure propagation and advanced deadlines, current closed-frame
state, retained frame/ring/work counts, frame-series/stats cadence, slow-frame
visibility, direct fresh reports and en-US/fr-FR output suffixes.

The deterministic 3601-frame, 60-Hz clock sequence produced exactly two
governor report calls, with all 3601 samples and governor frames retained.
This is a call-count result, not an allocation-byte benchmark, native FPS
measurement or GC-pause attribution.

## Adjacent Verification

| Check | Evidence | Result and Limit |
| --- | --- | --- |
| Profiler sampling | `build/profiler-sampling-20261008-175239-629` | 30 checks; actual sampling methods with stand-ins |
| Sampling mutations | `build/profiler-sampling-20261008-175355-920`, `175356-259`, `175356-434`, `175356-624`, `175356-830`, `175357-007` under the same `build/profiler-sampling-20261008-` prefix | All six expected regressions; existing first-failure harness, not 30 checks per mutant |
| Combat profiling | `build/combat-profile-20261008-175239-606` | 29 checks, eight mutants, five wiring checks |
| Governor clocks | `build/work-governor-clocks-20261008-175355-895` | 215 checks, 51 callsites, 102 clock-expression counterexamples; 12 source pairs independently checked without drift |
| Full product | `build_and_run.ps1 -BuildOnly` | Exit 0, `BUILD-OK NOT-DEPLOYED`; existing warnings; no native execution |

The clock counterexamples are extracted expressions, not 102 compiled product
mutants. Sampling mutation evidence remains first-failure rather than being
relabelled as complete-check mutation coverage.

## Identities

SHA256 values at this checkpoint:

| Artifact | SHA256 |
| --- | --- |
| `src/EtgMultiplayerMod.cs` | `67CA2200CE05C7AEE6DDAA47A4F3D60099D7F4469343D4225BD33DD84FFD78DF` |
| `src/EtgMultiplayerProfiler.cs` | `E2CF613B6D074B20F63474065E02CA1A0E65F29C316A147AA65C3664ED596A25` |
| `src/EtgMultiplayerWorkScheduler.cs` (unchanged) | `73BB39037CFC1CB93B07E3B8999CA15A4194181414655BD4F6EB6AD71230DCA3` |
| `tests/WorkGovernorReportingTests.cs` | `CA0BA6E074D95387FD6CBF07CF42D04BE47B39C6674ADA5DBCEDE386DDB2D784` |
| `tests/test_work_governor_reporting.ps1` | `2DE22E9A925AFDCDC5C37C0D2665A204672D4ED4D1786707BEAF0A3C0FFF64C5` |
| Final generated baseline | `B2A6CAEC344F5B95E6D4E2F2F6B2E581A6FC14A71CDB53A7C9886E633723D4EB` |
| Instrumented governor | `92F63D95A715784634DFBD3711B307C71CA0C5F111731C14518F303590F0C8D7` |
| Unfrozen `build/EtgMultiplayerMod.dll` | `101E99874E05A581C684EA55C2E6F1838A47CBEA2B3A43D05991C40B53732C56` |
| Formal `../BepInEx/plugins/EtgMultiplayerMod.dll` (unchanged) | `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4` |

Protocol remains 114. `tests/goal-audit.json` still reviews R90 product
`3440FA6A18481703143C103189FADCBDBF7472962556BBA513B1E94D771F2B92`,
not this candidate. The successful build does not authorize a new run.

## Remaining Acceptance

R87 and R90 combat subsets used different products/routes/durations. Their
GC-coincident slow frames neither prove this formatting was the cause nor
measure improvement from this candidate. Keep the original user failures.

The batch still requires review, coordinated protocol upgrade for pending
wire changes, freeze and the existing `tests/run_real_play_probe.ps1` entry.
Matched native performance evidence must preserve same-freeze ABBA, at least
two floors and 32 valid strengthened actions per peer, real network and
smoke/trail bandwidth requirements. All ordinary/hidden routes, NPCs, special
enemies, statistics and endings remain in scope. All 83 items retain their
current states: 16 closed, 67 open including stopped SAFE-01.
