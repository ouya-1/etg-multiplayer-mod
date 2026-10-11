# V47 Release Closeout

Prepared 2026-10-11, Asia/Shanghai. This is a post-acceptance release record,
not a rewrite of the accepted checkpoint or any failed audit.

## Accepted Checkpoint

- `matrix-v47.json`: accepted V47, protocol 131, 287 product sources.
- Matrix SHA256: `3FB2F3F0C0D159BBDD59C82D3A3712C7CCE1B1F4851BE7A9D138E63AFBAB1F72`.
- `audit-integration-v47-20261011-203534-039906/result.json`: PASS, 205437 checks.
- `checkpoint-validation-v47-20261011-204324-675944/result.json`: PASS, 89717 checks.
- V45 remains the predecessor. There is no accepted V46.
- All eight groups remain open; the semantic denominator is unknown and
  terminal mechanism acceptance is zero. V47 release is not whole-goal completion.

All paths in this record are relative to this implementation ledger unless
they are absolute. The sole ledger remains
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\local\sync-implementation-20261009-084000`.

## Exact Deployed Distribution

The user's V47 deployment and dist authorization was executed only after
checkpoint acceptance, as an independently recorded transaction.

- Transaction: `distribution-v47-20261011-210731-268/result.json`.
- Result: `PASS_DEPLOYED_AND_PACKAGED`, 90850 checks, zero failures.
- Installed file:
  `G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\plugins\EtgMultiplayerMod.dll`.
- Installed/distributed DLL: 3739648 bytes, SHA256
  `28E4A8A4229DD6573C88713E6593ABCDD6A09A256E9B57B74A2B3F4B364E5BF4`.
- ZIP:
  `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\dist\EtG-Multiplayer-v0.9.6-p131-V47-20261011-210731-268.zip`.
- ZIP: 2344878 bytes, SHA256
  `81D7F345754C1ADC5265B95E2FDFB4F950578641B1FA9926EEAA0E9D0FA5D683`.
- The adjacent `.zip.sha256` file contains the verified archive checksum.
- Rollback bytes: `distribution-v47-20261011-210731-268/previous-EtgMultiplayerMod.dll`,
  SHA256 `81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.

The accepted audit DLL has SHA256
`E56190E175BC519061DBAAE92A676588A78CFA72910E562F26785E15AD42E457`.
It lacked the 63 existing embedded lobby PNGs. The distribution adds those
exact, historically verified resources without recompiling product code.
The audit DLL and distribution DLL are not byte-identical. Their complete
normalized non-resource module bytes are identical: 3717632 bytes, SHA256
`383552B10139BAD7C328C1DD9E8298EB4224C3E8393852F13B5D788657A13ADC`.
Normalization removes only resources, MVID, and PE timestamp. Protocol, IL,
and dependency mutations were independently rejected.

Resource completion: `distribution-build-v47-20261011-205650-961/result.json`
and its `equivalence.json`. The unsuccessful recompile attempt, both earlier
distribution transaction failures, and the missing-resource counterexample
remain evidence, not retrospectively passing attempts.

## Independent Final Readback

`v47-closeout-20261011-212407-715/result.json` reports `PASS_V47_CLOSEOUT`,
54430 checks. Result SHA256:
`7533BC3651E0B128A3203689CE5D3E844556A206AEAF9A1D3507E333F952362C`.

The verifier independently checked the installed DLL against the archive,
all 23 ZIP entries, 63 resources, complete non-resource code equivalence,
287 unchanged product sources, checkpoint/input identities, all 16412 formal
files, and both frozen failed audits' 151 files and exact file sets.

Exactly one formal path changed during deployment: the plugin DLL above.
No formal paths were added or removed. User configurations, saves, logs,
loader/core files, and native bridge were unchanged. No game was launched for
packaging, deployment, or closeout. This is not new native gameplay acceptance.

Nine task-owned workers were settled and released. The unrelated user-owned
retained terminal was left alone. Pi quota failure evidence remains in
`pi-quota-settlement-20261011-204820-556/result.json`.

## Cleanup And Continuation

The verified successful package stage contained 23 disposable copies,
5374923 bytes. Their exact contents remain in the published ZIP; restoration
uses its named entries in a fresh scratch directory.

`v47-closeout-20261011-211736-732/stage-restore-map.json` was written before
deletion. That closeout subsequently failed on PowerShell strict-mode
`Measure-Object -Property bytes` over ordered dictionaries. Its `failure.json`
and frozen runner remain unchanged. The corrected verifier calculates totals
explicitly and verifies the prior removal without deleting anything again.
See `v47-closeout-20261011-212407-715/prior-stage-cleanup-verification.json`.
The successful verification accounts for the earlier 5374923-byte removal;
it does not count the bytes as a second removal.

The supported cleanup command completed with exit 0:

```powershell
& .\tools\sync_implementation.ps1 -Action cleanup -Run .\local\sync-implementation-20261009-084000
```

It reported three `NOTHING_TO_REMOVE` results and `STORAGE_CLEANUP_COMPLETE`.
No audit caches or historical evidence were removed by that command.

No V48 product edits were applied. The reviewed ordinary-shot owner-transfer
proposal is the next candidate, not part of V47. The full continuation goal is
in `goal-continuation-v47-20261011-2130.txt`. The user requested the old session
stop after delivering that prompt; this does not declare the full product
goal complete or pause the user's future new goal.
