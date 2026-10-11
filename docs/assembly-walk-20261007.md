# Assembly Walk And Incremental Candidate Review

## Navigation

R82 `build/real-play-20261007-021532-132` failed at the sealed Mine Flayer
doorway. The existing `build/omp-r82-navigation/report.md` contrasts this with
the successful Mine Flayer transition within R81 (not an overall R81 PASS).
Both R82 peers oscillated at the doorway without an assembly commit.
The historical meeting coordinate and first-seal timing remain hypotheses.

The FullRun walk now observes the target room's bound assembly. In gathering
phase it navigates to the published meeting point using normal movement and
collision. It waits at its current position before binding and during boarding,
then resumes the interior goal after commit or native room arrival. A changed
goal invalidates the old path and avoidance hold. The 75-second timeout and
original room/distance completion condition are unchanged. Observation logs
include room, phase, meeting coordinate and player coordinate.

This applies to Mainline, Abbey and BossRush FullRun walks, not just Mine Flayer.
It does not change product readiness, radius, doors, boarding or intro logic.
No gate is created by the observer. A published but inaccessible meeting point
will still fail and needs investigation rather than forced progression.

`tests/test_fullrun_assembly_walk.ps1` extracts the actual helper: nine
behavioral checks, six source integration checks and seven detected mutants.
The old interior-goal mutation fails the recorded sealed-doorway geometry case.
This is an offline model, not a claim to have replayed Unity physics. Native
regression and paired image review are still required.

## Product Review

Reviewed current candidate:
`B9A482D7524182E756FBE7B72DEAFCAAD2CA061525ECC712F9ECE580660D9F3B`.

Compared every existing input in the 222-input
`build/next-round/r82-review-20261007-021326-684/candidate.json` with disk.
Changed entries: product DLL, `src/EtgMultiplayerWorld.cs`, and
`src/EtgMultiplayerCombat.cs`. No input from that manifest was missing.
Compared both source files with the R82 frozen source:

- World: adds `GullOutroWire.Message` to world-bound ingress classification.
  Existing change, retained. Current-DLL ingress test passes 78 checks:
  `build/gull-outro-ingress-20261007-110047-768`.
- Combat: exact body-reference receipt deduplication with floor/reset clearing.
  See `room-death-body-receipts-20261007.md` for counterexample, 339 checks and
  43 mutants. Native pooling/resurrection semantics remain unverified.

Read all 83 audit rows, their current basis and next checks. The World change
affects Gull/death visuals and world-bound network handling; the Combat change
affects room/ending statistics. Neither closes the corresponding visual,
network or ending requirements. No NPC, hidden-route, performance or accepted
task status changes are justified. All 83 statuses remain unchanged.
Protocol remains 109. This is an incremental implementation review, not native
acceptance or a combined live freeze.

An initial compile-only invocation was correctly rejected because the audit
still named the earlier DLL:
`build/real-play-20261007-105843-993`. Zero launches/processes, no process
cleanup failures, empty save differences/failures. Its FAIL and coverage report
are retained, not rewritten. This is not save-isolation evidence.

After the review update, the unchanged unified compile-only command completed:
`build/real-play-20261007-110132-514`, fixture SHA256
`837B1F369AB0C145D30D1CD3B5B1E521FD0B5A8DEB6AB06E1640EF1CB857D71F`.
FullRun BossRush, five floors requested, two roles, seed 892748981, Direct,
bounded/source/single/glcore/room/product/window, 1800-second bound, explicit
payment exception and both full-unlock save directories. No live switches.

Matched fixture gate: `build/bossrush-probe-20261007-110156-417`, 153 checks
and 29 detected mutants. Goal audit: 128 checks, 83 tasks, 16 closed.
Reviewed result, process finalization, formal-files-after, save-after-audit,
experience report and fullrun coverage. COMPILE_ONLY, zero launches/processes,
five formal files unchanged, no save differences/failures. Experience has no
runtime samples; coverage remains UNCOVERED, complete=false. No image inspection
or cleanup was required by this compile-only run. Freeze and live paired
verification remain pending, together with the other GOAL requirements.
