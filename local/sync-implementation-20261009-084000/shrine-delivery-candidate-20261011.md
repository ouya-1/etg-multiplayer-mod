# Shrine Delivery Candidate

Status: UNPUBLISHED CANDIDATE, OFFLINE PRODUCT PATHS ONLY.

This extends `shrine-recovery-candidate-20261011.md`; previous notes and frozen
evidence remain unchanged. The accepted checkpoint remains V45, protocol 127,
281 sources. The V46 candidate remains protocol 130, 284 sources. The full
goal in `goal-continuation-v45-20261011-002804.txt` remains active. All eight
groups and the wider player-visible scope remain open; the semantic
denominator is unknown and terminal mechanisms remain zero.

Relative paths below are in this ledger unless prefixed with `../../`.

## Product Change

The preceding recovery candidate could lose committed rewards for observers
under transport backpressure, discard committed work at the active replay
queue limit, and forget unattempted work across admission retirement.

- Committed state/outcome delivery is retained for the original audience.
  Each target snapshots its exact Peer, handle, slot, generation, participant
  and binding. Replacement targets cannot inherit a previous audience entry.
- State must be accepted by the transport before its outcome is sent. Failed,
  blocked, disconnected, consumed-buffer and exceptional sends remain
  retryable. A successful SDK send is not an application receipt: delivery
  repeats every three seconds while its exact context remains valid.
- Retry delay is 0.35 seconds. Outbox sends and direct host replies share four
  sends per tick; scanning is bounded at 128 records. Reentrant callbacks
  cannot replenish that budget. Spent-state scheduling is also bounded.
- Local committed state/outcome receipts are retained before transport
  callbacks. An exception during fanout cannot erase the host's local work.
- Immutable committed state and first outcome/cell are stored before admission
  to the 128-entry active replay queue. A full queue therefore creates backlog
  instead of losing paid work. Round-robin refill prevents unavailable
  dependencies from permanently occupying all active slots.
- Committed work has no five-second request deadline. The separate
  uncommitted host-request deadline remains five seconds. Replay still runs
  at most one native entry per drain and rejects reentrant budget expansion.
- Outcome receipts now share the ledger's 4,096-transaction limit. Repeated
  spent states use a separate bounded map instead of consuming those slots.
  Delivery retains at most 4,096 committed and 4,096 repeated-state records.
- Admission-only retirement preserves the outbox and replay backlog.
  Renewal requires the same exact identities and context and creates a new
  unattempted replay entry. Captured old callbacks cannot become current again.
- Attempted partial native work remains quarantined. Repeated spent-state
  receipts cannot repeat native writes, transfer to a replacement shrine, or
  inherit conflicting donation flags. Floor/run/checkpoint retirement clears
  old delivery and replay work.

Only `../../src/EtgMultiplayerShrines.cs` and
`../../src/EtgMultiplayerShrineTransactions.cs` changed relative to the
preceding recovery candidate. Wire protocol 130 and the false authority
default are unchanged. No application ACK or stronger transport guarantee is
claimed.

## Matched Evidence

All four runs use the same ordered 153 cases, fixture, runner, compiler and
four real Harmony libraries. Complete product files are compiled without
source projection.

- Original protocol-129 baseline:
  `shrine-delivery-matched-before-20261011-064853-314/result.json`,
  SHA256 `0FCE9D4A9A1A80E673C485D9C7A2D46A20041752A9F83BC51227940DB836B069`.
  153 checks, 116 failures. Sources are the identity review's verified
  283-source freeze.
- Initial protocol-130 shrine candidate:
  `shrine-delivery-pre-recovery-20261011-064853-361/result.json`,
  SHA256 `F6969C8186E2B1E8962E24E49CED551EA670F363F797683F8A513D381EC61F8C`.
  153 checks, 47 failures. Sources are
  `shrine-transaction-review-20261011-053938-315/full-source`.
- Incremental recovery candidate:
  `shrine-delivery-incremental-before-20261011-064853-430/result.json`,
  SHA256 `24BE59642E9D2F5C81FF9BA13606EA1C4C6F3E05CACE2B418F456E6CA57BA0C1`.
  153 checks, 31 failures. Sources are
  `shrine-recovery-review-20261011-061220-379/full-source`.
- Current:
  `shrine-delivery-matched-after-20261011-064853-280/result.json`,
  SHA256 `186DE0B56530C48E2CAE91A2F535EE40E8701673CDC99E0B878E76F347114D7A`.
  153 checks, zero failures, compile and test exits zero.
- Independent review:
  `shrine-delivery-review-20261011-064922-488/result.json`,
  SHA256 `2CD24F868EA7B546B190C3D6522F02D5F90E05E43AE3BE423AFD3646DF7B9196`.
  `PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE`; all 78 compiled mutants fail their
  named intended counterexamples, with zero unverified mutations. The review
  also passes 14 evidence-corruption checks and 26 genuine assembly ABI/IL
  checks.

Expected-failure wrappers do not turn failing baseline products into passes.
Earlier development failures and incomplete reviews remain preserved.

The 35 added cases cover requester/host/observer delivery, blocked or lost
state/outcome, SDK acceptance without application receipt, exact original
audience identity, callback exceptions, admission retirement, combined send
budgets, replay backlog/capacity/deadline/fairness, immutable outcome cells,
new replay-entry identity, and spent-state deduplication boundaries. The
28 added mutants exercise those guards; the previous 50 transaction and
recovery mutants remain required.

Actual Harmony executes on controlled native, Unity, clock, identity and
transport substitutes. Fixture codec revision 241 is independent of genuine
product revision 130, which the assembly contract checks explicitly. This
does not execute Unity, the actual transport or outer envelope, complete native
costs/RNG, rendering/audio, or isolated dual-end gameplay.

## Build And Shared Audit

`build-shrine-delivery-review-20261011-063830-345/result.json`,
SHA256 `6C060F3431DE641D59F7A182A6596CCCAB90F448B9BE21F1E06A0AF25214E382`,
compiles all 284 sources against 17 genuine API references. Independent review
verifies complete source/reference sets, compiler/response/log/artifact
identities, the original baseline's exact changes, both incremental
two-file change sets, and all three earlier verified source freezes.

The current DLL is 3,694,080 bytes:
`build-shrine-delivery-review-20261011-063830-345/EtgMultiplayerMod.dll`,
SHA256 `F0C7614849529DF33020BF1821BA62C0D0AB21EAE64CB67643F7E1F2158A37C9`.

`audit-tests-shrine-delivery-20261011-064556-999` passes all 330 shared audit
tests. Result SHA256
`DB75499714EBC4FA3407748C03FBE91AC11E7D124F216BC230058A669951C81C`.
Earlier reliable identity, heartbeat, shot and identity controls remain
historical controls recorded in previous candidate notes, not new delivery
runs.

## Preflight And Protection

`../../build/real-play-20261011-064557-179/result.json`,
SHA256 `373EE324A40A4EAE3D9E263160F0280CFFBC665371CCBC0EEAB7E2B6F166B54E`,
is current-DLL `COMPILE_ONLY`, launched zero. Strict structured checks verify
zero ports, links, processes or cleanup failures, read-only audits, and all
five formal file hashes unchanged in the recorded before/after snapshots and
on disk. The after snapshot uses `before`, `after` and `unchanged` fields,
not the before snapshot's `Hash` field; an initial incorrect field assertion
was diagnosed and rerun against that actual schema.

Save checks cover 70 files and 105 entries with zero changed, missing, added,
metadata-changed or failure entries. This is not first-native-write,
ACL/ADS/registry isolation, or native gameplay proof.

`protection-shrine-delivery-20261011-064659-425.json`,
SHA256 `C1CA120CE9659EE801F9E0AFE16B7DCF864CA8C35A4FD46BFC4F697E44FB5E8B`,
reports 27,275 checked, 69 editable changes and 104 violations. Strict,
terminating-error, case-sensitive path/before/after comparison confirms all
104 exactly match the preceding recovery protection check. The 12 changed
triples exactly match the original `drift` records in
`v46-protection-drift-20261010-210442-460/protection-check.json`; the other
92 are the previously acknowledged historical missing paths.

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

This verifies bounded offline retry and replay behavior, not end-to-end
application acknowledgement. Permanent transport failure, requester identity
disappearance after commit, arbitrary reconnect/migration, complete checkpoint
reconciliation, uncertain partial-native failure recovery and native
cost/resource semantics remain open. Old payment is not transferred to a new
identity, and no automatic native retry or claimed cost rollback is authorized.

The full goal still requires recovery atomicity, shot production pressure and
queued age/ID exhaustion, companion/orbital/hovering and Agunim resources,
audio pose/RTPC/lifetime/audibility, exact semantic joins, all ten-fault
applicability and isolated dual-end native acceptance. The 12 unconfirmed
formal changes and Unity Analytics first-native-write isolation remain
publication/native blockers, not reasons to stop other safe product work.

After checking resolved workspace/ledger paths, absence of reparse points and
absence of game/compiler/Python/dotnet processes, the standard ledger cleanup
completed successfully. All three cleaners reported `NOTHING_TO_REMOVE`,
zero files, followed by `STORAGE_CLEANUP_COMPLETE`. All 13 hashes in this note
were checked against their retained files. No evidence or formal file was
removed.
