# V47 Recovery, Ownership And Authorized Baseline

V47 is an incremental checkpoint, not completion of the synchronization goal.
The last accepted predecessor is V45. V46 was not accepted; no historical
failure is relabeled or omitted to manufacture an intervening checkpoint.
Publication requires both independent reviews, `verify-audit-v47.py`, the
matrix/progress publication, and `verify-checkpoint-v47.py` to pass.

## Candidate

- Protocol 131; 287 product sources and 17 genuine API references.
- DLL SHA256:
  `E56190E175BC519061DBAAE92A676588A78CFA72910E562F26785E15AD42E457`.
- Build: `build-checkpoint-world-reload-20261011-1740/result.json`.
- Exact delta from V45: six added sources, 19 changed sources, none removed.
  The integration record binds the complete named/hash delta.
- The increments cover recovery commit and completion ownership, nonce-bound
  handshakes, layout receipts, native-failure quarantine, reliable identity,
  player-shot production and leases, shrine transactions, environment identity,
  and checkpoint floor restoration. These are bounded proofs, not per-resource
  or whole-mechanism closeout.

Host checkpoint restoration now invalidates the retained mutable client world,
even when scene and seed agree. The ordinary native load and input-unlock path
must complete. No native arrival lock is cleared by the mod, readiness is not
forced, and checkpoint/native owner checks remain required.

## Observer Contracts

The launcher now runs the world validator in the HostRestart branch. Its target
checkpoint hash must match both the on-disk world checkpoint and the accepted
host/client restart receipts. The observer sees both native Break overloads.
Restored static snapshots use the existing paired-ready, two-second native
settling phase; exact object and topology equality remain mandatory.

Frozen before/after counterexamples cover the unreachable gate, a
self-consistent but unrelated checkpoint, and pending native break animation.
The host contract has 760 checks and the world contract has 773 checks.
Current floor controls have 237 checks; the missing host-continuation flag
mutant is rejected. Two independent host-tick guard mutants each fail the
corresponding added assertion in the 85-case nonce control.

## Current Product Controls

`v47-gates-after-20261011-185222-405/result.json` records all 13 current suites:
income 65, equipment 479, post-inventory 90, host continuation 63, nonce 85,
completion 244, layout 41, environment 50, shot lease/identity 80, shot
production 74, shrine transactions 153, shrine identity 42, and floors 237.
Every suite compiles and reports zero failures. Additional controls cover
reliable identity 245, recovery 30/114/51/80, and 339 audit-tool tests.

Projected product methods are bound to frozen current sources and compiled
artifacts. Native engine, transport, persistence, and scene fixture boundaries
remain explicit. Historical before/after and mutation evidence is retained as
historical evidence, not asserted against subsequently changed source paths.

Additional current controls cover Goop (33), NPC transactions (348 ledger/wire
and 114 native-boundary cases, with 31 rejected compiled mutants), and the
four-file coverage gap. `v47gc-194653005/result.json` records 174 NPC contribution
and durable-host-storage checks plus 17 actual foyer recovery checks. The
old-format and uncleared-preparation compiled mutants each fail three assertions.
Only private fixture copies were corrected for client journal version 11;
the original shared test failure and both failed local driver attempts remain.

## Native Evidence

The current DLL passes the complete three-floor HostRestartWorld run
`../../build/real-play-20261011-180224-020/result.json`, using the frozen
COMPILE_ONLY candidate from `../../build/real-play-20261011-180159-716`.
Both peers restore the checkpoint target, agree on native objects and topology,
and continue to the next floor. Three owned processes are finalized, one host
interruption is recorded, and finalization/fault checks pass.

OMP directly reviewed 17 images in
`host-world-visual-review-20261011-180732/result.json`.
The coordinator did not view the images.

The requested fresh client RecoveryRestart run
`../../build/real-play-20261011-173120-509/result.json` also passed, with its
separate OMP review. It used the earlier `0D08C7B5...` DLL and is explicitly not
represented as a current-DLL client-restart run.

All failed native runs remain failed, including
`../../build/real-play-20261011-171314-696` and
`../../build/real-play-20261011-175005-224`.
Native tests allowed save changes and did not prove native isolation. There
was no formal plugin deployment, forced readiness, or ownership bypass.

## Scoped Baseline Reset

The new audit is `../sync-audit-20261011-185540-814`.
Its `baseline-reset-record.json` records the new authorization in user message
m00781, the two immutable confirmation records, time, exact paths, measured
hashes, and 60 checks. Only the 12 confirmed changed files and two PID19620 logs
receive the authorized current-hash comparison baseline. The 92 previously
acknowledged absent paths remain separately accounted for; they are not a new
waiver. Original log provenance did not establish historical byte equality.

The original failed `../sync-audit-20261010-203940-539` and subsequent failed
`../sync-audit-20261011-180612-489` remain frozen. Their exact complete file sets
and hashes are bound by `frozen-failures-before.json` and checked again during
integration and postpublication validation. The superseded incomplete
`../sync-audit-20261011-183916-105` is also retained.

No file was restored, no log deleted, no save reset, and no future or unrelated
drift was authorized. The unchanged protected-baseline gate passes against the
new snapshot. All other protection, process, fault, and finalization gates remain.

## Audit And Remaining Scope

The audit passes nine stages, a complete forced repeat, 22 tool-validation
assertions, three artifact repeat comparisons, all 16 final gates, and ten final
repeat comparisons. Initial reuse executes eight commands; full forced repeat
executes ten, including both resource stages.

SQLite is a `cacheOnly` artifact, not a declared deterministic stage output.
Its current bytes must match the current manifest exactly. The independent
review also measured a physical-cache change across rebuild: SHA256
`6A4F3F029B4BEE903E5B8421021B64E6D9D9D50BCB81E891CDB23615B8BB0EAF`
became `3B0949F8684AD68898967D49C9E2A82C7E69DE51910F9DF9ECE41AA3B6404E5F`
at the same 3,898,228,736-byte size. This limitation and the review's earlier
failed attempts remain recorded. The existing current-cache integrity gate and
all nine declared-output repeat comparisons are unchanged; no physical-cache
repeatability is claimed.

Counts are 379,556 inventory observations, 1,353,035 relations, 86,358 coverage
rows, and 168,862 unresolved observations. All 49 prior findings retain their
states, with five bounded source-evidence findings added. None of these counts
is the independent semantic denominator.

All eight groups remain open, the semantic denominator is unknown, and terminal
items remain zero. Continue every item in section 6 of
`goal-continuation-v46-candidate-20261011-1330.txt`: recovery terminal effects,
partial failures and persistence; ordinary shots, budgets, leases and seat
reuse; transactions and shrines; companions, synergies, orbitals, followers and
hovering guns; Phantom Agunim ownership; full native audio pose, registration,
setter/RTPC/play identity, overflow, reconnect and audibility; and every other
player-visible synchronization mechanism. Each requires exact producer,
transport, consumer, owner, cleanup, resource and ten-fault evidence.

The next shot increment already has a real current-product counterexample:
`pi-shot-next-20261011-190935-083/before-01/result.json` compiles the unchanged
producer, receiver and native catch path, passes the 74 prior controls, and
fails eight of 87 total checks. Native AI ownership transfer leaves an old
player visual/lease alive, including backpressure and same-object reacquisition.
This remains OPEN in V47. Its owned-only proposed fix is not part of the V47
DLL, and neither native Unity nor full shot synchronization is claimed.
