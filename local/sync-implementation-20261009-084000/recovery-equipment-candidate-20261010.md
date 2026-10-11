# Recovery Equipment Failure Candidate

Status: OFFLINE CANDIDATE, NOT A PUBLISHED CHECKPOINT.
Published state remains V45, protocol 127, eight groups open, terminal item
count zero and semantic denominator unknown. The failed V46 audit remains
immutable. This change addresses the Pi authority/recovery review's F1 finding;
it does not finish native recovery or the overall continuation objective.

## Actual Product Changes

- `src/EtgMultiplayerRecoveryState.cs` propagates item/gun mount and native-state
  deserialize failures instead of returning apparent success after partial work.
- Recovery reserves an exact player identity before native creation/mutation.
  An uncertain failed actor cannot be retried, including after session or floor
  changes. A fresh player may recover. Eight live failed actors is the hard
  bound; destroyed Unity identities release capacity.
- Preflight failures before reservation remain retryable. Native callback
  reentry is rejected before another mutation.
- Exact restored counts, object membership and final player/session/floor
  ownership are required before success. An empty saved gun list no longer
  receives an invented fallback gun.
- Failed unmounted staged clones are destroyed; all temporary guard flags are
  restored in `finally`. Cleanup errors do not authorize replay or success.
- Existing client, pre-floor-load and host-continuation callers now receive the
  exception before their prepared/applied flags, terminal receipts or handshake.
  Their actual method bodies, not replacement caller algorithms, are exercised.

The before freeze is
`recovery-equipment-before-src-20261010-211634-598`, a 281-source copy of the
previous unpublished income candidate. It is not a V45 source freeze. Only
RecoveryState changed from that copy; compared with published V45, RecoveryState
and RecoveryJournal differ. Client journal format remains 11, host/income format
10, and wire protocol 127.

## Evidence

All paths below are relative to this implementation ledger.

- `recovery-journal-income-equipment-expanded-before-20261010-212002-276/result.json`:
  425 completed checks, 195 failures, successful compile.
- `recovery-journal-income-equipment-expanded-after-20261010-212002-250/result.json`:
  same 425 checks, zero failures, successful compile.
- `recovery-equipment-review-20261010-2125/result.json`: independent frozen
  input, exact Roslyn UTF-16 member spans, compiler argument/source-set and
  matched-case verification; twenty compiled mutants rejected by their named
  counterexamples. Seventeen frozen inputs and nine compiled fixture sources.
- `recovery-journal-income-equipment-income-control-fixed-20261010-212002-262/result.json`:
  65 income-chain controls pass, including the earlier currency snapshot fix.
- `build-recovery-equipment-20261010-2120/result.json`: 281-source genuine API
  compile. DLL SHA256
  `5B14AF793FA5B29E7C6D3DA9BB5D03BC9411381BDA0EB6A7051804C09ED24B09`.
  No deployment or game launch.
- `audit-tests-recovery-equipment-final2/result.json`: 290 audit tool tests pass.
  New F51 is source evidence only:
  `partial_inventory_refused_actor_quarantined_native_acceptance_open`.
- `recovery-recovery-equipment-controls/result.json`,
  `recovery-plugin-recovery-equipment-controls/result.json`,
  `recovery-coin-grant-recovery-equipment-controls/result.json`,
  `recovery-coin-snapshot-recovery-equipment-controls/result.json`:
  30, 114, 51 and 80 controls pass.
- `recovery-equipment-validation-20261010-213131-623054/result.json`:
  55 independent candidate checks pass. This explicitly records
  `checkpointAccepted=false`.

The equipment suite uses three inventory kinds and three actual caller routes,
with 33 kind-specific failure cases covering creation, ground state, pickup,
gun insertion, duct tape, state application, deserialize, inventory clearing,
stats and health callbacks. It additionally covers successful restoration,
fresh versus quarantined actors, destroyed identities, reentry, bounded
quarantine and ten finalization identity/scope replacements.

Native inventory containers, pickup-state codec and ancillary NPC/vitals/I/O
boundaries are managed stand-ins. This is not Unity execution, an exact resource
catalog regression, socket acceptance, or proof of native side-effect rollback.

## Full-Scope Fault Boundary

- Repeated restoration after uncertainty: directly tested, cannot replay native
  operations or publish success.
- Conflicting replacement/native reentry: directly tested for selected player,
  component membership and session boundaries.
- Budget, owner disappearance, floor/epoch change and recovery: selected actual
  methods tested; destroyed identity and eight-actor limits are explicit.
- Packet reordering, packet loss, sequence wrap, packet expiry, true pooled
  native reuse and the complete ten-fault union per semantic item remain open.
  Caller tests must not be relabeled as that network/per-item acceptance.
- F1 still needs native side-effect rollback or an explicit complete failure
  settlement, prepared-inventory ownership across later callers, and atomic
  post-inventory NPC/drop/vitals/terminal receipt restoration.
- F2's earlier snapshot fix and all audio pose/RTPC/live-playing/baseline,
  goop, shrine, player-shot namespace, receive priority, floor timeout,
  companion coverage and full inventory findings remain within the full goal.

## Protection And Retention

`protection-recovery-equipment-final.json` returned raw exit 1:
27,275 checked, 57 editable changes, 104 violations. Exact comparison with
`protection-recovery-journal-v46-runtime-drift.json` proves the same 92 historical
deletions and the same 12 additional formal runtime/configuration changes.
The prior drift capture's fourteen files and failed audit manifests retain
their exact hashes. No new protection exception, overwrite or rollback occurred.
The origin of the 20:52-20:57 formal game/configuration activity is still
unconfirmed by the user.

Do not publish V46 or refinalize its failed audit to hide these differences.
Do not remove the Python caches explicitly referenced by its failed validation.
The standard storage cleanup keeps failed/incomplete audits and their dependencies.
Separate failed fixtures, first audit-rule failure, raw logs, source freezes and
all compiled counterexamples are retained.

Storage cleanup completed with exit zero and `STORAGE_CLEANUP_COMPLETE`:

- `cache-cleanup-20261010-213221-616/result.json`: verified retirement of
  `local/sync-audit-20261010-133107-829/audit.sqlite`, 3,884,728,320 bytes.
- `audit-duplicate-cleanup-20261010-213322-323/result.json`: seven byte-identical
  outputs removed after exact original/hash verification, 1.199 GiB; immutable
  restoration mappings retained.
- `audit-history-retention-20261010-213345-533/result.json`: fourteen old
  successful-audit outputs retained in the shared compressed content store,
  reconstruction and SHA256 verified before loose deletion; net logical
  6.528 GiB reclaimed. No referenced content chunks removed.
- `recovery-equipment-validation-20261010-213622-805454/result.json`:
  all 55 candidate checks pass again after cleanup, including unchanged
  failed-audit manifests, drift snapshots and published V45 identity.

Historical replay of the retired successful audit requires reconstruction into
fresh scratch using the retained recipes/maps. Failed V46 files and their
referenced Python caches were not removed.
