# Shrine Recovery Candidate

Status: UNPUBLISHED CANDIDATE, OFFLINE PRODUCT PATHS ONLY.

This extends `shrine-transactions-candidate-20261011.md`; that earlier note and
its frozen evidence remain unchanged. The accepted checkpoint is still V45,
protocol 127, 281 sources. The V46 candidate remains protocol 130, 284 sources.
The full goal in `goal-continuation-v45-20261011-002804.txt` remains active.
All eight groups and the wider player-visible scope remain open; the semantic
denominator is unknown and terminal mechanisms remain zero.

Relative paths below are in this ledger unless prefixed with `../../`.

## Product Change

Same-floor admission retirement previously retained ledger decisions but
discarded native-attempt receipts, authority records, and outstanding client
settlements. Recovery could therefore repeat a reward or state write, lose a
paid completion, or leave an unpaid reservation locked on the host.

- Admission-only retirement now retains immutable state/outcome receipts,
  exact target instances, and authority records. Attempted partial native
  work stays quarantined; it is never retried as an unattempted effect.
- Retired client work is journaled under the existing total 64-entry bound.
  Unstarted work becomes cancellation; completed work preserves its original
  completion and outcome; uncertain started work becomes failure.
- Renewal requires the same native context and exact local player, participant,
  slot and binding, plus host/requester Peer, handle, generation, participant
  and binding. A replacement player, connection or owner cannot inherit payment.
- An admitted settlement is a new settlement-only object with a new lease.
  Captured native callbacks cannot become current again. It sends the original
  transaction's completion, cancellation or failure without running native
  costs or benefits a second time.
- Exact same-identity authority records can answer retries after admission
  returns. A host native attempt retired during a callback is sealed as failed
  before replying; it is neither rerun nor reported committed.
- A host-only commit crossing client cancellation is reconciled without
  invoking the effect on the client. Repeated admission changes preserve the
  same payment and outcome.
- Actual floor/run/checkpoint retirement clears the old journal and receipts.
  Missing dependencies remain retryable only before a native attempt, while
  bound targets cannot switch to a replacement object.

Only `../../src/EtgMultiplayerShrines.cs` and
`../../src/EtgMultiplayerShrineTransactions.cs` changed relative to the preceding
284-source shrine candidate. The wire codec and protocol remain unchanged.
The existing false authority default remains unchanged.

## Matched Evidence

All three runs use the same ordered 118 cases, fixture, runner, compiler and
four real Harmony libraries. Complete product files are compiled, without
source projection.

- Original protocol-129 baseline:
  `shrine-recovery-matched-before-20261011-060925-280/result.json`,
  SHA256 `ADF07EDC53ECC3716377956D1546A7AFC454D49FB59CE608E6526992D16225EC`.
  118 checks, 89 failures, compile exit 0 and test exit 1.
  Sources come from the identity review's verified 283-source freeze.
- Incremental protocol-130 baseline:
  `shrine-recovery-incremental-before-20261011-061051-899/result.json`,
  SHA256 `43FD59466E16C286F9D56800347E795169A0F50FF5A6472A4CA442DA9B286E59`.
  118 checks, 16 failures, compile exit 0 and test exit 1.
  Sources come from
  `shrine-transaction-review-20261011-053938-315/full-source`.
- Current:
  `shrine-recovery-matched-after-20261011-060925-479/result.json`,
  SHA256 `79E5E409BF6B63A7215B177ACCF8E9C9D95099C6C220CB462CE210C8DB2471EA`.
  118 checks, zero failures, compile and test exits 0.
- Independent review:
  `shrine-recovery-review-20261011-061220-379/result.json`,
  SHA256 `5B56D238343C5BFEB3468C9918002B16038C24B65BF46EE5F0B23C5B64CE1FD8`.
  `PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE`; 50 compiled mutants each failed its
  named intended counterexample, with zero unverified mutations. The review
  also passed 14 evidence-corruption checks and 26 genuine assembly ABI/IL checks.

Expected-failure wrappers passing does not make either baseline product pass.
All earlier failed and incomplete evidence is retained.

The 24 added cases cover completed/partial reward and state receipts across
recovery, exact targets, paid and unpaid client/host round trips, repeated
retirement, host-only commit/cancel crossing, exact renewal identity fences,
callback retirement, new settlement object identity, bounded unresolved
payments, pre-attempt dependency retry, and real floor retirement.

The 16 additional mutants target retained outcome/state/authority/payment
records, combined capacity, local binding/player and host generation renewal,
exact authority owner/generation, captured native-entry revival, uncertain
payment success, host failure sealing, floor clearing, and crossing host commit.
The previous 34 transaction mutants remain required and all pass their
counterexample contract.

Actual Harmony runs on controlled native, Unity, clock, identity and transport
substitutes. The fixture uses codec revision 241; genuine assembly contracts
independently require product revision 130. This is not Unity execution,
actual transport, complete native costs/RNG, outer-envelope execution,
rendering/audio, or isolated dual-end gameplay acceptance.

## Build And Shared Audit

`build-shrine-recovery-review-20261011-061051-441/result.json`,
SHA256 `85C611AE0E26366CB0F3106A9D3B0C8790064640182BC0A960AED5AABD493916`,
compiles all 284 sources against 17 genuine API references. Independent review
verifies the exact source and reference sets, compiler/response/log/artifact
identities, original-baseline changes, incremental two-file changes, and both
earlier passing source freezes.

The current DLL is 3,689,984 bytes:
`build-shrine-recovery-review-20261011-061051-441/EtgMultiplayerMod.dll`,
SHA256 `CCB32750884E58FC0D8F8F67A5E8D3727FFFD897183AAF190D120F917F94659D`.

`audit-tests-shrine-recovery-20261011-061220-486` passes all 330 shared audit
tests. Result SHA256
`CB409388B0D7150197547DC945AD587A946343805EE847A74569D069BD57642E`.
Earlier reliable identity, heartbeat, shot and identity controls remain
separately identified in the preceding candidate note; they are not relabeled
as newly executed recovery runs.

## Preflight And Protection

`../../build/real-play-20261011-061258-423/result.json`,
SHA256 `48C273DBD8E949EAACF7107C8C8A487E4979CB9B51D3DEA345351E7B0CD6D7C4`,
is current-DLL `COMPILE_ONLY`, launched 0. Structured checks verify zero ports,
links, processes or cleanup failures, read-only audit mode, and unchanged
hashes for all five formal files. Save checks cover 70 files and 105 entries,
with zero changed/missing/added/metadata-changed/failure entries.
This does not prove first-native-write isolation or native gameplay.

`protection-shrine-recovery-20261011-061258-368.json`,
SHA256 `0477EDF96746C3BA3E059EDE4F84633428CD6D7CFBBB90EC2C88582B548ABE36`,
reports 27,275 checked, 69 editable changes and 104 violations. Strict,
terminating-error, case-sensitive path/before/after comparison confirms exact
equality with the preceding shrine protection check. The 12 changed triples
also exactly equal the original `drift` records in
`v46-protection-drift-20261010-210442-460/protection-check.json`.
The other 92 are the previously acknowledged historical missing paths.

No formal change was adopted, restored or exempted. No baseline was reset,
failed audit re-finalized, checkpoint published, plugin deployed or game
launched. The installed formal DLL remains SHA256
`81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
Accepted evidence remains unchanged:

- `matrix-v45.json`:
  `0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6`.
- `../../tools/sync_implementation_progress.json`:
  `33C88FC1382AE28F2AFEE022651F4AECDD6850940C65B2F085DCC25222B5E875`.

## Still Open

Nonrequester outcome delivery/backpressure, finite replay capacity, uncertain
partial-native failure recovery, complete checkpoint reconciliation and native
cost/resource semantics remain open. Same-identity admission recovery passing
does not establish arbitrary reconnect, migration or durable native rollback.
No automatic native retry or claimed cost rollback is authorized.

The full goal still requires recovery atomicity, shot production pressure and
queued age/ID exhaustion, companion/orbital/hovering and Agunim resources,
audio pose/RTPC/lifetime/audibility, exact semantic joins, all ten-fault
applicability and isolated dual-end native acceptance. The 12 unconfirmed
formal changes and Unity Analytics first-native-write isolation remain
publication/native blockers, not reasons to stop other safe product work.

The standard `../../tools/sync_implementation.ps1 -Action cleanup` entrypoint
completed after verifying the resolved ledger stays inside the workspace,
checking reparse attributes and finding no active EtG/compiler/Python/dotnet
processes. All three cleaners reported `NOTHING_TO_REMOVE`, zero files, then
`STORAGE_CLEANUP_COMPLETE`. No evidence or formal file was removed.
