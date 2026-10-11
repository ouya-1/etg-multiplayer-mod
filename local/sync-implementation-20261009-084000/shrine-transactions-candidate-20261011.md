# Shrine Transactions Candidate

Status: UNPUBLISHED CANDIDATE, OFFLINE PRODUCT PATHS ONLY.

The accepted checkpoint remains V45, protocol 127, 281 sources. This continues
the V46 candidate from protocol 129 to incompatible protocol 130, with 284
sources. It does not publish V46 or close a synchronization mechanism.
The complete objective in `goal-continuation-v45-20261011-002804.txt` remains
active: all eight groups and the wider player-visible scope remain open,
the semantic denominator is unknown, and terminal mechanisms remain zero.

Relative evidence paths below are under this implementation ledger unless
prefixed with `../../build/`, `../../tests/`, `../../tools/`, or `../../src/`.

## Product Changes

- Shrine use/state packets are exactly 32/22 bytes. The appended requester
  binding is at offset 28/18. Shape admission checks magic, revision, positive
  signed identity, bounded outcome and coordinates, host state sender, valid
  mode/flags, nonzero binding, and transaction namespace. Transaction IDs do
  not wrap; `0xFFFFFFFF` is reserved for spent-state repetition.
- The ledger keys immutable transactions by shrine ID, requester slot, exact
  requester binding, and transaction ID. Consumption first reserves; only
  the same owner's completion commits use, donation, and spent state.
  Unreserved outcomes, conflicting duplicates, and already committed donations
  are rejected. Cancellation leaves a tombstone. A possibly partial native
  failure retains its reservation instead of reopening or automatically
  repeating native effects.
- The 4096-entry ledger never clears old verdicts to admit new transactions.
  Client pending work is bounded at 64, host input at 256, replay queue at
  128, and attempted world outcomes at 256. Capacity rejection is not proof
  of eventual recovery or complete world-outcome coverage.
- Admission captures exact session, wire, epoch, floor, dungeon, checkpoint,
  role, local participant/player/binding, host, and requester Peer identity,
  handle, slot, connection generation, participant, and binding. Queued work
  rechecks recovery and those leases; packet storage is copied. Host range
  uses the actual shrine and a pose no older than 1.5 seconds. Requests expire
  at five seconds, including the exact deadline and backwards-clock cases.
- Enabled client authority now fails closed when transport, host, identity,
  or native eligibility is unavailable. Disabled authority and offline native
  controls remain unchanged. The existing false authority default is retained.
- Host blank/challenge effects reserve before invoking native code. Duplicates
  cannot execute them twice. A normal client effect runs only after reservation,
  then reports completion under the same transaction, including no-world-outcome
  completion. Relay packets cannot erase a not-yet-executed local reservation.
- The actual conversation IEnumerator is wrapped to restore only outer
  bookkeeping caused by a suppressed native call. Deferred success performs
  the narrow native outer continuation. Native costs remain inside the game's
  effect; no replacement cost or RNG implementation was added. Simple rejected
  gun payment and Advanced rejected costs do not become committed consumption.
  Exact payment-gun and held-state checks run again after eligibility callbacks.
- Native invocation and capture have postfix/finalizer cleanup and reentry
  guards. Exceptions or changed leases are not success and are not automatically
  retried. Cancellation releases only an unchanged, exact-instance conversation
  lock; it does not claim to undo an already applied native cost.
- State/outcome receipts retain the exact target once bound. A destroyed target
  cannot redirect old work to another shrine with the same ID. Missing replay
  dependencies remain pending before an attempt; partial native/state failures
  are quarantined. Duplicate commits do not repeat native state writes.
- Host and deferred native processing each have a two-item tick budget.
  Completion, failure, cancellation, and retry sends share a four-item budget,
  with oldest-ready work first. Snapshot iteration and callback revalidation
  prevent dictionary invalidation and retired-work fanout.

Only these product files differ from the reviewed 283-source identity candidate:

- `../../src/EtgMultiplayerShrines.cs`
- `../../src/EtgMultiplayerShrineRules.cs`
- `../../src/EtgMultiplayerProtocol.cs`
- Added `../../src/EtgMultiplayerShrineTransactions.cs`

Audio/coin product sources are unchanged. Their bounded review profiles now
explicitly recognize protocol 130; historical supported revisions remain
covered, and future 131/255 remain rejection controls. Reliable identity tests
also require an explicit expected protocol, rather than deriving it from the
implementation under test.

## Matched Executable Evidence

Before source:
`identity-announcement-review-20261011-033704-195/full-source`.
The independent review validates all 283 descriptors against that earlier
passing review's complete source freeze.

- Before: `shrine-matched-before-20261011-053849-016/result.json`,
  SHA256 `1334A3E4A56BC8F6BA58BE7C884897CA667576CB2375731F1BE9933260BC917A`.
  Compile exit 0, test exit 1, 94 checks and 73 actual failures. The
  expected-failure wrapper passed; the old product did not pass.
- After: `shrine-matched-after-20261011-053849-109/result.json`,
  SHA256 `F014DBC9727121790E63725A461121F5E2928857C8DE30188ABC7A8BE0E518C8`.
  Compile exit 0, test exit 0, the same ordered 94 checks, zero failures.
- Independent review: `shrine-transaction-review-20261011-053938-315/result.json`,
  SHA256 `33CBC3747D95EFFE8CBEEA3E3FF882B4CACC2A1292E780CA5E21A05F9331F257`.
  Status `PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE`; 34 accepted compiled mutants,
  zero unverified mutations, 14 evidence-corruption checks, and 26 genuine
  assembly metadata/IL checks.

`../../tests/test_shrine_transactions.ps1` compiles complete shrine, rules,
meta, and optional transaction sources, not a source projection. Before/after
use identical fixture, runner, compiler, and four real Harmony libraries.
It executes actual Harmony hooks on controlled native substitutes, including
real C# iterator conversations and client/host packet round trips. The fixture
codec uses revision 241 deliberately; genuine assembly and reliable-identity
controls independently require the product's revision 130.

The matched cases cover admission failure, reservation/commit ordering,
ownership and binding isolation, exact instances, duplicates and conflicts,
lost reservation/completion/commit packets, reordered world relays, native
exceptions, missing dependencies, callback reentry, cost rejection, conversation
bookkeeping, cancellation, stale queues, recovery, limits, and tick budgets.
They do not execute Unity, its costs/RNG/world resources, actual transport,
outer world-envelope dispatch, native rendering, audio, or dual-end gameplay.
The native substitute boundary is explicit in the raw output and result.

All 34 byte-isolated, compiled mutants ran the same 94 cases and failed their
named intended counterexample:
`use-magic`, `use-positive-id`, `state-host-sender`, `state-zero-transaction`,
`owner-key`, `binding-key`, `premature-consumption`, `verdict-eviction`,
`already-donated`, `completion-conflict`, `owner-generation`, `owner-handle`,
`owner-slot`, `local-player`, `local-participant`, `host-binding`, `queue-copy`,
`queue-deadline`, `queue-rewind`, `pose-age`, `actual-shrine-range`,
`wire-sender`, `wire-origin`, `blank-route`, `duplicate-native`,
`deferred-budget`, `shared-send-budget`, `native-failure-success`,
`postfix-lost-outcome`, `iterator-bookkeeping`, `exact-replay-target`,
`repeated-state-write`, `post-gate-state`, and `publish-reentry`.

The verifier rejects false native/Harmony claims, wrong fixture revision,
expected-failure masquerading, omitted/duplicated/changed manifests,
compiler input/command changes, executable hash changes, missing/duplicate
cases or summaries, and incorrect check counts. Failed development runs and
incomplete verifier runs remain preserved, including the 74/10 and 94/6
candidate regressions. Earlier passing subsets are not the final matched run.

## Genuine Build And Native Contracts

Whole build: `build-shrine-transactions-review-20261011-051948-302/result.json`,
SHA256 `8B82B2690BFBB1F29DD155C686DE003E9F891749ADA5BF022AA7C84A8520D8DA`.
All 284 sources compile against 17 genuine API references. The independent
review checks the exact source set and allowed changes, frozen full source,
compiler identity, response file, reference hashes, logs, and artifact.

Candidate DLL: `build-shrine-transactions-review-20261011-051948-302/EtgMultiplayerMod.dll`,
3,688,448 bytes, SHA256
`DE5E24ED66CEC3E53883B14D805C49EEBEE37A00C34B961B314E9468AD2B615F`.

`../../tests/ShrineNativeContractTests.cs` inspects genuine game and candidate
assemblies with Mono.Cecil without loading Unity. The 26 checks bind the four
effect and iterator APIs, use counters, Advanced cost-before-benefit and outer
bookkeeping, Beholster reuse, Simple inherited
`PickupObject.CanActuallyBeDropped` with Gun inheritance, Challenge room,
blank entry point, Harmony postfix/finalizer/iterator signatures, three chest
APIs, protocol 130, and actual host/client dispatch and hook installation.
Full inspected IL is preserved in the review. This is ABI/IL evidence, not
proof of installed Harmony behavior inside the running game.

## Shared Controls And Compile-Only Preflight

- `audit-tests-shrine-protocol130-20261011-053301-728`: all 330 audit tests pass.
  Result SHA256 `F126F1182545A3466C9112468AE6E318BB502D9AE0FE03A4127641BFF067D190`.
  The earlier failed run with protocol-129-only recognizers remains preserved.
- `reliable-identity-shrine-protocol130-20261011-051948-401`: 245 checks,
  zero failures, explicit expected protocol 130.
- `reliable-identity-shrine-wrong-protocol129-20261011-052021-469`: the same
  245 checks fail only `protocol-expected`, with the same 14 input descriptors
  and verified current hashes. This intentional negative is not a product pass.
- `../../build/heartbeat-pose-20261011-052021-337`: 92 checks, zero product
  failures, two expected compiled mutations.
- `player-shot-lease-shrine-final-20261011-054410-056`: 61 checks, zero failures.
- `identity-announcement-shrine-final-20261011-054510-455`: 73 checks,
  zero failures. Both use their existing explicit substitute boundaries.
- `../../build/real-play-20261011-054410-136/result.json`, SHA256
  `69A0D022E405EFAB7A3F8805CDCBDEDF56640E617B16668A9A27DFA0C923DB9E`:
  current-DLL `COMPILE_ONLY`, launched 0, no ports, links, or processes.
  Read-only save audit: 70 files, 105 entries, zero changed/missing/added/
  metadata-changed/failure entries. All five formal file hashes were unchanged.
  This is not first-native-write, ACL/ADS/registry, or native gameplay proof.

## Protection And Acceptance Boundaries

`protection-shrine-transactions-20261011-054510-416.json`, SHA256
`CCA7D25FD419D2B120EE886F96DF2BA5E942606A3D06C9DB5180B85627622946`:
27,275 checked, 69 allowed editable changes, 104 violations.
Strict path/before/after comparison confirms all 104 match the preceding
identity check. The 12 changed-file triples exactly match
`v46-protection-drift-20261010-210442-460/protection-check.json`'s `drift`;
the other 92 are the previously acknowledged historical missing paths.
The first attempted comparison used the wrong reference property and was
discarded; the successful comparison used terminating errors and exact counts.

Those 12 formal changes remain unconfirmed. No restoration, adoption,
baseline reset, expanded exception, failed-audit re-finalization, checkpoint,
or formal deployment was performed. The installed formal plugin remains
SHA256 `81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.

Accepted evidence remains unchanged:

- `matrix-v45.json`:
  `0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6`.
- `../../tools/sync_implementation_progress.json`:
  `33C88FC1382AE28F2AFEE022651F4AECDD6850940C65B2F085DCC25222B5E875`.

Unity Analytics first-native-write isolation is still unresolved. The live
launch guard remains unconditional. No game was launched, and offline/API/IL
or compile-only evidence cannot replace isolated dual-end native acceptance.

## Remaining Work

This candidate does not establish complete shrine transaction liveness.
Admission-only retirement retains ledger decisions but clears auxiliary
transaction records; nonrequester relay delivery/backpressure, finite replay
capacity, uncertain partial-native failures, and checkpoint/recovery
reconciliation still require further product evidence and native acceptance.
No automatic native retry or claimed cost rollback is authorized by this note.

The wider objective still includes recovery atomicity/native rollback,
reliable-shot production budgets/queued age/ID exhaustion, companion/orbital/
hovering coverage, Agunim resources, audio pose/RTPC/lifetime/audibility, exact
semantic inventory joins, all ten-fault applicability, and isolated dual-end
native acceptance. The shrine regression count is not a mechanism denominator.

The standard `../../tools/sync_implementation.ps1 -Action cleanup` entrypoint
completed at the end of this subtask. All three invoked cleaners reported
`NOTHING_TO_REMOVE`, zero files, followed by `STORAGE_CLEANUP_COMPLETE`.
Before execution the absolute ledger path was verified inside this project,
deletion helpers' native PowerShell path checks were inspected, and no EtG,
compiler, Python, or dotnet task processes were active. No failure evidence,
frozen input, cache dependency, or formal file was removed.
