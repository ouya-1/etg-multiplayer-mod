# Recovery Layout Receipt Increment

Recorded 2026-10-11, local time Asia/Shanghai.

Status: the bounded connection-layout receipt fix has passed independent
offline product-path verification. Native snapshot delivery and client recovery
advanced past the original failure. The complete RecoveryRestart run is FAIL,
not accepted; its host readiness observer requires a separately verified fix.
No checkpoint was published and no formal plugin was deployed.

Accepted V45 / protocol 127 / 281 sources remains unchanged. The working
candidate is unpublished V46 / protocol 131 / 287 sources. All eight groups,
the wider player-visible synchronization scope, and the semantic denominator
remain open. Terminal mechanism acceptance is still zero.

Paths below are relative to this sole implementation ledger unless identified
as project-relative. The project is:
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`.

## Product Delta

Relative to `ns2-review-20261011-122020/full-source`, only
`src/EtgMultiplayerSession.cs` changed in the complete product source set.
Immediately after the null guard in
`private void DiscardConnectionWork(Peer connection)`, lines 779-783 reset:

```csharp
connection.loadedFloor = 0;
connection.layoutFloor = 0;
connection.layoutHash = 0;
connection.layoutJudgedFloor = 0;
connection.genAuthoritySend = null;
```

A returning participant retains its Peer object. The generation-authority
waiting condition includes
`(peer.layoutFloor != hostFloorCounter || peer.layoutHash == 0u)`.
Old nonzero layout receipts survived the original connection, so the host
could withhold the replacement process's snapshot. These receipts belong to
the connection, not the durable participant. Existing transport, queue, origin,
pose, and baseline cleanup is retained. Participant/process/seat identities and
authoritative world state are preserved.

Source SHA256:
`D6ABF70C026503864F188E4A7BDFC649A83CF51AA26ABC3815122243EF39ADE2`.

## Offline Verification

New project-relative test files:

- `tests/RecoveryLayoutReceiptTests.cs`
- `tests/test_recovery_layout_receipt.ps1`
- `tests/verify_recovery_layout_spans.ps1`
- `tests/test_recovery_layout_review.py`

Matched evidence:

- `lr-before-20261011-131158-023/result.json`: 41 cases, 17 failures.
- `lr-after-20261011-131158-034/result.json`: the same 41 cases, zero failures.
- `lr-rv-20261011-131912/result.json`:
  `PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE`; nine compiled mutants rejected.
- Independent regeneration checks all 13 Roslyn member projections, including
  source spans, hashes, extractor identity, and parser identity. Eighteen
  evidence corruptions and four span corruptions are rejected.
- `tc-lr-control-20261011-131231-157/result.json`: 237 completion controls pass.
- Project-relative `local/floor-readiness-scheduler-20261011-131158-185`:
  27 scheduler controls pass.
- `build-recovery-layout-receipt/result.json`: successful actual game API
  compilation, 287 sources and 17 references. The whole-source comparison
  establishes the exact one-file product delta.

The cases execute real projected cleanup, scheduling, packet construction,
and wire definitions. Admission and transport remain explicit fixtures; this
is not Unity execution. The mutants omit each of the five resets, omit all
five, change another peer, erase participant identity, or omit origin
retirement. Each specified counterexample rejects its compiled mutant.

The first review at `lr-rv-20261011-131821` remains retained. It was invoked
with `--build` pointing to `result.json` instead of its directory and failed
with a `result.json\result.json` FileNotFoundError before review completion.
The corrected fresh run did not overwrite the failure or weaken assertions.

Evidence SHA256:

- Before: `8C4D757E6E142E526F442147A871588B1EE53EC810B06FEA9C38DA47972DE4B7`
- After: `53F86E825DA40E341ED0201858E6645B0777025CC05E36826C30D3703420FDAB`
- Independent review: `D34D527C112CA0D38617B5B52EBF728132B92FFB98C592E820E93176B4108BB1`
- Completion control: `885C4F6C0FB9B25ACDAFAF0D4110A65A2760F45B4810BA70B8305EC4D3937E05`
- Build result: `FF1562F75F1B552CB3D880E5C380B74952ACFE5B236E67AF8FDB90552DB35D20`

Next incremental source baseline:
`lr-rv-20261011-131912/full-source`.
Its `inputs.json` SHA256 is
`D9DF84CEB08E0C68FE5B95713F9A207A3346FDDD02E7070F948CA722CBA9D0F1`.

Built DLL: `build-recovery-layout-receipt/EtgMultiplayerMod.dll`,
3731456 bytes, SHA256
`FD8A05B7376DDBD8D33EE897DB33A0EFD3A5CF07135480C449D34F3668B17996`.

## Native Verification Boundary

The supported project-relative `tests/run_real_play_probe.ps1` was used with
`-SaveProtectionWaived -PrimaryDisplay -RecoveryRestart`.

Project-relative `build/real-play-20261011-132019-595` completed COMPILE_ONLY
with zero launched games. Its frozen product DLL was then used with
`-LaunchGame -UserAuthorizedLive` in the fresh run:

`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\real-play-20261011-132046-870`

That run's final `result.json` is FAIL: three game processes were launched and
one registered original client was deliberately interrupted. The failure is:

```text
PROBE_FAILED A: FAIL System.TimeoutException: restarted client is admitted and floor-ready
```

The native process IDs were host A 26156, original B 31932, and replacement B
19136. The original B's ownership was verified before termination; its exit
code was -1. Host expiry was observed before replacement startup.
Participant `00000000000000000000000000000002`, slot 1, floor 1, and epoch
96533500 were retained. The process identity changed from
`bec57443cc7f4286bed0d376ebe9eb73` to
`d2a44fea83254545bc0f152c477ab6ae`; the endpoint changed from 18178 to 18181.

The frozen interrupted durable journal is 456 bytes, SHA256
`F346DC799907F614A8BF89E43A134EBC724C840133E70356E41E156AD526292B`.
The replacement process decoded that actual product journal and clicked the
native reconnect menu. Its `B-restarted/recovery-restart.json` records bounded
client-side PASS: one journal restore, one inventory restore, native input
playable, inventory preserved, and successful receipts retired.

Unlike the preceding `build/real-play-20261011-130017-053` failure, the new
client received and applied the generation-authority snapshot:

- `B-restarted/player.log:466`: GENAUTH-RECEIVE, floor 1, 35166 bytes.
- `B-restarted/player.log:538`: GENAUTH-APPLY, floor 1, 224 keys.
- `B-restarted/player.log:815`: chunks 32/32, snapshotReady=True.
- `B-restarted/player.log:845`: layout replay, 23 rooms.
- `B-restarted/player.log:966`: ready-send-attempt.
- `B-restarted/player.log:989`: journal and inventory restored.
- `B-restarted/player.log:1022`: original slot 1 playable.
- `A/player.log:1644`: LAYOUT-MATCH, floor 1, slot 1, F0596608.

The native reconnect-menu and recovery-restarted screenshots were visually
inspected. The dungeon, player, and HUD rendered; the recovery HUD showed
37 currency and 3 keys. This does not establish host-side completion or the
second-floor continuation, both missing from the overall failed run.

Native result SHA256:
`90308B6A8FD3A4562FCDDBFCF812E7824E3B1CD7897AF285E1990010229C2B2B`.
Client receipt SHA256:
`070A1DCE41B19503E55E8411F0EB56CB193BB4F66E1774CFE454E9F451723D6D`.
Fixture SHA256:
`F6C5AB88E4C39297E93E4DB663DE029017B4F0C2B73A1BA490F4BA8C032AEDBF`.

## Next Observer Issue

The exact current source distinguishes display/admitted player objects from
physical connection objects:

- Project-relative `tests/RealPlayRecoveryRestart.cs:160` and `:171` get the
  peer from `Field<IDictionary>("remotePlayers")[before.slot]`; the latter
  readiness predicate reads `loadedFloor` and `recoveryRequired` there.
- Project-relative `src/EtgMultiplayerSession.cs:600` allocates a separate
  `player = new Peer()` for `remotePlayers[slot]`.
- Project-relative `src/EtgMultiplayerFloors.cs:867`,
  `private void HandleFloorReady(byte[] packet, PeerHandle source)`, resolves
  the connection through `peers.TryGetValue(source, out peer)` and at line
  885 writes `peer.loadedFloor = hostFloorCounter`.

The timeout therefore does not by itself prove the product connection failed
to become ready. This probe issue was identified but NOT edited in this
increment. Next, bind the observer to the exact current participant, process,
slot, handle, and physical connection, while preserving separate admitted
identity checks where appropriate. Verify false-positive and false-negative
counterexamples before a new supported COMPILE_ONLY and complete native run.
Do not force product readiness, extend a timeout to hide the issue, or count
the existing client receipt as an overall PASS. Any remaining product failure
must retain its own counterexample and correct ownership boundaries.

## Policy And Closure

The user's stop-isolation direction remains active. These runs explicitly
permit save changes and record `nativeIsolationVerified=false`; they are not
isolated tests. Do not restart isolation research or make save protection a
prerequisite. The precise earlier 12 changes and two PID19620 logs have
separate provenance acknowledgements retained in this ledger. None of this
authorizes formal deployment, a protection-baseline reset, or rewriting old
failed evidence.

The five protected non-save formal files remained unchanged. Installed plugin
SHA256 remains
`81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
The native run's `process-finalization.json` has no failures; all three game
processes were disposed. Its SHA256 is
`AA5D06FDF32C80BAF83AA459E341035C380CF18455413C39673226C910C3113C`.

At 2026-10-11 13:28 +08:00, closure rechecked absolute project/ledger
containment, absence of reparse roots and task processes, all three process
disposals, the five current formal hashes, and current review/source/DLL
identities. The standard command completed with exit 0:

```powershell
.\tools\sync_implementation.ps1 -Action cleanup -Run .\local\sync-implementation-20261009-084000
```

The storage coordinator returned three NOTHING_TO_REMOVE results, each with
files=0, then STORAGE_CLEANUP_COMPLETE. No evidence or temporary files were
deleted, so no restore map is required for this closure. Failure runs, raw
logs, source freezes, native images, and manifests remain retained.

The user requested finishing this small task, a full-scope continuation goal
prompt, then pausing the current session's goal. The next session's objective
is not limited to the observer fix or V46 publication. Full restart acceptance
and all remaining implementation/acceptance work continue there.
