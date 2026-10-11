# Protocol 115 Diagnostic Candidate Review

2026-10-08. Incremental source review for the next unified diagnostic,
not native acceptance, a completed Pi review or formal deployment.
All 83 audit rows were read, including their basis and next checks.
Their implementation states remain 16 accepted and 67 open, including
stopped SAFE-01. GOAL.md and its applicable historical criteria remain
the acceptance authority.

## Reviewed Identity

- Product: `81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
- Protocol: 115.
- Build evidence: `build/protocol115-build-20261008-182844-864`.
- Prior diagnostic baseline: `build/bossrush-batch-20261008-105416-258`.
- Initial review comparison: all 1497 baseline entries accounted for,
  1443 unchanged, 54 changed, zero missing and zero invalid baseline
  snapshot hashes. This count precedes this review's documentation,
  audit-identity and freezer edits.
- Initial additions: 36 source/test/tool/document files, including 18
  Python tools excluded by the older freezer. These are not all newly
  authored work. No gameplay fixture source changed against R90.
- Product accounting: 252 unchanged sources, 18 changed and one added,
  covering all 271 current sources. All 353 recorded compile inputs were
  rehashed after the review and still match the successful BuildOnly.

The existing freezer's extension list now includes Python and C++ sources.
It still validates the reviewed product identity, checks for running EtG,
copies the existing baseline/current union and verifies source/copy hashes.
It does not build, deploy or launch. This closes the source-snapshot omission,
not a gameplay defect. Final freeze counts must come from the actual manifest.

## Product Review

The reviewed product delta consists of six Bashellisk modules plus the new
material module, four DemonWall modules, two beam modules, three Mine trail
modules, Mod, Profiler and Protocol. Actual diffs and source were read; stale
CodeGraph entries were not treated as current implementation.

Bashellisk now binds authored enemy resources on both peers, captures the
admitted material state into optional B9 records, and uses per-view owned
material instances. Exact source/platform/table identities, supported shader
schemas, finite values and strict legacy admission remain enforced. Particle
records cannot carry sprite material descriptors. Mixed-frame assembly rejects
contradictions without allowing the same sequence to reopen. Capture and
display cleanup dispose owned resources without destroying borrowed assets.

Pool lease retirement follows the actual SpawnManager/PrefabPool boundaries,
including direct pool and FIFO reuse. Detached children remain independently
observed; an attached retired subtree cannot be sampled under an old identity.
New admission stages its bindings before commit, and reused objects receive
fresh part IDs. The 128 effect-spawn lifetime, 255 part-ID and 32 capture bounds
remain. Client replicas contain no native AI, damaging death controller,
reward logic or autonomous particle clock.

One material-loss hypothesis was rejected during review. Although unchanged
`SetSprite` can return early after a legacy NONE binding is cleared,
the actual view then sets `IsPerpendicular`. The shipped setter calls
`ForceBuild`, whose `Build` calls `UpdateMaterial` for both plain and clipped
sprites. Thus the subsequent native call restores the binding. No product
change was made for that hypothesis; simplified setter stand-ins are not
proof of native behavior.

DemonWall admits the exact seventh authored shadow and its material identity,
not arbitrary unknown renderers. The pure view owns override materials and
preserves depth, sorting and cleanup. Its complete frame uses a single packet;
the fragmented pending-conflict issue does not apply to that replay path.

Beam geometry retains independent native vertex and index capacities, including
degenerate capacity padding. Exact duplicate slices are compared without
writing or refreshing receipt time; contradictory pending headers or payloads
are rejected through that sequence. Finite geometry, bounds and existing
pending/display limits remain. These fixes apply to both Beholster and
BossDoorMimic; they do not prove either native laser is now continuously visible.

Mine trail sampling narrowly recognizes the observed collapsed initial/reuse
geometry without accepting arbitrary NaN UVs. Replay contradictions discard
pending assembly while preserving the previous complete frame and timestamp.
Invalid or foreign owner/template traffic does not poison an admitted frame.
All nine vertex fields use exact bit comparison, including signed zero.
Packet format, sender quality, bandwidth bounds and deadlines are unchanged.

Governor report formatting moved from every update into actual PERF report
consumption. EndFrame, ProfileFrame and TickLog order, counters, sampling and
the 30-second report gate are unchanged. Removing unused formatting is not a
measured native stutter improvement or proof that GC caused the earlier stalls.

## Fixture And Evidence Review

The coverage analyzer's changed settlement test matches the unchanged native
fixture: the host must observe native victory; every peer must reach accepted
reason-2 settlement, visible completion, the final route/room and a living
primary player, with no local down, live enemies or loading. A client's lack
of a local native ending is not a missing host settlement. Payment bypass is
still explicitly diagnostic and cannot pass native payment acceptance.
`fullAcceptancePassed` remains false. Reanalysis uses a separate output
directory and cannot replace the original raw failure.

`build/fullrun-coverage-test-20261008-184457-767` passed 104 checks and
six mutations, with synthetic receipts, not Unity execution. The full
protocol regression and independently checked source/API identities are
recorded in `docs/protocol115-preflight-20261008.md`.

Additional current-protocol lifecycle evidence:

| Evidence under `build/` | Scope |
| --- | --- |
| `bashellisk-death-capture-20261008-184659-722` | 22 capture checks, 66 lease checks, 17 complete mutants, seven native API reflection contracts; 12 source pairs and two loaded API assemblies |
| `bashellisk-death-visual-20261008-184659-620` | 89 integration checks/18 complete mutants, 31 diagnostics/15 complete mutants; legacy visual 54/17 first-failure checks and 40 particle checks; 13 source pairs and ten API assemblies |
| `bashellisk-death-transport-20261008-184700-100` | 49 checks/ten first-failing-assertion mutants, including resource disposal without a constructed view; ten source pairs and ten API assemblies |
| `bashellisk-death-lifecycle-20261008-184702-615` | 13 actual joint transport/resource/view lifecycle checks; 11 source pairs |

`incremental-regression-audit.json` in the build evidence directory independently
checks those source/snapshot/API hashes and complete mutant exit/count/failure
fields. No drift was found. API compilation/reflection does not execute
Harmony hooks, Unity, GPU rendering or real network delivery. First-failure
mutants are not represented as completing all baseline checks.

## Decision And Limits

### Compile Gate Completed At 18:57

The existing `tests/run_real_play_probe.ps1` completed without `LaunchGame` or
`UserAuthorizedLive`, using the reviewed BossRush/Direct, two-role, five-floor
diagnostic configuration and both full-unlock saves:
`build/real-play-20261008-185413-999`. The result is `COMPILE_ONLY`, with zero
launched processes and no failure. Fixture SHA256:
`D0E57E5D735D80A1ACFF24AAB0E7F41832764FC02BD9D62F815051B2EFAC4C37`.

`compile-input-audit.json` independently checked all 49 frozen inputs
(48 source-backed and one generated network plan), both save source/snapshot/
destination triples, and nine probe-regression sources. No drift was found.
Both roles use `SlotA.save` SHA256
`828EA95C14B60367BB18EFF46BD532DA1DE260CE277034E1991F9C970D81E8D9`.
The five formal files were unchanged; process finalization has no processes
or failures, and the save comparison has no changed/missing/added/metadata
entries. This compile-only result is not isolation or native execution proof.

`build/bossrush-probe-20261008-185435-313` passed 162 probe checks and 29
probe mutations. Its separately compiled actual victory/settlement methods
passed 69 checks; all 34 victory mutants exited 1, completed all 69 checks and
reported failures. The recorded fixture hash matches the compiled fixture.
Harmony and Unity execution are both false. These results clear the offline
compile/regression gate for freezing, not the native acceptance gates below.

This review permits updating only the diagnostic candidate binding and scope
in `tests/goal-audit.json`, then running the existing COMPILE_ONLY gate and
probe regressions before freezing. It does not authorize bypassing a gate,
rebuilding after freeze without re-review, changing acceptance states or
deploying the formal plugin.

R90's native Bashellisk, Mine trail and Wall failures and all user-reported
laser/body/death/muzzle/eye/smoke issues remain open. Unchanged Meduzi/Cannon
code was source-read and covered by the protocol charge/smoke regressions;
the interrupted Pi reviews are still incomplete. No new Pi work was started
before the user's permitted local 19:00 refresh.

The synthetic three-peer smoke case still requires 342 fragments per peer,
admits 384 total and completes zero frames. A maximum Mine trail still uses
67 packets and 75872 inner bytes. Native occupancy/completion must be measured;
no timeout, visual precision, capacity or assertion was weakened.

Use `tests/run_real_play_probe.ps1` for the unified diagnostic, with both
full-unlock test saves and OMP image inspection. Preserve per-run raw results,
process cleanup, formal-file/save comparisons, capture metadata, experience
and coverage reports. Formal hashes unchanged are not isolation proof.
Ordinary/hidden routes, NPCs, special enemies, statistics, endings, default
renderer behavior, matched ABBA with two floors and 32 valid strengthened
actions per peer, and real-network acceptance remain in the full objective.
Boss Rush and the offline suites do not replace any of those requirements.
