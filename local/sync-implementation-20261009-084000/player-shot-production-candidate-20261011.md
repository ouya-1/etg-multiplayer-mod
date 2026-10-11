# Player Shot Production Candidate

Status: UNPUBLISHED CANDIDATE, OFFLINE PRODUCT PATHS ONLY.

The accepted checkpoint remains V45, protocol 127, 281 sources. The V46
candidate is protocol 130, 285 sources. The full goal in
`goal-continuation-v45-20261011-002804.txt` remains active. All eight groups
and the wider player-visible scope remain open; the semantic denominator
is unknown and terminal mechanisms remain zero.

Relative paths below are in this ledger unless prefixed with `../../`.
Earlier candidate notes and frozen evidence remain unchanged.

## Product Change

Only `../../src/EtgMultiplayerPlayerShots.cs` changed, with
`../../src/EtgMultiplayerPlayerShotProduction.cs` added, relative to the
verified 284-source shrine delivery freeze. The wire protocol is unchanged.

- Capture and relay feed a bounded producer instead of immediately sending
  each projectile. Limits are 4,096 production entries, 1,024 local reserved
  entries, 128 native captures per 0.05 seconds, 256 scanned entries and
  12 target datagrams per production tick.
- The finite unscaled clock controls budget replenishment. Reentrant calls,
  repeated ticks at the same time and new captures cannot reset that budget.
  Round-robin entry selection and due-target batching prevent a continuously
  updated prefix from starving later shots or peers.
- Local poses coalesce to the latest sample. Relay entries copy accepted
  payloads, retain the original owner/sequence, and use the actual receive
  timestamp. Duplicate packets cannot refresh age; queued poses expire at
  0.75 seconds, including the exact boundary, and reject clock rewind.
- Terminal work retains its capacity reservation until original targets
  accept a send. An unsent terminal is not discarded by the old one-second
  deadline. Accepted terminals repeat for one second; duplicate ends cannot
  restart that window. This is bounded visual delivery, not an application
  ACK or native rendering guarantee.
- IDs do not wrap. Exhaustion rejects new captures until the actual
  wire/epoch/floor/slot/binding namespace changes. Clearing presentation work
  or replacing the local player does not reuse IDs in the same namespace.
- Context and original-audience snapshots fence exact owner, floor, wire,
  local player/participant, transport handle, Peer, generation and binding.
  Callback retirement is checked before accepting SDK completion.
- Client physical host connections and admitted host identities are distinct
  objects in the actual identity producer. Both are captured and checked;
  an unbound physical connection cannot substitute for the admitted identity.
- Invalid initial samples never enter a batch. Invalid live samples become
  terminal-only work. Watch/transport failures are isolated, SDK counters
  advance only on Sent, and detached linked-list entries do not accumulate.

Existing native range overrides were not expanded or removed here. Their
gameplay-protection review remains part of the full goal. Receiver terminal
latches, source-age semantics beyond the local queue, native resource
behavior and all other mechanisms are not declared closed by this change.

## Matched Evidence

- Before: `player-shot-production-matched-before-20261011-075929-858/result.json`,
  74 checks, 57 failures; SHA256
  `9845CAABD2E56DE8EAD5E42C856FF22DD85297C314D5C2ED0EB4C9D2F0459E02`.
  Source is `shrine-delivery-review-20261011-064922-488/full-source`.
- After: `player-shot-production-matched-after-20261011-075929-911/result.json`,
  74 checks, zero failures; SHA256
  `0A4AAED923AB2A43FE43DD15A7D12749A9588597D6355262791A33F878B55395`.
- Independent review:
  `player-shot-production-review-20261011-075957-749/result.json`,
  SHA256 `172DAFBF281E33DB944389A0BF34756FA3850A084AD30EA90F6FECB36A6875CD`.
  Status `PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE`; all 44 compiled mutants
  fail their named intended counterexamples, zero unverified mutations,
  and 15 evidence-corruption checks pass.

Both runs use identical ordered cases, fixture, runner, compiler and four
library inputs. Five complete old product files and six complete new files
are compiled without source projection. Fixture codec revision 241 is
explicitly separate from product protocol 130. Harmony is referenced for
compilation only; neither Harmony nor Unity is executed by this suite.
Native objects, resource database, SDK, clock and identity are substitutes.
Expected-failure wrappers do not turn baseline failures into product passes.
Failed development runs, API mismatch and incomplete reviews are retained.

The same review independently validates these current cross-module controls:

- `player-shot-lease-production-separated-20261011-074139-503`: 61 checks,
  zero failures; exact 99-member source projection.
- `identity-production-integrated-20261011-074822-034`: 80 checks, zero
  failures; exact 142-member projection. Actual roster and identity
  announcements create separate connection/identity objects, feed the actual
  bounded producer, then cross the actual envelope and host dispatch.

The span verifier reconstructs exact generated source and ordered UTF-16
spans, including parser identities. These controls still use explicit
native/SDK substitutes; they are not isolated dual-end gameplay.

## Build And Controls

`build-player-shot-production-review-20261011-074354-622/result.json`,
SHA256 `95B61A00581E575DAAFC4FA6E010A070697EFA3D14409B8122C9370319D2A983`,
compiles all 285 sources against 17 genuine API references. Independent
review verifies the exact source change set, compiler, response, references,
logs, artifact and full-source freeze.

The DLL is 3,705,856 bytes:
`build-player-shot-production-review-20261011-074354-622/EtgMultiplayerMod.dll`,
SHA256 `D8D01CC89FFD37B9C257CC76F7A374F3F7FA003DDEFA936668FB1129F8BCEA24`.

`audit-tests-player-shot-production-20261011-075323-708` passes 330 tests.
Result SHA256
`05D3B42FE83AFAEF3691493E6DFD9943CB534067F7C6F7D1F52CB198A0BEF751`.

Additional current controls:

- `reliable-identity-player-shot-production-lifecycle-20261011-075626-318`:
  explicit expected protocol 130, 245 checks, zero failures.
- `reliable-identity-player-shot-production-wrong129-20261011-075626-382`:
  245 checks, exactly one failure, `protocol-expected`. All 14 input
  descriptors are identical to the positive run and match current bytes.
- `../../build/heartbeat-pose-20261011-075957-837`: 92 product checks pass
  and two compiled mutants are rejected.
- `../../build/player-shot-allocations-20261011-075421-869`: 54 checks,
  11 compiled mutants; 40,000 records over 2,000 iterations report zero
  measured allocation bytes, shots and frames.
- `../../build/player-shot-render-20261011-075421-893`: 18 checks,
  10 compiled mutants; 40,000 rendered shots over 2,000 frames report zero
  measured container-allocation bytes.

Allocation measurements are fixture measurements, not native FPS, GC-stall,
network-throughput or rendering acceptance.

## Preflight And Protection

`../../build/real-play-20261011-075733-000/result.json`,
SHA256 `18A2E4986D4178B379AC543915C7459761AC64D14D18E129FAF9676FDFA0F10D`,
is current-DLL COMPILE_ONLY, launched zero. Strict structured checks verify
zero ports, links, processes and cleanup failures, read-only audits, and five
formal file hashes unchanged before, after and on disk. Save checks cover
70 files and 105 entries with zero changed/missing/added/metadata/failure
entries. This is not native first-write, ACL/ADS/registry or gameplay proof.

`protection-player-shot-production-20261011-075732-976.json`,
SHA256 `78166E4B21C2D4FB42F753274431CA06130B4124C095C7F0C96776B40B5848A6`,
reports 27,275 checked, 69 editable changes and 104 violations. Strict
case-sensitive path/before/after comparison confirms all 104 match the
preceding shrine-delivery protection check. The 12 changed triples exactly
match the original `drift` records in
`v46-protection-drift-20261010-210442-460/protection-check.json`; the other
92 are previously acknowledged historical missing paths.

No formal change was adopted, restored or exempted. No baseline was reset,
failed audit re-finalized, checkpoint published, plugin deployed or game
launched. The formal DLL remains SHA256
`81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
Accepted evidence remains unchanged:

- `matrix-v45.json`:
  `0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6`.
- `../../tools/sync_implementation_progress.json`:
  `33C88FC1382AE28F2AFEE022651F4AECDD6850940C65B2F085DCC25222B5E875`.

## Remaining Work

The same physical-connection versus admitted-identity distinction appears
in shrine leases and requires an executed cross-module regression next.
This is a source finding, not yet a demonstrated shrine failure.

Recovery atomicity and native rollback, companion/orbital/hovering coverage,
Agunim resources, audio pose/RTPC/lifetime/audibility, exact semantic inventory
joins, all applicable ten-fault tests and isolated native dual-end acceptance
remain required. The 12 unconfirmed formal changes and Unity Analytics
first-native-write isolation still block publication/native launch.

Cleanup: resolved project/ledger containment and reparse checks passed, with
no EtG/compiler/Python/dotnet task processes. The standard
`../../tools/sync_implementation.ps1 -Action cleanup -Run <ledger>` completed
successfully: all three cleaners reported `NOTHING_TO_REMOVE`, zero files,
and `STORAGE_CLEANUP_COMPLETE`. No evidence or formal files were deleted.
All 11 hashes in this note were checked against retained files.
