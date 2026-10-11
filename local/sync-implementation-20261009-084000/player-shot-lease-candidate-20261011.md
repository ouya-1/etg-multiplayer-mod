# PlayerShot Owner/Floor Lease Candidate: Offline, Not Published

Status as of 2026-10-11: PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE for the
owner/floor retirement changes described here. The published checkpoint remains
V45. This is part of the unpublished next-checkpoint candidate, not an accepted
V46, a complete PlayerShots implementation, or a closed synchronization group.

## Product Change

Protocol 127 becomes 128 because PlayerShot frame/end headers now carry the
origin binding and floor in a 20-byte header. Both messages are floor-scoped.
Old and new wire layouts are not compatible. The host validates the accepted
connection, recovery state, outer/inner origin and floor, canonicalizes the
seat, and preserves the originating binding when relaying.

The new `src/EtgMultiplayerPlayerShotLease.cs` follows the existing owner-lease
pattern. A lease binds the exact peer object, origin binding, wire session,
epoch, floor, seat, role, current host and a managed lifetime token. Render and
consumer operations require the exact registered lease and shot instance.
Roster removal and connection-origin release retire only the departing owner.
Old end tombstones cannot poison a new seat occupant or floor.

Retirement detaches all old shot entries before native destruction callbacks.
Roster and origin state are detached before callbacks can create replacements.
Admission preserves its original context across retirement callbacks. Frame and
end batches stop after lease retirement. Relay snapshots recipients and checks
their exact current identity before each send. Pending local ends retain the
lease under which they were collected instead of being retagged after a
frame-send callback changes the floor.

Five existing product sources changed: `EtgMultiplayerPlayerShots.cs`,
`EtgMultiplayerMod.cs`, `EtgMultiplayerProtocol.cs`,
`EtgMultiplayerIdentity.cs` and `EtgMultiplayerSession.cs`. One product source was
added. All 282 sources match the isolated real-API build below. The earlier
281-source freeze remains intact in `player-shot-lease-before-20261011-0119/src`.
This candidate does not change native damage, health, AI or physics settings.

## Evidence

Paths are relative to this implementation ledger unless prefixed by `../../`,
which resolves within `multiplayer_mod`.

| Evidence | Result |
| --- | --- |
| `player-shot-lease-proof-before-20261011-021630-230/result.json` | protocol 127; compile 0; 61 cases; 45 failures; expected-failure wrapper passed |
| `player-shot-lease-proof-after-20261011-021733-650/result.json` | protocol 128; compile 0; same 61 ordered cases; 0 failures |
| `player-shot-lease-review-20261011-022658-227/result.json` | independent input/build/projection review; 24 compiled mutants detected |
| `player-shot-span-contract-20261011-022945-937/result.json` | 2 valid projections and 10 deliberately corrupted projections checked |
| `build-player-shot-lease-retire-20261011-021733-750/result.json` | all 282 product sources compile against 17 actual game/BepInEx references |
| `audit-tests-player-shot-lease-final-20261011-022946-312` | 329 shared audit tests passed |
| `../../build/player-shot-allocations-20261011-023115-849` | 54 checks and 11 compiled mutants; 2,000 iterations/40,000 records measured zero allocated bytes and new shot/frame objects |
| `../../build/player-shot-render-20261011-023115-875` | 18 checks and 10 compiled mutants; warm allocation control preserved |
| `../../build/next-round/send-boundary-20261011-023741-256` | 6 shared send-boundary cases passed |
| `reliable-identity-player-shot-lease-protocol128-20261011-024109-580/result.json` | 245 shared receiver, blank/death caller, lifecycle and R2 checks passed |
| `reliable-identity-player-shot-lease-wrong-protocol125-20261011-024109-590/result.json` | same 14 input identities; only `protocol-expected` fails; compile 0/test 1 |

The complete generated PlayerShot projection is independently reconstructed
from 98 exact ordered Roslyn entries, not accepted by a minimum-count check.
Those entries include 88 product members, six dispatch statements and four
shot dispatch arms. The unrelated dispatcher arms, clocks, resource lookup,
Unity objects and transport are explicit fixture boundaries. The protocol and
reliable stream are actual compiled product sources. This is not native Unity,
Harmony, socket/Steam delivery, resource rendering, FPS or GC-stall evidence.

The review checks exact ordered compiler arguments, the environment-derived
compiler path, compiler/input/executable hashes, parser DLL identities,
verbatim UTF-16 source spans, complete generated text, identical case order and
the current full-source build. Eight compiler-contract unit tests and the
12 projection-contract checks exercise corruptions separately; their counts
are verifier checks, not additional player-visible mechanisms.

Compiled mutants: `relay-origin`, `registered-lease`, `context-lifetime`,
`context-wire`, `context-epoch`, `context-floor`, `context-owner`,
`context-binding`, `context-recovery`, `context-host`, `admitted-origin`,
`retired-end-latch`, `retire-before-detach`, `stale-render-retirement`,
`origin-retirement`, `roster-retirement`, `frame-batch-lease`,
`end-batch-lease`, `send-after-retirement`, `live-fanout`, `fanout-identity`,
`end-retag`, `admission-retag` and `clear-lifetime`.

The failed initial independent review
`player-shot-lease-review-20261011-022315-085` is retained. Its final-consumer
return mutant did not change observable behavior because remaining relay gates
still rejected retirement. It was replaced by actual per-record lease-gate
mutants with demonstrated state corruption; no assertion was relaxed.
All earlier failed product, allocation, render and protocol-control outputs
are also retained.

The shared reliable-identity fixture previously pinned historical protocol 125.
`tests/test_reliable_identity.ps1` now accepts explicit `-ExpectedProtocol 128`
while retaining default 125 for historical runs. It does not derive the expected
version from the source under test. The paired wrong-version run above proves
the version assertion still rejects a mismatch.

SHA256 identities:

- Independent review result:
  `62433DDCF36F77C7DD202085279CCACE92473EBFD4350F38BD107F17B3DD8AF7`.
- Projection-contract result:
  `082604CF132D24B38EBA5772B09140D232962EA3B62F7A4925ED688064D2E565`.
- Before result:
  `F1365AF50487FB622EFD6562D19DE7D8882625A7086B41DCD3E983674B430D05`.
- After result:
  `6552C9E5EAB111A724AD9EE86B0F9C8C8E9BB6A3F1B789AC421A38F74DA9BF13`.
- Full-source build result:
  `90D4E4101583D45451854CAE492FAB5A5949625EC880D85786B5BA19D8937404`.
- Product DLL, 3,671,040 bytes:
  `7F6AD80D3ADCF0408F40131D382E10C90F0658B0C45D44F92392C90944036126`.
- Shared protocol-128 result:
  `7381B2BBFE70DE1972111494A2C73F017B3781EEAA3E2436D7F9E97A6947FB66`.
- Wrong-version control result:
  `C1E0587070C646D8A149F206A7304C5E042C1CABA0B2B32AC3143A6173C89D1D`.

## Compile-Only And Protection

After verifying all 282 current sources and the DLL against the build manifest,
the following command was run from the project root:

```powershell
.\tests\run_real_play_probe.ps1 -ProductPath local\sync-implementation-20261009-084000\build-player-shot-lease-retire-20261011-021733-750\EtgMultiplayerMod.dll -PrimaryDisplay
```

`../../build/real-play-20261011-023653-212/result.json` reports COMPILE_ONLY,
launched 0, no failure, no allocated ports and no allowed save changes. The
product hash matches the DLL above. Result SHA256:
`1860E936A8F0282C0FE11BE2A5BFF06787E77F69624BFE9AC77374452BF8CCC5`.
Fixture SHA256:
`9A79CE3C7FEAC3EB9781C15754E1B65AF1185FD15FFC4F76B90722061E60434B`.

Save audit failures, changed, missing, added and metadata-changed entries are
all zero. All five formal file hashes are unchanged across this run. Process
finalization and network cleanup have no processes, links or failures. These
are read-only default-stream, metadata and topology checks, not proof of native
first-write isolation, ACL/alternate-stream/registry safety or write history.
The unconditional native Analytics storage guard remains active.

`protection-player-shot-lease-20261011-023741-333.json` checked 27,275 original
baseline paths: 66 editable changes and 104 violations. Its SHA256 is
`86CEB09E4245F9125FA3F8D64DFC855CAA8FB4ECBA87727FBD71B57555ABE3CF`.
The 12 formal changed path/before-hash/after-hash triples exactly match
`v46-protection-drift-20261010-210442-460/protection-check.json`; the other 92
are the previously identified historical missing paths. Nothing was restored,
adopted or waived. The user's decision about the exact 12 changes is still
required before publication.

Published identities remain unchanged:

- `matrix-v45.json`:
  `0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6`.
- `../../tools/sync_implementation_progress.json`:
  `33C88FC1382AE28F2AFEE022651F4AECDD6850940C65B2F085DCC25222B5E875`.

## Remaining Required Work

| Fault or boundary | Evidence and remaining scope |
| --- | --- |
| Disorder | Duplicate/reordered frames and terminal ends exercised; arbitrary network schedules remain open |
| Loss | Existing TTL control remains; reliable birth/end delivery and recovery under actual loss are not proven |
| Conflicting duplicates | Existing atomic record and descriptor checks retained; full transport conflict schedules remain open |
| Sequence wrap | Existing packet-sequence wrap control passes; local shot-ID exhaustion/reuse remains open |
| Expiry | Render TTL and stale lease retirement checked; queued packet age and native clocks remain open |
| Budget exhaustion | Existing receive capacity/allocation controls pass; reliable producer admission, coalescing and bounded tombstones remain open |
| Pooling | Exact managed shot/peer replacement and callback retirement checked; native projectile/object-pool lifecycle remains open |
| Owner loss | Exact roster/origin retirement and unaffected third-player controls pass offline; complete connection and mesh interactions still need validation |
| Floor change | Producer envelope, inner binding, delayed frame/end rejection and callback floor changes checked offline; actual floor transitions remain open |
| Recovery | Admission and lease recovery gates checked; complete reconnect ordering, shared MsgIdentity rollback and native recovery remain open |

Other required work includes adapting legacy native PlayerShot fixtures that
still construct old headers, examining inherited `SkipDistanceElapsedCheck`
assignments against the native gameplay protection boundary, and validating
actual resource/visual destruction. None is treated as N/A or removed from the
full goal.

The full semantic denominator, eight groups and mechanisms beyond those groups
remain open. Continue recovery transaction atomicity/native rollback, shrine
reservation/debit ordering, companion/orbital/hovering-gun coverage, resource
specific authored audio, native storage isolation and genuine isolated dual-end
acceptance. A new complete integration/protection audit and an accepted formal
checkpoint are still required. This note does not publish a checkpoint.
