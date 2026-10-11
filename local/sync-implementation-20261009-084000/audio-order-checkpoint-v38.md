# V38: authored audio invocation order

## Scope and status

The actual four installed authored-audio hooks now reserve observation identity
before entering native PostEvent. Reentrant native callbacks cannot reverse
invocation order. Completed observations retain the latest 256 invocation IDs,
not the latest 256 native returns. Copy waits for the current native call stack
to unwind; exceptions release that barrier without inventing a successful post.
Namespace replacement does not reset sequence identity or the active stack.

This is a prerequisite for ordered audio transport, not transport itself. The
ring is still a lossy diagnostic buffer. Sequence gaps, overwrite and native
exceptions are explicit; no reliable-delivery or Wwise scheduling claim is made.
All eight groups, the semantic denominator and authorized native acceptance
remain open. Protocol125 is unchanged. No native process, deployment or worker
was started.

## Product and evidence

- Product change: src/EtgMultiplayerAuthoredAudioCapture.cs only.
- Frozen 277-source before: audio-order-before-src-20261010-082338-922.
- Matched before: authored-audio-order-before-v38-20261010-082441-444/result.json,
  187 checks, 23 failures, compile0/test1.
- Matched after: authored-audio-order-after-v38-20261010-082509-132/result.json,
  187 checks, no failures, compile0/test0. All prior 163 checks are retained.
- Actual full-hook Harmony fixtures, with explicit native-service/Unity
  stand-ins; four real-assembly Cecil call sites and listener Start binding
  verified. Metadata checks are not Unity execution.
- audio-order-review-v38-final/result.json binds source, fixtures, runner,
  compiler, references, exact Roslyn EnemyEnableHook span and raw outputs.
  Ten compiled product mutants complete all 187 checks and fail named assertions.
- build-audio-order-v38/result.json: all 277 current sources compile against the
  genuine game API, without deployment.
- audit-tests-audio-order-v38/result.json: 221 tests pass, ResourceWarning errors
  enabled. An earlier command omitted -Run and was refused with
  "Missing initialized run."; no alternate ledger was initialized.
- F40-authored-audio-order recognizes original_native_return_order and
  invocation_ordered_observations_only_transport_open at source_evidence only.
- Full audit local/sync-audit-20261010-082938-601 passed all nine stages and
  16 final validation checks. Seven stages were forced and matched;
  resources/derive retained exact-key/output-hash prior repeat proof. Ten final
  outputs and three artifact outputs repeated. Both evidence passes recorded
  284038 raw artifacts, 22 zips and zero errors; source version
  9C816FA5CB67CDE60EFE1C9FB33D85BD8948BACEE76A8F09636601EDAD4DBB37.
- audit-integration-v38-20261010-084436-602144/result.json passed independent
  verification of all 277 current/audited/API sources, prior matrix identities,
  raw matched tests and compiled mutants, indexed artifacts, F40 and all prior
  finding states. Counts are inventory378220/relations1348002/coverage86325/
  unresolved168226, versus v37 378205/1347991/86325/168225. These are scanner
  observations, not a semantic mechanism denominator.
- progress-before-v38-20261010-082938-601.json preserves pre-publication state.
  Progress publication occurs only after the frozen audit and independent
  verification; do not rerun the immutable finalizer on changed bookkeeping.
- protection-audio-order-v38-final.json: raw exit1, 27275 checked, 47 editable
  changes and the exact 92 historical user-confirmed deleted paths; no new
  differences. Raw nonzero results and baselines remain intact, with no blanket
  exception for future changes.

## Ten fault classes

| Fault | Executed scope and remaining boundary |
| --- | --- |
| Reordering | All four installed hooks, three-deep nesting, wrapped rings and late outer completion preserve invocation IDs. Network reordering remains open. |
| Loss | Native exceptions reserve gaps and publish no phantom observation. Ring saturation is counted loss, not delivery success. Network retransmission remains open. |
| Conflicting duplicates | Nested same-name native posts retain distinct invocation identities; no name deduplication is introduced. Network immutable-identity conflict policy remains open. |
| Wrap | Last ulong reservation belongs to the outer invocation, exhausted nested reservation is refused; identity never resets on clear. |
| Expiry | Capture lease and floor/epoch/wire changes reject the returning old invocation. No network time-to-live or active-playback recovery is claimed. |
| Budget saturation | Ring heads 0/254/255/256/300 and 255/256/300 nested posts exercise bounded newest-ID retention. Total network/CPU budget is still open. |
| Pool reuse | Prior source/owner/emitter lease and re-enable regressions remain in the matched 187-case execution. No remote emitter mapping is claimed. |
| Owner disappearance | Prior reentrant and retained-source/roster/emitter revocation tests remain. Transport lifetime teardown is open. |
| Floor change | Reentrant clear/floor/epoch/wire replacement discards old returns while keeping new origin observations and releasing the copy barrier. |
| Recovery | Exception, nested exception caught by outer and branch replacement all unblock later valid copies. This is not reliable playback state recovery. |

## Authorized isolated probe and rollback

Not executed. First prove a new test copy is disjoint from stopped research,
formal plugins, saves and configuration; record absolute paths, candidate DLL
hash, both peer configurations and restore hashes. Do not restart old terminals
or use production installation paths.

In the isolated candidate, record the four hook sites' invocation IDs, native
playing IDs and bounded observation copies while a controlled synchronous
callback triggers nested posts. Require monotonic retained invocation order,
no copy of an unsettled prefix, unchanged native return/exception behavior,
namespace rejection of stale returns and no gameplay callback replay. Compare
with the frozen before candidate only inside the same isolated route/config.
Once reliable transport exists, extend to loss/duplicates/reordering and actual
remote playback/loop-stop lifetime checks on two peers.

Any native failure stops the new test processes, restores the recorded isolated
DLL/config/save checkpoint and verifies restore hashes; retain raw logs and
failed candidates. This document is a probe plan, not native acceptance evidence.

## Remaining work

Reliable ordered audio outbox and receiver, exact remote emitter identity,
active playback/loop-stop recovery and per-resource semantics remain required.
Continue the full inventory identity joins and all eight groups' remaining
product paths; no item or group is closed by this checkpoint.
