# Client Recovery Namespace Increment

Accepted checkpoint remains V45/protocol 127/281 sources. This is unpublished
V46 candidate evidence, protocol 131/287 sources, not full-goal acceptance.

## Product Fix

Only the host creates `runId` in `StartSession`. A client may legitimately retain
`Guid.Empty`; the existing recovery namespace already falls back to participant
identity. The journal capture and handshake-ready guards no longer reject this
valid client state. Journal capture explicitly requires nonempty participant
identity. Exact captured run, participant, wire, native owner and peer leases
remain enforced.

Only `src/EtgMultiplayerRecoveryCommit.cs` and `src/EtgMultiplayerReconnect.cs`
changed relative to `tc2-review-20261011-113450/full-source`.

## Verification

- Post-inventory: 90 checks, before 1 failure, after 0.
- Handshake: 83 checks, before 2 failures, after 0.
- Completion: 237 checks, before 2 failures, after 0.
- Equipment control: 479 checks, 0 failures.
- `ns2-review-20261011-122020/result.json`: PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE,
  all 9 declared compiled mutants rejected; no Unity execution.
- Review SHA256: 561540C723A2A4D0F7CC1E32BD6C4202B87F9F742B62D6105447866D7DA65E6B.
- Source freeze: `ns2-review-20261011-122020/full-source/inputs.json`,
  SHA256 4C03FBDC6B1BD259457F17D9B7630DDB67C18FCC1737E74C46C6D7986B07DD22.
- Genuine API build: `build-recovery-client-namespace`, 287 sources, 17 references.
  DLL 3730944 bytes, SHA256
  3F420572E1A152C706C68D3232084CF2AD9136C7EFEE342BEF5A49071A429D40.

The first namespace review remains incomplete and retained. Its missing mutation
spans were repaired with optional independent Roslyn spans for the two complete
journal lease members; the default 73-member projection and corruption controls
remain verified. Historical failures and source freezes are not overwritten.

## Native Follow-Up

`build/real-play-20261011-122505-567` used that exact DLL and progressed beyond the
previous initial native-owner rejection. Its log records actual journal/inventory
restoration and the first real acknowledgement. It then failed cycle 1 with a
callback exception and correctly retained the failed completion attempt.

Source inspection found the probe's managed-state snapshot requesting three
nonexistent fields: `nextRescueSequence`, `nextLocalShotSequence`, `localMeshSequence`.
The real product fields are `localRescueSequence`, `nextPlayerShotId`,
`nextPlayerMeshId`. The snapshot runs inside the real health callback before its
nested-call try/catch, so the invalid reflection access throws back through the
native health setter. Probe field names and preflight validation are corrected;
the product DLL is unchanged. A fresh native run is required.

Save isolation research remains stopped under user policy m00326. These runs
explicitly waive save protection and do not claim isolation. All eight groups,
the wider synchronization scope, real restart recovery and full native acceptance
remain open.
