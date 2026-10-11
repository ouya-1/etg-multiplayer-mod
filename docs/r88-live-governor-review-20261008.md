# R88 Live Governor And Review Audit

This is an offline candidate and evidence-quality correction, not native
acceptance. All 83 tasks remain 16 closed / 67 open. No formal deployment,
protocol increment, freeze or game launch occurred.

## Live Clock Defect

`FrameWorkGovernor` compares elapsed clocks with millisecond budgets and stream
age thresholds. Its API is not unit-agnostic. The old live callers passed
seconds, while the new smoke and trail hosts passed milliseconds. This both
underreported old phase durations by 1000 and made the new hosts compare a
millisecond timestamp against an outer phase starting in seconds, falsely
exhausting work headroom.

Historical source remains at
`build/cannonbalrog-smoke-20261008-034319-456/EtgMultiplayerMod.cs:1427`:
`workGovernor.BeginFrame(profileFrameStart);` and at lines 1519/1528/1592:
`workGovernor.Enter(FrameWorkGovernor.PhaseBusiness, Time.realtimeSinceStartup);`.
The snapshot hash is
`6B1F4EF98AA9E2F43F6F3DB8E9358F54CCC17B197F3661DE953F769EA91344CA`.

Converted the millisecond clock boundaries in `src/EtgMultiplayerMod.cs`,
`src/EtgMultiplayerProjectiles.cs`, `src/EtgMultiplayerWorld.cs`,
`src/EtgMultiplayerGoopBaseline.cs` and `src/EtgMultiplayerBlanks.cs`.
Looped work reservations read a fresh clock. Kept profiling clocks, packet
deadlines and explicitly seconds-valued pending-byte APIs in seconds.
`src/EtgMultiplayerWorkScheduler.cs` only gained a unit-contract comment;
budgets, algorithms, authority and native gameplay were not relaxed.

## Verification

- `build/work-governor-clocks-20261008-043003-220`: 203 checks, 48 extracted
  actual-source clock boundaries, 96 removed/doubled conversion expression
  counterexamples, zero source drift. Compiles the actual governor and extracted
  expressions, not the whole Mod or Unity scheduler. Counterexamples are not
  96 separately compiled product mutants.
- `build/mine-flayer-trails-20261008-043020-565`: 443 checks, 223 complete
  compiled mutants, 11 source integration guards, real game API compilation.
  Independent audit: 25 source/snapshot pairs, eight API inputs, zero drift
  and zero incomplete mutants.
- `build/cannonbalrog-smoke-20261008-043020-660`: 589 checks, 239 complete
  compiled mutants, six source integration guards, real game API compilation.
  Independent audit: 27 source/snapshot pairs, eight API inputs, zero drift
  and zero incomplete mutants. Every mutant in both suites exited 1 after the
  full baseline check count with at least one assertion failure.
- `build/r88-integrated-build-20261008-043939-976`: full existing
  `build_and_run.ps1 -BuildOnly` exit 0; 262 source hashes and five formal-file
  hashes unchanged, save audit failures empty. Product protocol remains 112,
  SHA256 `368BA0B4E3B2CB30941B6F134A6852EB9AE9159321EEADC64F8648C8261AEC85`.
  This is not a reviewed/frozen runtime identity or isolation proof.

The older `tests/test_r4_contracts.ps1` requires Windows PowerShell 5.1 and a
deployed candidate hash. It was not run or bypassed. The PS7 clock test is a
focused new check, not a claim to replace that whole suite.

## Send Review Qualification

Raw OMP report: `docs/r88-send-chain-review-20261008.md`, task
`task_eace263b02e7`, dispatch `ctx_4058c6c91a93`. The worker read already-edited
sources: its Mod hash `97B399232101BA6641CF122F60193C054E6A4E4500A65F3D2F8960457BB18501`
matches the repaired source. Thus section 8a's current-unit agreement does not
disprove the historical mismatch above. Its claim of no internal unit is wrong.
Other findings require these qualifications:

- F1's three-peer smoke capacity failure is real and remains open: the
  high-entropy case needs 342 fragments per peer, but 12 pumps accept only
  384 total, with zero complete replicas and three expired flights. This was
  already explicitly recorded as failure, not acceptance. The report's
  single-peer, no-governor impossibility claim does not follow: 342 or 358
  packets can fit an ideal 384-attempt window. Native scheduling, cost and loss
  can reduce that window; no positive capacity conclusion follows either.
- F2's claimed universal one-to-five datagrams/frame bound is false.
  `SettleWork` refunds the reservation difference, so zero actual cost can
  permit further reservations even with a 0.01 ms estimate floor. Shared Bulk
  budget can still constrain real throughput. A deliberate 10 ms adapter
  fixture tests denial after expensive work, not measured native send cost.
- F3's common-share contention is a risk, not a measured simultaneous-boss
  starvation result. F4 correctly identifies missing combined live-order,
  multi-chunk throughput coverage; a phase-spend test is not that coverage.
- F5's revision-mismatch marker difference is present but the product revision
  is constant during a session; it is not an established cause of visual loss.
- F6 overstates absent counters: smoke exposes `ExpiredBlobs` and
  `AbortedFlights`; trail exposes `AbortedFlights`. These do not establish
  remote completion or sufficient production reporting.
- F7's hidden-state traffic and F8's receive-side allocations remain relevant
  performance concerns. Neither is measured native frame-time attribution.

Do not increase budgets, weaken deadline tests or call throughput accepted
based on this report. Large-frame completion, actual native occupancy, loss,
cross-lane service, UV/scheduler equivalence and the user's visual failures
still require work before batch freeze and unified native verification.

## R87 Capture Audit

Raw OMP retention report/manifest:
`build/real-play-20261007-203248-829/review/retention-r88/`,
task `task_1af82bc4a749`, dispatch `ctx_595b168ff1a0`.
The coordinator did not view images. The worker's sampled visual observations
do not close any user failure or establish continuity.

`tools/audit_r87_capture_retention.ps1` independently verified all 4496 PNG
hashes/sizes, all 2273 capture receipts and request hashes, and all 2223
top-level duplicate targets. It found 4266 incorrect pair-delta records.
1984 `pairUtc` records, representing 992 distinct pairs, actually exceeded the
claimed 250 ms bound. These counts are records/pairs, not extra PNGs.
For example, the first pair claims zero delta while the original receipts give
55.5878 ms. Filenames and the worker's computed deltas are not capture clocks.

Consequently the proposed dense-source deletion is rejected. Delayed
same-name samples cannot prove same-moment beam/explosion divergence, and a
single matching Priest or eye frame cannot prove full animation correctness.
All original user FAIL labels and statue/Dragun UNCOVERED status remain.
The worker's report also lists helper scripts and an index beyond its two-file
ownership and claims all shell use was PS7; observed terminal reads included
bash. Those process claims are not accepted. Extra artifacts were not deleted.

Duplicate-only cleanup completed through the guarded script:
2223 identical top-level copies removed, 816203808 bytes reclaimed;
all 2273 source PNG hashes and 9541 non-review metadata hashes unchanged.
Evidence: `independent-audit.json` and `duplicate-cleanup.json` in the retention
directory. The manifest is preserved as the pre-cleanup proposal, not rewritten
to hide errors. The script refuses repeat application once the cleanup report
exists; it has no source-capture deletion mode. No recursive deletion was used.
Dense-source retention still needs corrected capture-time pairing and OMP
temporal inspection before further cleanup.

Both OMP dispatches settled and were released; no reclaimable worker remains.
The user-owned old Statue terminal was not managed.
