# Floor Coordinator Checkpoint

Protocol 122 unchanged. Full goal remains in progress. The preceding work made
product progress, not merely a wait: the client lobby Begin path now uses
ExplicitFloorRecoveryReady before releasing its own input lock.

## Current Evidence

- `local/floor-readiness-regression-20261009-223229-097`: immediate pre-fix,
  142 checks, four failures (zero layout, active waiter, stale epoch, stale floor).
- `local/floor-readiness-regression-20261009-223300-325`: identical integrated
  fixture/common input, 142 checks, zero failures after the one-line gate fix.
- `local/floor-readiness-regression-20261009-223649-154`: authorized original
  floor sources with current common sources/fixture, 137 checks, 28 failures.
- `local/floor-readiness-regression-20261009-223649-116`: current floor sources,
  same common/fixture, 137 checks, zero failures.
- `local/floor-readiness-scheduler-20261009-222843-836`: 27 checks.
- `build/bossrush-floors-20261009-222843-854`: 207 checks, 16 killed mutants.
- `build/floor-transition-trace-20261009-222843-941`: 42 checks, 19 killed mutants.
- `local/floor-readiness-native-20261009-223649-171`: genuine game API build,
  273 sources, 48 passing IL assertions, no source drift or protected changes.
  Candidate SHA256 D1949D2E5607620DDF3168AD9A5ACD78FC35C5FCEB55925A7E9433ACBC7202AB.
- `local/floor-readiness-report-20261009-224008-238/incremental-audit.json`:
  current coordinator verification of source snapshots, raw output, executables,
  API identities, protocol and exact Roslyn syntax spans. Both product and
  three extracted GameManager algorithms are checked against frozen sources.
- `local/sync-implementation-20261009-084000/audit-tests-floor-client-v21`:
  137 tests pass. F24 is a source-evidence-only rule, not a runtime promotion.

The current handler receives an already shape-validated first-floor Begin
packet. FoyerLobbyRules rejects wrong floor/revision. No redundant wire gate was
added. NativePlayerInputReady temporarily removes and restores only plugin
locks; native arrival/cinematic locks still block. Duplicate Begin is idempotent;
buffered Begin releases after prerequisites repair. The product fixture invokes
actual TickExplicitFloor as well as the barrier. Native coroutines, assets,
transport, checkpoint services and layout calculation remain fixture boundaries.

## Fault Scope

The detailed table is in the implementation-matrix.json beside that audit. Current executions
exercise reordered/superseded destinations, missing and repeated Begin, conflicting
scene/index/layout, stale generation/epoch, timeout, saturated generation queues,
replacement input owners, missing player/room/rigidbody, floor changes and recovery.
The explicit Past/tutorial/BossRush rules are individually asserted. Epoch
uint.MaxValue-to-1 and floor generation cap are asserted; arbitrary signed
generation wrap is not a supported transition. All-route resource reachability, native loading,
network fault timing and frame-time effects remain open.

## Authorized Native Probes

Authorization exists; execution is pending, not pending authorization. Before any
launch, create new paths distinct from the stopped isolation research and record
that non-overlap. Freeze candidate, game assemblies, plugins and configuration;
prove both clients' save/config roots are separate from production and each other.
Keep production plugins/saves untouched. Record initial hashes and rollback point.
If the redirect or non-overlap cannot be proved, do not launch; continue offline work.

1. Ordinary first floor: delay host Begin until both layouts agree; delay client
   generation/layout independently. Input must stay locked until actual native
   readiness, nonzero matching layout and recovery prerequisites. Repair must
   release exactly once without clearing native arrival/cinematic locks.
2. Destination identity: ordinary, tutorial-zero, each available custom/Past and
   normal/super BossRush routes. Both ends must match host scene/index/mode/seed/
   generation/layout. Client local save/cursor must not select the destination.
3. Inflight supersession: deliver next descriptor during native loading. Record
   coroutine starts and old/new scene completion; no duplicate native load, old
   Ready acknowledgement or premature input release.
4. Warm resume and late join: same-scene unrelated seed/index/mode must reload;
   only the previously followed exact destination may retain. Disconnect during
   generation and during layout transfer, then restore under a new epoch.
5. Fault runs: bounded loss/reordering/duplicates/expiry/queue saturation per
   packet family, including lost Begin and native owner destruction/replacement.
   Record actual packet identity, queue counts, timing and final convergence.
6. Lock lifecycle: scene replacement, cancellation, restart timeout, player
   replacement. Only the original plugin-owned lock is released; native locks
   survive. No input remains locked after successful completion.

For every probe preserve both logs, frozen hashes, packet/trace identities and
visible state captures. Failures remain failures; do not force floor progress,
alter health or suppress exceptions. Stop on isolation violation, restore only
the new isolated environment to its recorded rollback state and retain evidence.

## Remaining

Only `floor-readiness:remaining:1` is upgraded within its offline scope. The second
floor closeout stays open. Four of 19 scoped closeout rows are verified offline;
none implies a whole family or full game is complete. Full inventory terminal
count is still zero; the semantic mechanism denominator is unresolved. Preserve
all eight groups and exact resource identities. Next: fresh full audit, then
remaining higher-priority audio/authority and recovery product gaps, alongside
inventory identity work and isolated acceptance preflight.
