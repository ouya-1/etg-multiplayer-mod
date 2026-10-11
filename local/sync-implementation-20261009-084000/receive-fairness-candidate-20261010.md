# Receive Fairness Offline Candidate

Status: not published; published checkpoint remains V45. All eight groups remain
open, independent semantic denominator unknown, terminal items zero. This closes
neither clock-and-budget nor the complete synchronization goal.

## Product Change

Only `src/EtgMultiplayerMod.cs` changes relative to the 281-source freeze
`receive-fairness-before-src-20261010-223502-774`. That freeze contains the
unpublished recovery and goop candidates, and matches
`build-goop-step-20261010-2215/result.json`. Protocol 127 is unchanged.

Previously deferred datagrams monopolized the receive pump before native reads.
A backlog of expensive handlers could delay fresh critical traffic until the
entire backlog drained. Control messages also lacked soft-budget exemption.

The pump now alternates buffered and fresh work under the same 200-attempt,
200-processed and 3ms hard limits. Its lane preference survives across frames,
so one over-budget handler does not always select the same lane next frame.
Empty native input ends only that lane. Rejected packets and unauthorized
deferred entries still consume attempts. Native staging/physical-read accounting
retains its independent cap.

Current transport-policy Control entries are soft-budget exempt; unknown opcodes
are not promoted. Non-exempt new packets join any existing backlog even before
the soft deadline, preserving their FIFO order. Critical traffic can overtake
ordinary backlog, as the existing exemption contract already permits. Buffer
count/byte caps, loss-intolerant overflow escalation, peer handles, arrival
timestamps and dequeue-time Steam authorization checks remain in force.

An already full deferred queue can now receive new traffic before being drained.
The existing overflow branch is therefore reachable; no claim of lossless
delivery is made. Tests distinguish replaceable state loss from reliable
checkpoint loss and require the latter to be reported. Per-peer admission and
application-level repair remain part of the full task.

## Evidence

- Matched 38 actual-product checks, before 26 assertion failures, after zero:
  `receive-fairness-final-before-20261010-225325-316/result.json`;
  `receive-fairness-final-after-20261010-225325-374/result.json`.
- Independent source/extraction/build binding and 13 compiled mutants:
  `receive-fairness-review-20261010-2258/result.json`.
- Full 281-source game-API compile:
  `build-receive-fairness-final-20261010-2252/result.json`.
- 297 existing audit-tool tests:
  `audit-tests-receive-fairness-initial/result.json`.
- Shared controls, 30/114/51/80 checks:
  `recovery-receive-fairness-controls/result.json`,
  `recovery-plugin-receive-fairness-controls/result.json`,
  `recovery-coin-grant-receive-fairness-controls/result.json`,
  `recovery-coin-snapshot-receive-fairness-controls/result.json`.
- Independent candidate entry: `verify-receive-fairness-candidate.py`.

The runner freezes 29 inputs and compiler outputs; 21 compiler source inputs
include real wire/policy modules and unmodified Roslyn spans of the real pump.
The clock, dispatch sink, authorization lookup and transport/staging boundaries
are explicit stand-ins. No sockets, Steam native runtime, Unity or gameplay
application were executed. Threshold checks are not native p99 measurements.

Initial extraction/compiler failures (alias location, framework references,
fixture PeerHandle construction) are retained. The intermediate one-test failure
used loss-tolerant RunStats as a reliable-overflow witness; final fixtures use
the actual reliable Checkpoint policy and separately test RunStats. Historical
V01 claims that native overflow is unreachable no longer describe this pump and
are not reused as current evidence.

## Fault Scope And Remaining Work

Reordering: ordinary queue order is tested; permitted critical overtaking is
explicit. Loss and budget saturation: caps, refusal, empty/fatal and overflow
accounting are tested. Owner disappearance: dequeue authorization and selective
peer purge are tested. Arrival age is preserved, not renewed during deferral.
Conflict duplicates and sequence wrap belong to message handlers, not this
byte-opaque scheduler; their application contracts are not established here.
Pool reuse, floor changes and reconnect still require real adapter/handler
integration and exact message namespace tests. Per-peer fairness, admission
under saturation and full native performance remain open.

The six cumulative source changes since V45 also include RecoveryJournal,
RecoveryState, Reconnect, Restart and Goop; their earlier evidence remains
historical, not re-labelled as current full integration. Audio native pose,
RTPC, live-playing and recovery baselines, all remaining review findings, exact
per-item inventory coverage and isolated two-end acceptance remain required.

## Protection

`protection-receive-fairness-final.json` preserves raw exit 1:
27275 checked, 59 editable paths, 104 violations. Candidate verification compares
all records with the retained 92 historical deletions plus 12 unconfirmed formal
runtime changes from 20:52-20:57. It also rehashes the 14 captured formal files
and failed V46 audit evidence. No new exception, formal write, rollback,
deployment or game launch is authorized by this note.

The failed `local/sync-audit-20261010-203940-539` remains immutable and is not
re-finalized. No V46 matrix is published. Referenced failed-audit caches remain
protected; cleanup uses the existing version-2 storage entrypoint.

Final independent result:
`receive-fairness-validation-20261010-230305-476193/result.json`,
`PASS_OFFLINE_CANDIDATE_NOT_ACCEPTED`, 47 verification checks.
The standard cleanup command completed with exit 0 and three
`NOTHING_TO_REMOVE` results; zero files removed this task.
