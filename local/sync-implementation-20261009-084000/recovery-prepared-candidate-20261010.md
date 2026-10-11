# Prepared Inventory Ownership: Offline Candidate

Status: PASS_OFFLINE_CANDIDATE_NOT_ACCEPTED. Published V45 and its progress remain
unchanged. No V46 matrix, game launch, deployment, native acceptance or item
closeout is claimed. All eight groups remain open; semantic denominator is
unknown and terminal items remain zero.

## Product Change

The old `clientRecoveryInventoryPrepared` boolean could skip inventory restoration
for a replacement player or changed journal, then publish recovery receipts and
the handshake. The candidate binds a completed pre-load attempt to the exact
player, inventory and consumables containers, pending journal object and canonical
bytes, plugin instance, client role, running session, wire/run/participant/host,
epoch, slot and target floor. Both repeated pre-load and final restoration check
that binding.

Native floor callbacks may legitimately change equipment or refill consumables.
Those live values are not compared with the old inventory snapshot or overwritten
on a valid prepared restore. A successful native installation whose source becomes
invalid is retained as an incomplete, consumed attempt; restoring old bytes does
not silently authorize replay. Existing explicit recovery/character resets clear
both the boolean and its record.

Three product files differ from the immediately preceding equipment candidate:
`src/EtgMultiplayerReconnect.cs`, `src/EtgMultiplayerRecoveryJournal.cs`, and
`src/EtgMultiplayerRestart.cs`. Relative to published V45, the earlier income and
equipment fixes make the total four files, also including
`src/EtgMultiplayerRecoveryState.cs`. Wire protocol remains 127; client file format
11 and host/income file format 10 are unchanged in this step.

## Evidence

Paths below are relative to this sole implementation ledger.

- Before source: `recovery-prepared-before-src-20261010-214112-242`, all 281 files
  matched to `build-recovery-equipment-20261010-2120/result.json`.
- Matched before: `recovery-journal-income-prepared-final3-before-20261010-215507-621/result.json`.
  479 checks, 46 failures; all 425 earlier equipment checks still pass.
- Matched after: `recovery-journal-income-prepared-final3-after-20261010-215507-597/result.json`.
  Same 479 checks, zero failures.
- Independent proof: `recovery-prepared-review-final2-20261010-2157/result.json`.
  23 compiled product mutants detected with all 479 cases completing; exact
  compiler inputs, unmodified Roslyn UTF-16 member spans, raw results and hashes
  retained. The shared-container replacement case independently tests player
  ownership. Prior mutation expectation/coverage failures remain preserved.
- Real API build: `build-recovery-prepared-20261010-2147/result.json`, 281 sources,
  compiler exit 0. Not deployed.
- Income control: `recovery-journal-income-prepared-income-control-fixed-20261010-215002-320/result.json`,
  65 checks including applied-income snapshot and replay handling.
- Controls: `recovery-recovery-prepared-controls/result.json` (30),
  `recovery-plugin-recovery-prepared-controls/result.json` (114),
  `recovery-coin-grant-recovery-prepared-controls/result.json` (51),
  `recovery-coin-snapshot-recovery-prepared-controls/result.json` (80), all pass.
- Existing audit-tool regression: `audit-tests-recovery-prepared-initial/result.json`,
  290 pass. This does not constitute a new incremental audit or a new prepared-
  inventory source classification.
- Independent candidate verification:
  `recovery-prepared-validation-20261010-220119-078148/result.json`, 58 checks pass.
  Verifier: `verify-recovery-prepared-candidate.py`.

## Fault Boundaries

Duplicate or delayed pre-load calls cannot remount; absent pending snapshots and
conflicting snapshot object/content changes are refused. Destroyed/replaced owners,
including a replacement sharing the old containers, scope changes and target-floor
changes cannot reuse the binding. Incomplete attempts remain invalid even after
content restoration. Explicit reset and legitimate floor callback controls pass.

No sequence number or wire layout was added, so wrap/loss transport behavior is
covered only by the existing recovery/coin controls, not new native delivery proof.
The preparation stores one record and at most the existing 1 MiB encoded journal
limit. Repeated serialization latency and actual native actor pooling still need
measurement/acceptance; do not infer per-item or native performance coverage from
these managed fixtures.

## Protection And Remaining Work

`protection-recovery-prepared-final.json`: raw exit 1, 27275 checked, 59 editable
changes, 104 violations. Independent verification confirms the exact prior 92
historical deletions plus the same 12 unconfirmed formal runtime changes. All 14
formal drift snapshots and frozen failed-audit manifests still match. No exception
was added and no formal file was restored or overwritten.

The failed `local/sync-audit-20261010-203940-539` remains immutable. Confirmation of
the formal runtime activity at 20:52-20:57 is still outstanding, so publication and
a replacement incremental audit have not been attempted. This does not block
other offline product work. Failed-audit-referenced Python caches must be retained.

Remaining product work includes post-inventory NPC/drop/vitals atomicity, native
side-effect rollback and full per-item recovery, authored audio native pose/RTPC
and live baseline, the other Pi full-scope findings, semantic inventory mapping
and all eight groups. Authorized native two-end testing still requires first-write
formal-storage protection; no Sandbox or stopped study is used as a substitute.
