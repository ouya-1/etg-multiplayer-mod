# Confirmed Crest Instance Guard

Status: offline candidate. No game was launched or formal plugin deployed.
This extends [deferred replay inventory protection](crest-replay-inventory-20261005.md);
it does not implement host approval or a distributed offering transaction.

## Counterexamples

The conversation checked `HasCrest`, which cannot distinguish a confirmed crest
from another instance of the same pickup ID. Replacement before confirmation
or during UI cleanup could therefore submit an unconfirmed item.

The actual conversation fixture reproduced both failures:

- `FAIL: replacement crest is not the confirmed offering`
- `FAIL: cleanup cannot substitute the confirmed crest`

Evidence: `build/npc-interaction-batch-20261005-071942-571`.
These are modeled native boundaries, not proof of the historical multiplayer
incident's cause.

## Change

The conversation retains the exact first crest before showing the options and
rechecks that player/item pair when showing, accepting, and leaving the UI.
Successful confirmation schedules the existing native opening observer with
that exact offering. The first `MoveNext` revalidates it before admitting native
work; replacement before that step cancels without consuming the replacement.

The existing per-`MoveNext` removal scope now also protects these scheduled
local offerings. It permits native first-by-ID removal only for the captured
player/item, once, and restores the previous scope in `finally`. Other native
players' offerings use the captured local set. Native removal and opening remain
native calls, not direct inventory or collider mutations.

Rejected scheduling and exceptions dispose the observer. Duplicate schedules
cannot admit a second native opening. This is exact-instance protection, not
atomic opening/payment or a guarantee that a partially failed native opening
can be rolled back.

## Verification

- `build/crest-state-20261005-072616-692`: 119 actual-source checks and 29
  exact-failure mutations, including 28 added host/client scheduling checks
  and six added mutations. Native Unity boundaries are stubbed.
- `build/npc-interaction-batch-20261005-072105-511`: 81 checks, including the
  two actual-conversation replacement cases.
- `build/npc-responses-20261005-072616-682`: 50 checks and 12 mutations.
- `build/crest-state-native-il-20261005-073143-060`: 25 structural checks of
  the actual native/product DLLs, not execution of Harmony or Unity coroutines.
- `build/npc-native-il-20261005-073143-253`: 174 structural checks. The stale
  hard-coded protocol assertion now reads the current hashed protocol source;
  disk-format assertions remain unchanged.
- `build_and_run.ps1 -BuildOnly`: `BUILD-OK NOT-DEPLOYED`.
- Ordinary Abbey compile:
  `build/real-play-20261005-073143-311/result.json`, `COMPILE_ONLY`,
  `launched=0`, `expectedWorldCount=7`. Its coverage report leaves all 76 tasks
  UNCOVERED and full acceptance false.

| Current Input | SHA256 |
| --- | --- |
| src/EtgMultiplayerCrestConversation.cs | F7E4C8D8D158B8119B493E40EFAC90D6501DFACC443E354BD941EF50CE0120CB |
| src/EtgMultiplayerCrestState.cs | 0113E4AAFF53C323972BC7F4FBAB2E75FD21933D3CB340F02275D29EFC6A8145 |
| tests/CrestStateTests.cs | 62577D2D45BC007169FA5B34E39C55F8CFA282745F50E4BE345E58A32E96A540 |
| tests/test_crest_state.ps1 | E9B75751415EB190825F53B2387BA0EDFF3C16B5F97B89C351BE5243AD000AE1 |
| build/EtgMultiplayerMod.dll | 9C98B2701ED7DDBF28B56FB5813F8566587109BE347AE860BB799F0407F86D45 |

Protocol remains p101. The compile receipt's formal installed DLL remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

## Remaining Acceptance

Client-initiated host approval, cross-peer atomic consumption, recovery after
failure/reconnection, and inventory changes before the first completion packet
remain unresolved. Local client confirmation is still not host-authoritative.
The native opening may have irreversible side effects; this guard does not
invent rollback or prove payment/opening atomicity.

Native destruction/stat effects, interaction with other patches, door
presentation/collision, passage and subsequent loading require the frozen
ordinary-play batch. No complete GOAL task is closed by this change.
