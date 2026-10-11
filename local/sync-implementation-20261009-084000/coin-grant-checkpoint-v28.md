# v28: authoritative grant revision admission

The full player-visible synchronization objective remains active. No mechanism
family or item is closed by this checkpoint. No deployment or Unity execution.

## Product and dependency

The 61-byte grant and coin-ledger packets could not identify the authority's
terminal revision. Local terminal allocation could be compacted too early, and
failed admission happened after crediting the wallet. Host minting also preceded
terminal allocation checks. These are prerequisites to safe capacity reclamation,
not a substitute for implementing the still-missing production cut lifecycle.

Protocol 124 explicitly extends both packets to 65 bytes, adding the terminal
revision at offset 61. Host preflight precedes minting; terminalization precedes
publication of grant and accepted claim revision. Receivers preflight before
wallet application, then install the exact terminal revision. Covered cuts do
not recreate terminal records or flights. Exact duplicates do not replay flight.
Rejected admission clears income/live readiness and requests repair.

## Current evidence

Paths are relative to this same implementation ledger.

- Frozen original: `coin-grant-before-src-20261010-010000` (275 sources).
- Matched original: `recovery-coin-grant-before-v28-final-20261010-012000/result.json`,
  compile 0, test 1, 51 checks, 41 failures.
- Matched current: `recovery-coin-grant-after-v28-final-20261010-012000/result.json`,
  compile/test 0, the same 51 checks, zero failures.
- Independent verifier: `coin-grant-review-v28-20261010-012200/result.json`.
  Actual Roslyn UTF16 member spans, raw logs, compiler, references, response,
  executable, shared fixture and complete current API source set verified.
  Seventeen compiled product mutations finish all 51 checks and fail a named case.
- API: `build-coin-grant-v28-20261010-010400/result.json`, 275 current sources,
  compile 0, no deployment.
- Protocol: `coin-grant-wire-{old,current}-v28-20261010-012500/result.json`,
  14 checks per version. Eight actual syntax spans per side bind the two
  IsCompletePacket switch branches and constants to frozen source. Both reject
  mixed revision/size, short and long packets. Independent span/hash checks pass.
  This is a selected product branch probe, not full envelope/handshake execution.
- Audit: `audit-tests-coin-grant-v28-20261010-012100/result.json`, 172 tests.
  Actual rule F30 recognizes old and new states; F28 recognizes only its reviewed
  snapshot protocols 123/124. Both remain source evidence, not runtime closure.
- Current controls: adopt55/snapshot80 at012100; order51/admission55/terminal52
  at012200; plugin114/identity68 at012300; income38/live38 at012400; core30 at012500.
  Complete paths, commands, exits and hashes are retained in progress/matrix.

Protocol comparison is intentionally 123-to-124. Shared test code uses reflection
only to populate the new IncomeCommit field when it exists; builders, receiver,
ledger and applicator are actual product paths. Native wallet/object/flight,
transport delivery, journal and claim-answer publication remain fixture bounds.
Pure watermark (coinID zero), full ledger with an existing grounded coin,
below-cut terminal absence and maximum revision are explicit exceptions.

## Failed runs retained

The initial grant fixture compile at010100 missed two transfer fields; corrected
runner and the original43/36-failure run at010200 remain historical evidence.
The first wire probe at012300 failed before compilation because it assumed a
nonexistent local System.Collections.Immutable.dll. The actual PowerShell runtime
assembly is now recorded instead. The012400 probe compiled/executed but failed
evidence assembly because an empty successful compiler output did not create
compile.log. Its failure JSON is retained. The012500 probe creates even empty
logs and passes full result/provenance checks. No failure was reclassified.

## Ten faults

| Fault | Evidence and remaining boundary |
| --- | --- |
| Reordering | Grounded-newer and cut-covered terminal cases; full cross-channel scheduling open |
| Loss | Ledger repair and pending retry cases; actual retransmission/loss open |
| Conflicting duplicate | State/revision conflicts before credit; exact duplicates no flight or credit |
| Wrap | Maximum host revision and exhausted allocator; no wrap permitted |
| Expiry | Covered cut does not recreate terminal; production cut producer still open |
| Budget saturation | Full4096 rejection and existing-member exception; actual reclamation still open |
| Pooling | Flight invocation counted, not native pool reuse; isolated probe required |
| Owner loss | Existing provider suite gates missing native player; flight owner destruction open |
| Floor change | Commit is run scoped, not assumed floor scoped; actual transition/grant timing open |
| Recovery | Installed-before-Ready, Ready suspension, pending native gate and retry; real reconnect open |

## Authorized isolated probe and rollback

Before launch, prove new paths/processes disjoint from stopped research; isolate
both save/config roots, freeze source/API/native bridge/build hashes and a
rollback point. Formal installed plugin/resources/saves remain untouched.
On the new pair, reorder grant/ledger/spawn/remove/baseline, repeat after cut,
fill terminal capacity and exhaust test revision ranges, disconnect during grant
and transition floor with grants in flight. Observe both wallets, terminal
revision, object registry, native collection flight and per-peer ACK/retry.
Mix123/124 and confirm rejection before gameplay. Abort on isolation or
save-path mismatch and roll back only the new pair, retaining failure evidence.
This plan is authorized but has not been executed by this checkpoint.

## Cleanup and protection

User requested timely removal of disposable test files. An inspected88-file
Python bytecode cache set (1125462 bytes), absent from protection baseline, was
not deleted: the removal invocation was blocked by execution policy. No bypass
was attempted. Subsequent Python verification uses -B or
PYTHONDONTWRITEBYTECODE=1. Raw logs, counterexamples, source freezes and referenced
builds remain evidence, not disposable files.

Protection comparison must retain raw exit1 and prove exact equality of the92
user-approved historical deletions against v19; no new differences are waived.
Full audit v22 predates v23-v28 and needs refresh. Production cut/capacity relief,
all host allocation/refusal paths, all currency-source authority, audio and other
groups, semantic denominator and actual isolated acceptance remain unfinished.
Full terminal count0 and four of19 historical scoped closeouts are unchanged.
