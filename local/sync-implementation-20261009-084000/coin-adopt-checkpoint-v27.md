# v27: announcement receipt and native-to-replica handoff

Scope is the existing full synchronization goal. This checkpoint neither closes a
mechanism family nor reduces the eight-group/full-inventory denominator.
Protocol remains 123. No plugin was deployed and no game was launched.

## Product changes

`HandleCoinAnnounce` now stores an immutable receipt before native template/value
resolution, including rejection, keyed by participant/incarnation/token and floor.
Exact retries return the original coin/revision even after collection; changed
identity fields cannot replace an accepted decision. Moving positions are not
identity fields because the original coin can move during retries. The bounded
512-entry history only prunes obsolete floors, not terminal coins on this floor.

`HandleCoinAdopt` retains the original coin and announcement until the accepted
identity has a matching live object, resource, floor, object registry and grounded
ledger record, or a terminal/complete-cut absence. Missing presentation requests
throttled repair. Adopt no longer invents a grounded ledger allocation. A later
rejection cannot undo a pending acceptance. An original which already is the
registered replica is retained, with its announcement pickup lock released.

## Evidence

All paths below are within this existing ledger, not a new ledger.

- Original snapshot: `coin-adopt-before-src-20261010-002734-717`.
- Matched original: `recovery-coin-adopt-before-v27-final-20261010-004500/result.json`,
  compile 0, tests 1, 55 assertions, 39 failures.
- Expanded intermediate: `recovery-coin-adopt-expanded-v27-20261010-004500/result.json`,
  compile 0, tests 1, 55 assertions, one failure proving the registered-original
  pickup lock remained set. Its failure is retained, not relabeled.
- Final: `recovery-coin-adopt-after-v27-final-20261010-004800/result.json`,
  compile/test 0, the same 55 assertions, zero failures.
- Independent verification: `coin-adopt-review-v27-20261010-005000/result.json`.
  Frozen inputs, actual Roslyn UTF16 member spans, compiler, references, response,
  executable and raw logs checked; twelve compiled actual-product mutations each
  finish all 55 assertions and fail a specified case.
- Real API: `build-coin-adopt-v27-final-20261010-004800/result.json`,
  all 275 current sources, compile 0. This is not Unity execution.
- Audit rules: `audit-tests-coin-adopt-v27-final-20261010-004800/result.json`,
  167 passing tests; F29 remains `source_evidence`, not runtime acceptance.
- Current controls: snapshot80 (004800); order51/admission55/terminal52 (005000);
  identity68/plugin114/live-coins38 (005100); income38/core30 (005200).
  Full paths and raw commands/hashes are recorded in progress and matrix evidence.

## Fault scope and exceptions

| Fault | Current evidence | Still open |
| --- | --- | --- |
| Loss | Missing Spawn leaves original/retry; actual later Spawn or terminal baseline resolves it | Socket loss and automatic retry timer |
| Duplication | Same receipt before/after terminal, repeated Adopt, no second wallet credit | Live network duplicate bursts |
| Reordering | Actual host Announce -> client Adopt before Spawn/baseline -> host retry | Cross-channel envelope scheduling |
| Delay | Accepted pending identity cannot be replaced by later rejection | Real-time latency distribution |
| Congestion | 512 current-floor decisions retained; overflow cannot remint | Transport backpressure |
| Disconnect | Pending original survives missing presentation; no completion invented | Actual disconnect/reconnect lifecycle |
| Reconnect | Participant and incarnation tokens remain distinct | Reconnect identity negotiation |
| Floor transition | Only obsolete-floor receipts reclaimed | Actual load and old-envelope rejection |
| Wrap | Zero revision refused, no local revision allocation by Adopt | Announcement token exhaustion and all sender counters |
| Stale/conflicting input | Changed resource/amount/source/ordinal rejected; missing registry/floor/resource held | Authenticated envelope/parser integration |

Exceptions include explicit rejection restoring the native path, moving-position
retry identity, terminal-before-adoption, installed-cut absence, and a native
original which already is the registered replica. Cut advancement is supplied by
the fixture through the actual baseline builder/installer; this does not prove a
production host cut producer. Native template allocation, flight, pickup latch,
transport delivery, journal I/O and peer identity negotiation are fixture bounds.
The full recovery and snapshot controls exercise their own documented bounds.

## Authorized isolated probe

Before launch, prove the new pair's paths and live processes are disjoint from
the stopped isolation research, separate both save/config roots from production,
freeze source/compiler/DLL/native bridge hashes, and establish a rollback point.
Do not modify or launch the formal installed plugin or restart stopped research.

On a verified pair, delay/drop Spawn while delivering Adopt, collect before a
replayed announcement, duplicate/conflict the same token, exhaust receipt history,
cross a floor and reconnect with replacement incarnation. Observe native object
IDs, pickup locks, registry/terminal revisions, receipt IDs, wallet deltas and
actual retry/repair packets on both ends. Include pooled-object reuse, the
already-registered original exception and the ten faults above. Any isolation
or save-path mismatch aborts before gameplay and rolls back only the new pair.
No such execution is claimed by this checkpoint.

## Protection and remaining work

Raw protection exit remains 1 for the exact 92 user-confirmed historical build
deletions. `protection-comparison-v27.json` must prove exact path/before/after
equality to the approved v19 report; no new changes are waived.

Production terminal-capacity relief and host refusal paths, grants without wire
terminal revisions, baseline cut lifecycle, full currency-source authority,
audio delivery/playback, the other group/item work, semantic denominator and
isolated native acceptance remain open. The valid v22 full audit is frozen old
evidence and must be refreshed for v23-v27. No scoped closeout row or full item
is newly closed here.
