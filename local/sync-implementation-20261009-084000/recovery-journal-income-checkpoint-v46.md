# V46 Recovery Balance Snapshot

## Publication Not Accepted

As of 2026-10-10 21:04 local time, V46 has NOT been published. V45 remains the
accepted checkpoint. The fresh audit `local/sync-audit-20261010-203940-539`
passed both pipeline runs, 22 tool-validation assertions and both artifact
collections, but finalization failed `protected_baseline_unchanged`.
The other 15 final checks passed. Counts were 378629 inventory observations,
1348898 relations, 86325 coverage records and 168428 unresolved observations.

During the audit, 12 formal BepInEx files changed and two logs were added.
Observed write times were approximately 20:52-20:57 local time. Formal logs
record PID 19620; the game was no longer running when inspected. This agent did
not launch or deploy a game in this increment. The source of that separate
runtime activity has not yet been confirmed by the user.

`v46-protection-drift-20261010-210442-460/result.json` records exact copies and
hashes of all 14 observed files plus frozen failure evidence. All 281 current
product sources still match the real API build, the installed plugin DLL is
unchanged, and V45 matrix/progress identities remain unchanged.
No formal file was restored, no new protection exception was accepted, and no
failed manifest was rewritten. Independent integration, publication and accepted
checkpoint validation were not run. Retain this failed audit intact; a future
audit must use a fresh directory after the baseline situation is resolved.

The fresh implementation protection result
`protection-recovery-journal-v46-runtime-drift.json` checked 27275 paths and
reported 104 violations: the exact 92 historical records are unchanged, plus
the same 12 changed formal paths. The audit additionally detected the two new
log files. Neither set has been exempted.

Cache cleanup was attempted only after all relevant processes exited and stopped
before any deletion with:
`Cache evidence dependency requires review: G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\sync-audit-20261010-203940-539\audit-validation.json`.
That failed manifest explicitly lists project `__pycache__` files in
`newToolAndTestFilePaths`. These referenced caches are retained with the failure;
no guard was weakened to remove them.

This is a bounded candidate increment, not an accepted checkpoint or full-goal
completion. All eight
groups remain open, the independent semantic denominator is unknown, and terminal
items remain zero. The original continuation and full Pi review queue still apply.

## Product Change

The V45 snapshot captured current native currency but recorded the older durable
income watermark. Actual capture, encode, file framing, decode, restore and income
baseline installation reproduced 105 becoming 110, and a spent balance of 98
becoming 103. The repeated five-credit error occurs across lagging, equal, ahead,
foreign, missing and unreadable separate income journals.

`src/EtgMultiplayerRecoveryJournal.cs` now captures the applied income watermark
alongside the balance, then rejects changed instance, role, run, wire, participant,
host, slot, epoch, floor, player, consumables, wallet, branch, revision, income or
balance before returning a snapshot. It also compares the inventory's captured
currency with that original balance, rejecting a transient mixed inventory vintage.
This does not advance income-file durability or emit a durable acknowledgement.

`src/EtgMultiplayerRecoveryState.cs` changes only ClientJournalFormat from 10 to 11.
Old client files may already pair a credited balance with an older watermark and
cannot be repaired without inventing missing history. They are explicitly rejected.
Host/income file format 10, NPC journal format and wire protocol 127 are unchanged.

## Evidence

All paths below are relative to this implementation ledger:

- Full 281-source V45 freeze: `recovery-journal-before-src-20261010-202755-676`.
- Matched before: `recovery-journal-income-isolated-before-20261010-203354-840/result.json`.
- Matched after: `recovery-journal-income-isolated-after-20261010-203354-917/result.json`.
- Independent proof: `recovery-journal-income-review-20261010-2037/result.json`.
- Real game API build: `build-recovery-journal-income-20261010-2032/result.json`.
- Audit tool tests: `audit-tests-recovery-journal-v46-final/result.json`.
- Controls: `{recovery,recovery-plugin,recovery-coin-grant,recovery-coin-snapshot}-recovery-journal-v46-controls/result.json`.

65 matched checks: 59 before failures, six independent controls unchanged, zero
after failures. 18 compiled product mutants were rejected by their specified cases.
The fixture compiles exact Roslyn member spans and whole product wallet/readiness
modules, not copied recovery algorithms. All 281 sources compile against real API
references. 283 audit tests and 30/114/51/80 existing recovery controls pass.
Earlier compile and intermediate fixture failures remain retained as historical
evidence; only the isolated final runs are the matched claim.

## Fault Coverage

| Fault | Executed evidence or boundary |
| --- | --- |
| Reordering | Restored same-branch duplicate and older income baselines do not recredit. |
| Loss | Missing/unreadable/failed income file, failed client write and fresh retry. |
| Conflicting duplicate | Corrupt payload checksum and future format rejection; broader conflicting transaction receipts remain open. |
| Wrap | Maximum income commit and wallet revision capture change; no new wrapping wire sequence introduced. |
| Expiration | Mixed wire/run/epoch/participant/host/slot scopes rejected before publishing. |
| Budget | Existing recovery operation bound retained, including oversized grants. |
| Pool reuse | Replaced player/consumables objects rejected; native pooled equipment is not exercised. |
| Owner disappearance | Stopped session, changed role/instance/player rejected. |
| Floor change | Capture invalidation on floor change and fresh retry. |
| Recovery | Actual framed client snapshot restore plus baseline installation under six file states and spent balances. |

## Remaining Boundaries

Native equipment, NPC, vitals and filesystem calls have explicit fixture boundaries;
empty inventory does not establish equipment mount atomicity or terminal receipt
atomicity. Real crash durability, actual loaded Unity modules, sockets and dual-end
gameplay remain unverified. No game was launched or candidate deployed. Formal
resources, plugins, saves and configuration remain protected. The known Unity native
Analytics first-write boundary still prevents live launch under the required policy.

Continue the partial-native-inventory failure finding, all other full-review findings,
native audio pose/RTPC/live-playing recovery, exact per-item mappings and the complete
eight-group scope. This checkpoint is not permission to drop those requirements.
