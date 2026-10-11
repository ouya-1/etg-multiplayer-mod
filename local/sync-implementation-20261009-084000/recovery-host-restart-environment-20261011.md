# Host Restart And Exact Environment Identity

Status: candidate-only bounded increment. Accepted V45, the published progress
file, and the acceptance matrix are unchanged. Protocol 131 and 287 source
files remain the candidate. This is not publication or full-goal acceptance.
The full player-visible mechanism/effect scope, including all eight groups
and all wider inventory entries, remains open.

## Native Failure And Product Change

`build/real-play-20261011-163004-069` remains FAIL. The original host was
terminated by its registered owner, a replacement host used the native
Continue Host menu, and the preserved client restored its checkpoint once.
The resumed static-object comparison failed:

`HOST-RESTART current native static objects agree after checkpoint recovery`

Both original floor-two lists and the replacement-host list had 641 rows.
The resumed client had 640. The missing row was:

```text
Gungeon_Joe_Trap_004	MinorBreakable	Candle	60.909	189.603
```

The host published a terminal state for the distinct candle at approximately
`(60.6,189.5)`. Its original native object had already disappeared on the
client. `SearchEnvironmentLists` resolved the missing identity to a nearby
live candle and replayed the terminal native operation on that neighbor.

Only `src/EtgMultiplayerEnvironment.cs` changed against the independently
reviewed `hc-rv-20261011-1600/full-source` baseline:

- `FindEnvironmentObject` rejects nonpositive IDs before lookup side effects.
- Cached targets must match both exact identity and requested kind.
- A missing minor-breakable identity never resolves to a nearest neighbor.
  Distance remains diagnostic; frozen authored and kickable identities remain.

No floor-readiness predicate, timeout, same-floor continuation policy, static
object comparison, or native recovery counter was weakened.

## Offline Evidence

- `ei-final-before-20261011-165332-349`: 50 checks, 18 matched counterexamples.
- `ei-final-after-20261011-165332-338`: the same 50 checks, zero failures.
- `ei-rv-20261011-1656`: PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE; nine compiled
  mutants rejected, 20 evidence corruptions and eight span corruptions
  rejected, 21 complete Roslyn members per source projection.
- Review verifies all 287 source files, 17 real API references, compiler,
  response file, whole-build output and the exact single-file change.
- Review result SHA256:
  `42CF5E62E4AE7DAC0EF403DD7FCFB9007D8A13CB434EE1099DE53918F04BF087`.
- Reviewed full-source manifest SHA256:
  `E69F854EAD16B3EF25A20DD311F56ACE28DC1C75D40F682A55F70A97DBE2E849`.
- `build-environment-identity/EtgMultiplayerMod.dll` SHA256:
  `0D08C7B56826540ADCA1CA3D4D3516206FF1F1783B24DFF07936DE2AFEC3ABDE`.

Native containers, scene scanning, kickable binding and transport are explicit
fixtures in this identity suite. These counts are not mechanism counts.
The preliminary `ei-typed-before-20261011-165220-545` and
`ei-typed-after-20261011-165220-600` failures remain: the new fixture initially
assigned hanging objects kind 7, but current product semantics use kind 6 for
both hanging objects and basic traps. The fixture was corrected, not product.

Shared controls:

- `build/environment-terminal-replay-20261011-164812-126`: 41 checks, zero
  failures. The historical fixture now projects its four current column
  dependencies; its unresolved-terminal, supersession and capacity compiled
  mutations were rejected in `164851-619`, `165019-534` and `165047-672`.
- `build/column-20261011-164432-566-None`: 136 checks, zero failures.
- `build/environment-break-completion-eb6e28675a494c9d8b9352b3548d049b`:
  ten checks, zero failures. The original-success mutation was rejected in
  `build/environment-break-completion-cdb8c13192144ae08260d51326f0c975`.
  This fixture projects the actual replay method and column constant;
  column lookup/replay explicitly throws as outside its minor/major scope.
- Preserve both earlier missing-column-dependency compile failures:
  `build/environment-terminal-replay-20261011-164242-411` and
  `build/environment-break-completion-8cf6d81607bf4ab7a04a6cb2346c8c97`.

## Host Restart Probe Corrections

The native probe initially used the nonexistent `HostCheckpoint.layoutHash`
and byte dictionary keys. Actual fields are `layout` and
`Dictionary<int, CheckpointPlayer>`. Its first failure remains
`build/real-play-20261011-161811-200`, with NullReferenceException before any
interruption. The next failure, `build/real-play-20261011-162432-280`, remains
`HOST_RESTART_NUMBER_INVALID floor`: the host owns `hostFloorCounter`, not
the client-only `myFloor`.

The current observer projects exact checkpoint layout, roster and saved-slot
predicates, and uses role-owned floor counters. The contract has 749 checks,
including 24 projected observer cases and three compiled observer mutants.
`probe-host-restart-contract-20261011-165645-168` also revalidated the actual
new native receipts, interruption ownership and frozen checkpoint bytes.
Its result SHA256 is
`2687ED7DA8A5B69E9AC4956ECCFBE408AC06222D64F0A5E063C9C1D1DAAA6314`.
Revalidation does not execute Unity again.

## Fresh Native PASS

Preflight `build/real-play-20261011-164311-401` was COMPILE_ONLY, launched zero
processes. The live run reused its frozen DLL with `-HostRestart -FloorCount 3
-SaveProtectionWaived -PrimaryDisplay -LaunchGame -UserAuthorizedLive`.

`build/real-play-20261011-164432-518` is PASS:

- Original A PID 19668, process `93d57801402844f8ae483bce84ab252f`.
- Preserved B PID 8416, process `b9af7220cbd041349bc1149f505d5e14`,
  unchanged native player instance `-43666`.
- Replacement A PID 16780, process `902ef05eaf014898885692a85252248e`.
- Epoch `108757703 -> 108805296`; wire identity
  `a9269a8964b265373d94b3b3db8b1ca0 -> ab20c172c7fc09274bc7e8abf8b9d937`.
- Frozen checkpoint `550192c10af8405a8d360b9f756482c5`, SHA256
  `14240FF8227780C1154C52C7033840E0FABDC394A25C77D02AF30B1BE85898F6`.
- Both sides restored native player/inventory/continuation exactly once,
  preserved the captured inventory, became input-ready on floor two, and
  completed the ordinary floor-three checks without another restore.
- Admission uses physical `peers`. A validates preserved B against the exact
  participant/process/slot/connection; B combines observed old-peer absence,
  a fresh peer object and namespace with the separately owned host receipt.
  Handle ID 1 may legitimately recur at the same host endpoint.
- Original and resumed floor-two lists all contain 641 byte-identical rows,
  SHA256 `38AAA5BB14C6DBCE9D5D86AC635B786CB9F725228320387AE47A53BCD4BED9B7`.
- Both floor-three lists contain 1010 byte-identical rows, SHA256
  `1C95DC2159D507F50D1B23D6F4F8098A8589A8C1F568871512C1529DA0911977`.
- Product hash is the reviewed DLL above; native fixture SHA256
  `9BAE9BAF2A6129C565A021A1C58429272C3C260496B7568988A03928B797C26C`.
- Native result SHA256:
  `274CDA34099D3FC9481EC7344338E8FAA13C42FAFD353AF7CD3A6531F94CEA0B`.

All four listed native runs retain their original status and raw logs.
All their registered processes were disposed, with zero finalization failures
and five unchanged formal non-save files. Installed plugin SHA256 remains
`81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
The live run records `saveChangesAllowed=true`,
`nativeIsolationVerified=false`. No formal deployment occurred.

## Visual Scope And Remaining Work

OMP terminal `term_4f159c30-26e9-4d8c-be81-9889a2c19758` performed six actual
image reads and two single-image follow-ups, then was archived and closed.
Transcript: `host-restart-native-vision-20261011-164432.json`, SHA256
`54201386E32E07C4185D5AEF11A8BE16086ADB654F5523FC1EFAD66F5E0FE5CE`.
The coordinator did not view images. OMP reported nonblank gameplay and
similar visible room structure in the restored and floor-three pairs.
The menu capture shows a mostly black checkpoint-restoring banner; whether
that transition frame is intended cannot be decided from a static image.
The initially unrendered before image rendered on single-image retry.
Player identity, HUD numeric interpretation, input, audible effects and
complete synchronization are not established by those images.

The native fixture uses controlled entrance placement and direct native floor
transitions, not natural campaign progression. This PASS does not establish
arbitrary mid-floor world-state rollback/convergence, all collision/pooling/
capacity cases, every recovery failure, all ten fault classes per mechanism,
audio correctness, or the full semantic denominator. These remain within the
active full goal. Do not reduce completion to this restart or to V46.
