# Recovery Failure Protection And Native Fault Evidence

Date: 2026-10-11. Candidate protocol 131, 287 product source files.
Accepted checkpoint remains V45. This is an unpublished increment, not a V46
release or full-goal acceptance. The semantic denominator remains unknown and
terminal mechanism acceptance is not advanced by these test counts.

## Product Counterexample And Fix

`build/real-play-20261011-142702-722` remains FAIL. The fixture threw once after
the real `PlayerController.ClearInputOverride("etgm-reconnect")` completed.
The handshake returned with `immediateInputProtected=false`, although the
managed state and failed receipt were retained. Waiting for the next recovery
tick to restore protection did not satisfy the immediate failure boundary.
Result SHA256:
`3992E40E672564A198126C64516409CFD897AF2582EE06880D9A5BFDE2639B25`.

Relative to the reviewed `lr-rv-20261011-131912/full-source`, the only changed
product source is `src/EtgMultiplayerRecoveryCompletion.cs`. Its completion
catch now validates the captured completion lease, restores the recovery input
override, validates the lease again after the native callback, and restores
damage protection. It retains the active reentry guard until finalization and
marks the retained receipt failed even if protection itself throws. Both the
original failure and a secondary protection error remain observable.

The fix does not publish a partial managed result, replay inventory, roll back
arbitrary native mutations, operate on a replacement player, force readiness,
or make a quarantined player playable.

## Matched Offline Evidence

- `tc-pf-before-20261011-144729-444`: 244 checks, 31 failures on the reviewed
  pre-fix source; raw counterexamples retained.
- `tc-pf-after-20261011-144729-477`: the same 244 checks, zero failures.
- `pf-rv-20261011-145048`: independent `PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE`;
  all 9 named mutants compiled and failed the intended cases; 21 evidence
  corruptions and 8 span corruptions rejected; 59 exact members per projection.
- Shared controls: `recovery-journal-income-pf-equipment-20261011-144912-123`
  (479), `recovery-journal-income-pf-post-20261011-144912-223` (90), and
  `hn-pf-control-20261011-144912-123` (83).
- Whole build: `build-recovery-failure-protection`, 287 sources, 17 real game
  API references, compile exit 0; no deployment.

Review result SHA256:
`254F0C07EC55F0878DFA4A8078340B5A4F21F349C48AC464CCE0B6F9ABFFEBBD`.
Review `full-source/inputs.json` SHA256:
`D1C78DD81587B34DFA0F1DF032D709E57207BF25673E8FBF39B88961E82E8DAA`.
Build result SHA256:
`BD3D5193D0B2466E8F1B59E72D119EB905D7F58E4956C27413F614BF4194041A`.
Candidate DLL: 3731456 bytes, SHA256
`8543211BB7B58FE15E0B3F4BB404FF46A08ECE43EBDE140AA3CDE499CCE04E4A`.

## Native Cases

All four runs used the frozen candidate DLL after a separate COMPILE_ONLY
preflight with zero launches, then `-SaveProtectionWaived -PrimaryDisplay
-LaunchGame -UserAuthorizedLive`. Each completed ordinary two-floor checks
before its explicit controlled fault. None is an ordinary-run, process-restart,
host-continuation, broad fault-matrix, audio, or full-goal acceptance.

| Mode | Native run under `build/` | Result SHA256 |
| --- | --- | --- |
| InputRelease | `real-play-20261011-143423-948` PASS | `B3F7877FB62CDB9A591BD7F1A078D190A9E79BA4AD0C5E272F90144FB1ADD004` |
| HealthCallback | `real-play-20261011-143955-774` PASS | `50C625C776517364A1E5EE0AAF8CBC3A417ACF088C89857BBAE72B6417EDC527` |
| InventoryAfterDestroy | `real-play-20261011-144418-222` PASS | `AC6B911544B1E95B78FCDF471D64D68B0F31A439DFDAD5DC9A5C1487E1969371` |
| Persistence | `real-play-20261011-145655-348` PASS | `DEA725EFDB1A7687558A8DDC6D36ACA5BA3EF9F564E15FF2C322432C62963FAD` |

InputRelease and HealthCallback execute the original native clear/health
mutation before injecting a one-shot exception. On return, input and damage
protection are present, managed state is unchanged, the failed receipt and
journal are retained, and three duplicate/tick checks cannot replay the native
completion or inventory. Both intentionally end non-playable.

InventoryAfterDestroy throws from a postfix after the original native
`GunInventory.DestroyAllGuns`. The same native player remains quarantined and
protected with no journal commit, completion call, or repeated native inventory
attempt. This is protected partial failure, not native rollback.

Persistence holds an exclusive native `FileStream` on the actual journal
`.tmp` path. The product reports the sharing violation, leaves the previous
durable bytes and cache untouched, and makes zero successful writes while
locked. After unlock it persists once without replaying inventory or
completion, validates the decoded journal identity/epoch, and remains playable.
The three later duplicate checks remain inert.

## Persistence Observer Counterexample

`build/real-play-20261011-144912-098` remains FAIL, SHA256
`3412AA281CC2F20ECE27E49ED7BEBAB6F78832DBA7FE87F39769B85490E0CC7E`.
It observed the real sharing violation and unchanged durable bytes, but sampled
`lastClientJournalBytes` before `PrepareClientRecovery`, which intentionally
sets that cache to null. Its byte comparator also rejected null/null.

Only the fixture was corrected: sample after preparation and before the first
recovery tick; treat reference-equal byte arrays, including null/null, as
unchanged. The product persistence implementation was not changed.
`probe-fault-contract-20261011-145604-910` retains 1020 checks with 2 failures.
`probe-fault-contract-20261011-145638-188` passes the same 1020 checks.

The current strict receipt contract
`probe-fault-contract-20261011-145855-330` passes 1020 checks and revalidates
the four actual A/B receipt pairs plus retained durable-file SHA256 values.
Result SHA256:
`2D3C593BC118B1EB305DBBB2401D08C904CC49165B6CDC440F5068F360109B48`.
This reader rejects malformed types, numeric ranges, false/missing flags,
identity/nonce mismatches, invalid native counts, and misplaced cache sampling;
it does not execute Unity. The earlier 969-check/334-failure receipt-reader
counterexamples in `probe-fault-contract-20261011-143750-104` also remain.

## Ownership And Scope

For both failed runs and all four passes, finalization has no failures, both
owned game processes were disposed, and all five formal non-save files are
byte-unchanged. Installed plugin SHA256 remains
`81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
These runs record `saveChangesAllowed=true` and `nativeIsolationVerified=false`;
they are not claimed isolated and do not authorize formal-file changes.

OMP read the four client fault PNGs and both persistence-run floor-2 PNGs.
Its bounded observations are nonblank game rooms, failure banners in the
intentional quarantine cases, and no obvious corrupted rendering. Local-player
identity is uncertain in these static images. On a second image-only read,
OMP withdrew its definite bottom-HUD crop conclusion: content meets the lower
image boundary, but a screenshot crop cannot be distinguished from the native
edge layout in that image. This remains uncertain, not a cleared UI finding.
The two-page raw worker transcript is
`recovery-fault-native-vision-20261011-145655.json`, SHA256
`FC9BB45A7A8BA826EC00FE44FF5979EDDFCECA9D9BE3B9F6FD097177634BF78E`.
The coordinator did not view images. Static pictures do not prove live input,
audio, identity, successful restoration, or full synchronization.

The pre-fault floor checks use the existing controlled probe's entrance
positioning and direct native floor transition. They prove two actual native
floor loads and matching layout/readiness observations, not natural gameplay
progression or an end-to-end campaign.

The next recovery work includes host continuation and its terminal/native
failure paths. The full original scope also remains: shot budgets and exact
leases, transactions, companions/orbitals/followers/hovering guns, authored
loops and termination, audio pose/setters/RTPC/play-stop identity and audibility,
all wider mechanisms, and per-mechanism lifecycle/fault/native evidence.
No accepted matrix, progress manifest, or checkpoint is published by this note.
