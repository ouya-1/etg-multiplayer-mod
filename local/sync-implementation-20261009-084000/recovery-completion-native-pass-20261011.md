# Controlled Native Recovery Completion

Status: bounded native PASS; not process-restart or full-goal acceptance.
Accepted checkpoint remains V45 / protocol 127 / 281 sources.
Candidate remains unpublished V46 / protocol 131 / 287 sources.

## Frozen Run

- Run: `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\real-play-20261011-123011-067`
- Supported runner: `tests/run_real_play_probe.ps1`, with `-LaunchGame -UserAuthorizedLive -SaveProtectionWaived -PrimaryDisplay -RecoveryCompletion`.
- Result: PASS, two native processes, two floors, Direct UDP, seed 892748981.
- Product SHA256: `3F420572E1A152C706C68D3232084CF2AD9136C7EFEE342BEF5A49071A429D40`.
- Fixture SHA256: `46CB1D1CBE04A78E1D54EBD1759BD3EB303FC5C59C1EED7843BA80AD1110D5CF`.
- Installed plugin remained `81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
- `result.json`: 1722 bytes, SHA256 `B850C178C3F87E673A1725B292833BCBC98AD53B38D47D1EA73CD17F40C1011F`.
- `source-hashes.json`: 4872 bytes, SHA256 `ACF8F27F49542F633894AE64865332FA847A889F992D7307A502243B005F511F`.
- `A/recovery-completion.json`: 551 bytes, SHA256 `32E369B181F8F6B0ACA2DF08CD790FBE14A8E98D4F3D80999F3405AA414E071A`.
- `B/recovery-completion.json`: 551 bytes, SHA256 `D112426E1BD6EF2AD91BC3A86C4CB453F0476330F5248554C985074B9F676CA7`.

## Observed Scope

Two successive real journal restorations used the same native player. The host
handled real requests. Dropping the first acknowledgement in each cycle caused
successful retries; cycle two rejected the previous nonce. The client executed
two journal restores and two native inventory clears, then retired both
successful receipts. Four real health callbacks kept managed state staged and
rejected four nested completion attempts. Items, ammunition and wallet contents
were preserved. A subsequent durable journal was written and both peers reached
the second floor.

Native inventory observation was
`GunInventory.DestroyAllGuns-inside-client-journal-restore`; the product restore
method itself was not patched. Journal entry and the host vitals stimulus were
controlled setup, not an actual outage or process restart.

Visual inspection covered `B/recovery-cycle2.png` and `B/floor2.png`: native
player, HUD and second-floor room rendered. Both owned processes exited; fault
checks completed without recorded faults. Failed startup, observer and native
owner runs remain intact.

The user's m00326 policy was applied: save changes allowed, isolation validation
skipped, native isolation NOT claimed. No isolation research is required.
Process-restart recovery, host continuation, native rollback/persistence-failure
boundaries, all eight groups and wider player-visible synchronization remain open.
