# Identity Announcement Candidate

Status: UNPUBLISHED CANDIDATE, OFFLINE PRODUCT PATHS ONLY.

The accepted checkpoint remains V45. This continues the V46 candidate, moves
its incompatible wire revision from 128 to 129, and does not publish V46.
No game process, formal deployment, baseline reset, or protection exception
was performed. The complete goal in `goal-continuation-v45-20261011-002804.txt`
remains open, including every visible mechanism and native dual-end acceptance.

All relative evidence paths below are under this implementation ledger unless
prefixed with `../../build/`, `../../tests/`, or `../../src/`.

## Product Changes

- Identity packets now have an exact 56-byte contract. The original identity
  fields are followed by wire GUID at offset 28, active epoch at 44, nonzero
  source sequence at 48, and host roster revision at 52. Rosters are exactly
  40 bytes and carry the wire GUID at offset 24.
- The real producer uses the client's own admitted origin binding. Invalid
  slot, character, participant, binding, or wire inputs cannot emit an identity.
  The host canonicalizes an incoming seat from its accepted connection and
  creates its own sequenced, current-roster relay.
- Four bounded identity cursors and four retired-binding fences reject stale,
  duplicate, conflicting, cross-wire, cross-epoch, and retired-owner identities
  before changing remote character/participant/binding state.
- Origin binding numbers are monotonic and non-reused within a wire session;
  they are NOT compared as wrapping packet sequences. Packet sequence wrap
  still uses the existing serial comparison. Namespace state resets only when
  a different nonempty wire is observed.
- Admission binds the exact accepted source Peer, participant, binding,
  content/recovery state, local slot/binding, host handle, and current roster.
  Removal and callback reentry cannot erase a newer cursor, source, or member.
  The roster cleanup pass has its own exact lease and captured context.
- Pose admission requires an accepted identity. An old pose cannot recreate a
  removed member or promote a roster/heartbeat placeholder to an owner.
  Periodic unchanged identity updates do not repeatedly log character changes.
- The identity relay snapshots recipients and rechecks source ownership plus
  exact recipient object identity before each send.

Changed product files relative to the preceding 282-source candidate:

- `../../src/EtgMultiplayerIdentity.cs`
- `../../src/EtgMultiplayerSession.cs`
- `../../src/EtgMultiplayerMod.cs`
- `../../src/EtgMultiplayerProtocol.cs`
- Added `../../src/EtgMultiplayerIdentityAnnouncements.cs`

Audio/coin packet definitions were not changed. Their bounded source-review
profiles now explicitly recognize 129 alongside the previously reviewed
versions. Future 130/255 and unsupported old versions remain negative controls;
the verification ceiling remains source evidence, not native acceptance.

## Matched Product Evidence

Before source:
`player-shot-lease-review-20261011-022658-227/full-source`.
The independent review binds all 282 frozen source hashes to that prior
passing review's source-freeze descriptor.

- Before: `identity-announcement-before-20261011-033633-802/result.json`
  SHA256 `E30414B77C1753C682EFEA79122F0AD7371C15E015183D0F4E95CE896D13CE3A`.
  Compile exit 0, 73 checks, 54 actual failures, expected-failure wrapper passed.
- After: `identity-announcement-after-20261011-033633-783/result.json`
  SHA256 `9967ED5DE20EDEB221DB8A0FE8875CC9A75984C1D05F413A0A03E7EAA3F3E997`.
  Compile exit 0, the same ordered 73 checks, zero failures.
- Independent review:
  `identity-announcement-review-20261011-033704-195/result.json`
  SHA256 `954C2D6DD4822CE37A16EC43728C4F65CCF2AC1FDE16113404B0BB69FA01A611`.
  Status `PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE`.

The runner executes the complete actual outer `HandlePacket`, actual identity
producer/admission/relay, roster producer/consumer, actual pose admission, and
the actual shot paths used to detect owner resurrection. Independent Roslyn
verification reconstructs the complete generated file, including exact packet
shape projections, from 140 before / 141 after ordered source entries. Source
offsets, generated offsets, parser DLLs, frozen inputs, compiler command,
compiled inputs, executable, raw output, and case order are all checked.
Only the four named existing files and the new identity file may differ.

The 27 compiled mutations all produced their named behavioral failures:
duplicate-sequence, sequence-wrap, binding-order, retired-binding,
participant-binding, context-wire, context-epoch, context-slot,
context-local-binding, context-host, context-source, source-content,
source-recovery, producer-binding, canonical-slot, wire-admission, exact-length,
protocol, roster-wire, roster-conflict, roster-reentry, fanout-owner,
fanout-recipient, registered-cursor, retirement-entry, client-pose, host-pose.
Each mutation reruns all 73 cases and the exact source/compiler contracts.

Transport, accepted connections, clocks, Unity/resources, telemetry, and pose
body/history are explicitly fixture boundaries. Unrelated dispatcher branches
throw in the fixture. These results are not whole-game execution, audibility,
rendered dual-end evidence, or a mechanism denominator.

## Verifier And Shared Controls

- `identity-announcement-span-contract-20261011-034249-195/result.json`,
  SHA256 `9F693BFC140EB92ADDDA138091AE1255B22C4EEE1E03BCF682B44B9C36BC8106`:
  17 verifier checks, two valid profiles and 15 rejected tampered projections.
  Missing dispatch/admission/shape code, duplicate or altered members, extra
  code, offsets/order/source/parser/generated hash corruption are rejected.
  This is verifier-contract evidence, not additional product/native cases.
- `audit-tests-identity-announcement-final-20261011-034549-721`:
  330 tests passed. Compiler-contract tests cover all four explicit historical
  and identity compilation profiles, including cross-profile failures.
- `../../build/heartbeat-pose-20261011-034249-193`:
  92 checks and two compiled mutations passed. The actual heartbeat path still
  accepts its intended 24/28/36/45-byte forms and preserves 2/4-player pose and
  foyer expiry semantics. Identity is a throwing unrelated fixture branch.
- `reliable-identity-identity-announcement-protocol129-20261011-034249-273-20261011-034249-338/result.json`,
  SHA256 `F6D2F000CF1DEDC1634830FF54056A0ABB0A25A774E780F6CD577BC180956E83`:
  explicit expected protocol 129, compile/test exit 0, 245 checks passed.
- `reliable-identity-identity-announcement-wrong-protocol128-20261011-034249-287-20261011-034249-350/result.json`,
  SHA256 `3E03B34B6FF44A8CBD4FA9120B39969D6809325F82113114D6227777AB9DE8FC`:
  explicit wrong protocol 128, compile exit 0, test exit 1, only
  `protocol-expected` failed. All 14 source/fixture/runner input descriptors
  match the positive run exactly. Default expected protocol remains 125.
- `player-shot-lease-identity-final-20261011-034957-447`: all 61 shot cases pass.
- `../../build/player-shot-allocations-20261011-035112-020`:
  54 checks / 11 compiled mutations passed; 2,000 iterations / 40,000 records
  measured zero warm allocation bytes, shot objects, and frame objects.
- `../../build/player-shot-render-20261011-035112-001`:
  18 checks / 10 compiled mutations passed; 2,000 frames / 40,000 rendered
  shots measured zero warm managed container allocation bytes.

Earlier failed projections, compile attempts, reentry counterexamples, and
shared-suite failures are preserved. In particular, the old host relay's
collection-modified exception remains in its original before run; subsequent
fixtures record that exception as a named failed case without hiding it.

## Whole Build And Compile-Only Preflight

`build-identity-announcement-reentry-20261011-032138-838/result.json`,
SHA256 `102883B23D13A21528AFC2107D76764321A05E7B66C6C79108BB0CDA081E871A`:
all 283 current product sources compiled against the 17 genuine EtG/BepInEx
references. The independent review verifies the complete source set, response
file, compiler, references, log, and DLL, and retains a new whole-source freeze.

DLL: 3,674,624 bytes,
SHA256 `78FF848F7DD70D94E70F6BA49E6B49089B6F9FC57CCD70A3694FA0B3309871FB`.

Current-DLL preflight:
`../../build/real-play-20261011-034549-755/result.json`,
SHA256 `7592711B0BB318D5681C93BB28BD01CACE6C305D0619183E0ECCBC2C04F11A09`.
Status `COMPILE_ONLY`, launched 0, no failure, no ports/links/processes.
Readonly save audit: zero changed/missing/added/metadata changes or failures.
All five formal-file hashes are unchanged, including installed product DLL
SHA256 `81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.

This is not evidence of native first-write isolation, write history, ACL/ADS,
registry isolation, or gameplay success. The unconditional Analytics
first-native-write launch blocker remains in force.

## Protection And Open Work

`protection-identity-announcement-20261011-034549-708.json`,
SHA256 `2F329B88D6BC5AC8D433E9EE2811EE2720C48B4CD43907CEC4A64803F7641993`:
27,275 checked, 67 editable changes, 104 unresolved baseline violations.
The 12 changed formal path/before/after triples exactly match
`v46-protection-drift-20261010-210442-460/protection-check.json`; the other
92 are the historical missing paths. The historical missing-path decision
does not authorize the 12 formal changes. No exceptions were expanded and
the failed V46 audit was not re-finalized.

Unchanged publication identities:

- `matrix-v45.json`:
  `0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6`.
- `../../tools/sync_implementation_progress.json`:
  `33C88FC1382AE28F2AFEE022651F4AECDD6850940C65B2F085DCC25222B5E875`.

This candidate does not close identity/session synchronization as a whole:
SlotAssign/AcceptWireSession freshness, complete periodic producer scheduling,
production queue age/budgets, native reconnect/rollback, and the full supported
transport/platform workflows still require evidence. The 10-fault requirement
is not replaced by these 73 cases. Disordering, conflicting duplicates, source
sequence wrap, owner loss/replacement, epoch/wire transitions, and recovery
admission have bounded offline counterexamples; loss recovery is only a later
valid-announcement fixture. Native expiry, sustained budgets, pool reuse, and
full recovery schedules remain unproven.

Player-shot send pressure/queued age/ID exhaustion and native pooling, shrine
transactions, recovery side effects, companion/hovering resources, authored
audio/VFX, complete semantic inventory joins, and all eight synchronization
groups remain open. Terminal mechanism count remains zero; the independent
semantic denominator is still unknown. No static count or offline test total
has been substituted for full-goal completion.
