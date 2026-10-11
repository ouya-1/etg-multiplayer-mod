# Recovery restart physical-connection observer

This is a bounded candidate increment, not a checkpoint publication or completion
of the full synchronization goal. Accepted V45 remains unchanged. Candidate V46
remains unpublished; the semantic denominator and terminal mechanism acceptance
remain open.

## Current observer verification

The existing newer probe was inspected before testing. It now resolves
`retainedPeers[participant]` to the exact object in `peers[handle]`, not the
separate `remotePlayers[slot]` presentation object. Admission requires the exact
participant, process, slot, endpoint and valid physical handle, content
verification, no pending recovery/host resume, fresh `lastRx < PeerTimeout`,
and the expected physical connection's `loadedFloor`. Expiry additionally
rejects an active same-participant or same-slot replacement.

No product source was changed for this verification. The current 287 product
sources, 17 references and compiler were checked against
`build-recovery-layout-receipt/result.json`; no identity drift was found.

- `tests/RealPlayRecoveryRestart.cs` SHA256:
  `3C2A2C1E561597A285B83525B633442D872261FCFB7CE773B6B87F21A29DB21F`.
- `tests/ProbeRecoveryRestart.ps1` SHA256:
  `CBBBF854D42BDA565683580E68A01900BE55FE4B64643E8D94DFDCB949DB5638`.
- `tests/RecoveryRestartObserverHarness.cs` SHA256:
  `25AAD18B7886BCA03DD1949298E323536769E86B60F6D4EB0FD1CFF383AEE9DA`.
- `tests/test_probe_recovery_restart.ps1` SHA256:
  `92657720E93A346C99AE735C344014C61EA419C2C31B0C00E8D2376BFE677A05`.

Fresh offline result:
`build/probe-restart-contract-20261011-140448-138/result.json`,
SHA256 `88959ECE317D86636E88F0EDA6FA913225B69864FB648C559EA30CBF23335745`.
It records 164 checks, zero failures and 14 compiled observer mutants killed.
This uses projected helpers and explicit peer stubs; it is not native evidence.

## Authorized native execution

Preflight `build/real-play-20261011-140754-640/result.json` was
`COMPILE_ONLY`, launched zero games. The live run reused its frozen candidate.
Both commands used `-SaveProtectionWaived -PrimaryDisplay -RecoveryRestart`;
only the live command added `-LaunchGame -UserAuthorizedLive`.

`build/real-play-20261011-140833-191/result.json` is automatic `PASS`, SHA256
`E091151395641C586A600899D47F624932765AD92232601CEFED7D1EC0C539B3`.
Candidate SHA256:
`FD8A05B7376DDBD8D33EE897DB33A0EFD3A5CF07135480C449D34F3668B17996`.
Live fixture SHA256:
`BC0A11B4C8E6EF9EF956305DC3107993246328DAA8C8508CE45759B30A13E6BD`.

The launcher owned A PID 9680, original B PID 23320 and replacement B PID 10724.
It interrupted only registered original B, observed host-side expiry, and
restarted B from the frozen actual durable journal through the native menu.
Host and client receipts agree on participant
`00000000000000000000000000000002`, epoch `99397562`, slot 1 and floor 1.

- Old process `a42d6f688c904e25bd4a4c67deeb8713`,
  endpoint `127.0.0.1:18178`, physical handle 1.
- New process `9f31e8d812e74257ada956d9e984bb01`,
  endpoint `127.0.0.1:18181`, physical handle 2.
- Host receipt explicitly identifies `connectionSource=peers`, observed expiry,
  verified content, no recovery/host-resume pending and
  `lastRx=0.012489499524235726 < timeout=8`.
- The replacement recorded one journal restore and one inventory restore,
  exact saved inventory, retired receipts and native input playability.
- Both roles then completed the ordinary second-floor layout/readiness checks.

This remains controlled setup (including the 37-currency/3-key journal).
It is not arbitrary recovery, host restart, native partial-failure rollback,
persistence-failure, audio or complete mechanism acceptance.

## Visual and ownership evidence

OMP, not the coordinator, opened all five requested PNGs. Its raw stream and
correction are retained in `restart-native-vision-20261011-140833.json`,
SHA256 `40EECA645473777F65C6EBFF2963B0E0D7C0629294C9282E2AF2E69A10DF40A7`.
OMP corrected its initial count and HUD interpretation: four gameplay frames
and one connection menu; HUD numeric meanings are not accepted from that report.
The pre-restart and restored first-floor local characters were visible. Both
second-floor rooms rendered, but their local character identity was uncertain
because of scenery occlusion. No second-floor avatar-visibility or audio claim
is made. Static images do not prove physical identity or input acceptance.

`process-finalization.json` records all three owned games disposed, read-only
audits and no finalization failures. No EtG process remained at verification.
All five formal non-save files matched before/after hashes. The installed
plugin remains
`81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
Save changes were authorized; `saveChangesAllowed=true` and
`nativeIsolationVerified=false`. No formal plugin deployment, baseline reset,
formal restoration or log erasure was performed.

The earlier `build/real-play-20261011-132046-870` remains **FAIL** with its
original raw evidence. This new result does not relabel that run.

## Still open

Continue native partial restoration/completion failure, quarantine and
persistence failure, then host continuation and all remaining mechanisms in
the continuation goal. The eight groups, wider resource/owner/floor/session
lifecycles, all required fault classes, actual audio and full semantic
denominator remain in scope. No terminal acceptance count is advanced here.
