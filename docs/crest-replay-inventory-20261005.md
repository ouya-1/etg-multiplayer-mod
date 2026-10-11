# Deferred Crest Replay Inventory Guard

Status: offline candidate. No game was launched or formal plugin deployed.
This document records the earlier replay-only snapshot; the later local
confirmation guard is documented in
[crest-confirmed-offering-20261005.md](crest-confirmed-offering-20261005.md).
This extends the completion replay described in
[crest-completion-replay-20261005.md](crest-completion-replay-20261005.md);
it does not implement a distributed offering transaction.

## Counterexample

The native opening coroutine removes the first Cathedral Crest found in each
native player's inventory. `PlayerController.RemovePassiveItem(int)` then
removes the first matching pickup ID, not a particular item instance.

After a completion record was received but before native initialization allowed
replay, a player could lose the original crest and acquire another of the same
ID. The previous adapter would consume that replacement.

The pre-fix actual-source fixture reproduced this as:

`FAIL: delayed replay cannot consume replacement crest`

Evidence: `build/crest-state-20261005-064032-911/baseline/result.log`.
The native inventory boundary is modeled in this fixture; this is not evidence
that the reported historical multiplayer session encountered this sequence.

## Change

- First admission of a completion record captures the local native players and
  their first crest instances. Duplicate and newer copies of the same terminal
  record cannot replace this captured set.
- Deferred replay carries that set into the existing native observer. During
  each single `MoveNext`, a scoped removal prefix checks the exact native
  first-by-ID target, its player, and a one-use permission.
- Replacement items, replacement players, and crests acquired after admission
  are not eligible. The original captured crest still uses native removal.
  The adapter does not directly remove inventory items or change doors.
- A `finally` restores the prior scope on yield, completion or exception.
  Ordinary removal outside the native replay step, unrelated passive removal,
  and existing host/local offerings retain their original behavior.

## Verification

- `build/crest-state-20261005-065007-259`: 91 checks and 23 exact-failure
  mutations; full adapter/wire source against native boundary stubs.
  Coverage includes replacement instances/players, repeated terminal packets,
  two native players, native first-by-ID aliases, one-use consumption, nested
  scope restoration, yields, exceptions, and ordinary local offerings.
- `build/crest-state-native-il-20261005-065007-281`: 21 structural checks of
  actual game/product DLLs, including three removed-instruction mutations.
  They verify native removal signatures/calls and installed guard/scope
  structure, not full native execution or Harmony scheduling.
- `build/npc-interaction-batch-20261005-065007-473`: 79 adjacent checks.
- Six source inputs and five IL inputs matched frozen and current hashes.
- `build_and_run.ps1 -BuildOnly`: `BUILD-OK NOT-DEPLOYED`, existing warnings.
- Ordinary Abbey compile:
  `build/real-play-20261005-065122-128/result.json`, `COMPILE_ONLY`,
  `launched=0`. All 76 tasks remain UNCOVERED in its coverage report.

| Input | SHA256 |
| --- | --- |
| src/EtgMultiplayerCrestState.cs | 493EDCE2E8CAF4DFFC6BF88E66864E224BE18492B88E041334EEA752097EECB9 |
| tests/CrestStateTests.cs | 107CC0EA9C733921D9826510D7CEE07647974BC305F3F5D3FA519F7821A9FE10 |
| tests/test_crest_state.ps1 | 0A4F9E7100DA5B2B74EBAC1F9947B7D3CF938BBD7AB6891A5D14E6B90D8A394B |
| tests/CrestStateNativeIlTests.cs | 903CAACA779F2A32E994EC04B470DAAA64E590DA355549D52D112C1577ED04BF |
| build/EtgMultiplayerMod.dll | C1D9E89F2F634FFF07FC3BCEBC65DB7366A36F89554A29859A04DF44A6B23532 |

Protocol remains p101; the wire format did not change. The compile receipt's
formal installed DLL remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

## Remaining Acceptance

The captured set is local inventory at first packet admission, not inventory at
the time the host accepted an offering. Loss or acquisition before that packet,
fresh admission after a network reset, client-initiated approval, atomic
cross-peer consumption and failure/reconnection recovery remain unresolved.
The existing local client conversation is not made authoritative by this guard.

Actual native inventory destruction/stat updates, other Harmony interactions,
door presentation/collision, passage and subsequent loading still need the
frozen ordinary-play batch. No full GOAL task is closed here.
