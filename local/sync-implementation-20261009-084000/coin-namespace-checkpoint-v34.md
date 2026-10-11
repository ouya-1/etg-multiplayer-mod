# V34: Coin namespace replacement after revision exhaustion

## Scope and product changes

The v32 pending-expiry refusal prevented false terminal publication, but did not
recover an exhausted revision allocator. V33 first repaired grounded-to-terminal
causality. V34 implements a separate monotonic coin namespace so revision
replacement cannot reinterpret delayed messages from the previous namespace.
Income branch, cumulative earnings, wallet watermarks, pending immutable grants
and the next coin ID survive replacement. This is not a session reset.

New src/EtgMultiplayerCoinNamespace.cs owns packet stamping/admission and host
rollover. Six existing product sources changed: Currency, Income, Mod, Protocol,
CoinBaselineTransfer and CoinBaselineWire. Protocol 124 becomes 125 explicitly.
Every fixed coin packet and complete baseline carries a nonzero eight-byte
namespace; chunk validation checks the logical payload including that trailer.
Cached packets retain their original namespace. Income acknowledgements remain
branch/participant/incarnation scoped so an older receiver can request repair.

Only complete baselines can advance a client's coin namespace. Replacement
prepares a fresh bounded terminal ledger before wallet application, retires
absent old state, preserves matching live views and updates their revisions.
Future events hold readiness; old world events cannot resurrect retired coins.
Covered old grants acknowledge without replaying wallet or terminal state.

The host validates ledger/world/pending identities, floor, phase and finite
positions; then freezes one replacement snapshot before changing authority.
All valid peers receive that same immutable snapshot. Revision one is the
retired-ID cut; live revisions and the empty-ledger allocator start at two.
Pending expired views and obsolete coin jobs are retired, accepted announcement
receipts are remapped without minting new income, and IDs are not recycled.
Actual queue, transfer tick, income grant, registration and announcement entries
can trigger recovery. Exhausted namespace/snapshot counters refuse without wrap.

## Executed proof

Paths below are relative to this ledger unless marked as project paths.

- Frozen 275-source before: coin-namespace-before-src-20261010-055714-493.
- Final matched before:
  recovery-coin-snapshot-namespace-before-v34-ledger-final-20261010-0739/result.json,
  compile exit 0, test exit 1, 59 checks, 37 failures.
- Final matched after:
  recovery-coin-snapshot-namespace-after-v34-ledger-final-20261010-0739/result.json,
  compile/test exit 0, the same 59 checks, zero failures.
- Independent actual-product proof:
  coin-namespace-review-v34-ledger-final-20261010-0744/result.json.
  All 22 compiled product mutants are detected by named assertions. Source,
  fixture, compiler, references, logs and exact Roslyn extraction spans are
  bound, including actual expiry, flight-prefix and removal-retry statements.
- Genuine API compilation:
  build-namespace-v34-entry-final-20261010-0712/result.json,
  all 276 current C# sources compiled successfully; no deployment.
- Sixteen controls, all zero failures: original action directories with suffix
  namespace-v34-final-controls cover plugin 114, income 38, live 38, identity 68,
  terminal 52, admission 55, order 51, adoption 55, grant 51, snapshot 80 and core
  recovery 30. Snapshot directories with namespace-CoinCapacity-v34-final-controls
  and corresponding CoinHostCut/CoinPickup/CoinExpiry/CoinCausality labels cover
  34/35/37/36/60 checks.
- Wire probes:
  coin-grant-wire-namespace-current-v34-20261010-0629/result.json and the
  corresponding previous directory. Each runs 72 cases over nine actual
  IsCompletePacket branches. Current 125 has 30 exact Roslyn spans; previous 124
  has 29. These are wire rejection checks, not peer-handshake or native transport
  acceptance. Legacy zero-namespace behavior is explicitly unscoped.
- Audit tools: audit-tests-namespace-v34-rule-final-20261010-0725/result.json,
  205 tests pass with ResourceWarning as an error. F36 recognizes
  original_exhaustion_without_coin_namespace and
  versioned_coin_namespace_replacement_only, at source_evidence ceiling.

The full audit at project local/sync-audit-20261010-062837-269 completed with
all nine stages, sixteen final validation checks, 205 tool tests and 22 scanner
assertions passing. Seven stages were forced and matched; resources/derive
retained exact-key/output-hash matched prior repeat evidence. Ten final outputs
and all three artifact outputs repeat. Both artifact collections contain 284038
raw records and 22 zips, with zero errors. Current source namespace:
63914A9EE01F943A7127A0007911F7F7DE0ABC0066667A860C047C39032CDFDD.

Independent integration audit-integration-v34-20261010-064402-336676/result.json
passes. All 276 current/audited/API source identities match. Only six existing
product files changed from v33 and the namespace module was added. All previous
finding states remain; F36 stays source-only. Inventory/relations/coverage/
unresolved counts changed from 378122/1347757/86325/168182 to
378161/1347945/86325/168219; these are observations, not the semantic denominator.

Protection-namespace-v34-final.json retains raw exit 1: 27275 checked, 47 editable
changes and precisely the same 92 user-confirmed historical deleted paths.
Independent exact-record comparison found zero new differences.
Pre-publication progress is preserved in
progress-before-v34-20261010-062837-269.json, SHA256
169A0E761326C1BC6F9E64F1A9AC0B2B238A1897D37EA0A13ABF8B5BBD077CEA.
Publication occurs only after finalization and independent verification.
Subsequent progress bookkeeping must not rewrite the immutable audit freeze.

Earlier failures remain as evidence. Shared controls now compile the actual
namespace dependencies; plugin/income retain their existing native-presentation
fixture boundary. Raw packet builders are adapted only for the versioned wire.
The expiry refusal test exhausts the namespace as well as revisions to preserve
its original no-recovery exception. The late-spawn test additionally requires
absent ledger metadata, not merely an absent view or a nonterminal record.
These corrections were followed by matched reruns; no failing assertion was
dropped. Unity, delivery and persistence services remain explicit fixtures.

## Ten fault classes

| Fault | Executed evidence and boundary |
| --- | --- |
| Reordering | Reverse-order 70-live-coin chunks; delayed old spawn above the new cut cannot resurrect; future events wait for the complete baseline. |
| Loss | Partial namespace snapshot cannot install a prefix; shared transfer loss/retry controls retained. Native delivery is not proven. |
| Conflicting duplicate | Duplicate replacement cannot recredit; cached old grant acknowledges without replay; accepted announcement retry cannot remint. |
| Wrap | Actual exhausted allocator recovers; namespace/snapshot max refuse; IDs remain monotonic; first empty-rollover spawn starts above cut. |
| Expiry | Pending expiry recovers without income; transfer tick handles prior-floor pending metadata. |
| Budget saturation | Shared 4096-ledger/1024-world limits and per-peer backpressure controls; bounded immutable snapshots replace obsolete queues. |
| Pool reuse | Matching live native owner retained; shared retirement owner guards remain; actual Unity pooling still needs isolated acceptance. |
| Owner disappearance | Existing owner/flight controls, invalid world/ledger proof refusal and native materialization failure/retry. |
| Floor change | Invalid live floor refuses; prior-floor pending expiry resolves; existing floor-scoped transfer controls retained. |
| Recovery | Queue/tick/grant/register/announce invoke actual recovery; prepared namespace installs before readiness, wallet delta only once. |

## Authorized isolated probe and rollback

Not executed. First prove the new directories, processes, save/config locations
and plugin copies do not overlap the stopped research or formal installation.
Freeze both binaries, source/reference hashes, protocol 125, probe configuration
and isolated rollback copies. Do not start or reuse any stopped experiment.

In that new isolated host/client pair, retain live coins and a pending old grant,
drive the allocator to exhaustion at the existing test boundary, and exercise
normal registration/grant/transfer entry points. Delay old spawn/remove/grant
packets across the complete replacement; omit and reorder chunks; retry accepted
announcements; repeat with expiry, floor change and missing native coin template.
Record both currencies, income branch/commit/cumulative and durable watermarks,
coin namespace/ID/revision/cut, replica owner identity, readiness and peer queues.
Require no duplicate reward, no old-coin resurrection, unchanged live owner,
monotonic IDs and readiness only after complete materialization. Compare both
protocol-125 peers and explicitly reject an incompatible protocol-124 peer.
Do not force gameplay progress or health to obtain a passing run.

On mismatch, stop only the new run and restore only its isolated plugin,
configuration and saves from the frozen rollback point. Keep raw failure logs
and the failed candidate. Hash protection does not itself prove save isolation.

## Remaining goal

This fixes scoped operational coin revision exhaustion offline, not all recovery
providers, currency-source authority, item/resource mapping or any whole group.
Native allocation/pooling, transport timing and authorized isolated two-end
acceptance remain open. Namespace and snapshot-counter exhaustion safely refuse;
this change does not invent unbounded identifiers. The semantic denominator is
still unproven, full-inventory terminal count is zero, and historical 4/19 scoped
closeouts are not four completed groups. All eight groups and the full goal stay
open; no player-visible mechanism is closed by these representative tests.
