# Bashellisk Death Presentation

Status: observation, sampling, transport and client view candidates implemented;
actual native resource support and native acceptance remain unverified.
The user's golden-snake death feedback is independent of BossRush completion.

## Unused Native Material Slot Candidate (2026-10-08)

Protocol 115's native run `build/real-play-20261008-191941-864` ended FAIL.
Host observation (`A/BepInEx/LogOutput.log:3366`) and client admission
(`B/BepInEx/LogOutput.log:4299`) reported
`Bashellisk catalog material entry unavailable`. Those logs do not identify
a slot; this repair is not proof of the sole cause or of native recovery.

The extended read-only `tools/inspect_bashellisk_material_assets.py
--resource-catalog` follows the authored root, death head VFX, segments,
break VFX, child sprites and their animation collections, matching resource
admission's sprite/animator discovery. Report
`build/bashellisk-material-catalog-assets-20261008-214558-692/assets.json`
contains 27 roots and five collections. Nine input hashes were independently
rechecked without drift. UnityPy 1.25.4 reads serialized assets, not live Unity.

| Collection | Material Slots | Unused Null Slots |
| --- | --- | --- |
| `Boss_Bashellisk_Collection` | 2 | none |
| `Shadow_Collection` | 2 | none |
| `VFX_Enemy_Collection` | 12 | index 11, zero referencing definitions |
| `VFX Collection` | 9 | none |
| `VFX_Explosion_Collection` | 4 | none |

The sparse collection is asset `CAB-c08bb01b886a371577487435434d15c0`,
PathID `2596477428585852717`. All five have `needMaterialInstance=false`
and `hasPlatformData=false`. The shipped
`decompiled/tk2dSpriteCollectionData.cs:392` initialization copies authored
entries into `materialInsts` in this branch, including the unused null.
The catalog previously rejected every null slot, even an unused one.

`BashelliskDeathMaterials.Catalog` now records a vacancy only when both
tables contain actual CLR null and no non-null sprite definition references
that index. Destroyed Unity objects, one-sided nulls, missing definitions,
referenced nulls and shaderless live entries remain invalid. Vacancies still
count toward the 4096-slot bound and must remain CLR null at replay time.
Selecting a vacancy rejects before legacy fallback or view allocation;
the existing live-table identity and per-definition checks remain intact.
Admission errors now include collection name and slot number.

Verification, independently checked against current sources and raw results:

- Initial catalog regression was red: 1061 checks / 32 failures.
  `build/bashellisk-materials-20261008-214558-406` now passes 1064 checks
  and 142 complete mutants; each exits 1, completes all 1064 checks and
  records test failures without unexpected exceptions. Ten source/snapshot
  pairs and seven shipped API assemblies have zero drift. Coverage includes
  sparse admission, selected-hole rejection, destroyed-object distinctions,
  later table changes, capacity accounting and independent peer textures.
- `build/bashellisk-death-visual-20261008-214833-532` passes 100 integration
  checks / 18 complete mutants, diagnostics 31 / 15 complete mutants,
  particle checks 40, legacy visual checks 54 / 17 first-failure mutants,
  and real-API compilation. Thirteen source pairs and ten API assemblies
  have zero drift. Sparse peer cases execute the actual sampler, B9,
  resource resolver and view with engine stand-ins, testing owned materials,
  retirement, terminal cleanup and preflight rejection without allocation.
- Adjacent `build/bashellisk-death-resources-20261008-214833-718` passes
  29 checks / four first-failure mutants; wire run
  `build/bashellisk-death-wire-20261008-214422-202` passes 5608 / 16.

| Current Input | SHA256 |
| --- | --- |
| `src/EtgMultiplayerBashelliskDeathMaterials.cs` | `D26F2397F181D6C614B679FCEDB392A0074C6AD4E126CE2AD7BA1B00B822A15F` |
| `tests/BashelliskDeathMaterialCatalogTests.cs` | `79D61D4C1ED8641E698FF7CDB3E8CA8A517B39457A68DCF5E13465C496EF02FD` |
| `tests/BashelliskDeathMaterialIntegrationTests.cs` | `6F0FA6648076E2762A58530CAADF8BC987E7EA91150744EB090CC314A96524C5` |
| `tests/test_bashellisk_materials.ps1` | `9239C38C91B9B1653E361E938DA04E76D3128EBB081AC14D4B8E836CB9B7970B` |
| `tools/inspect_bashellisk_material_assets.py` | `81B237E27375B33DBEF2ACB80C9087F66EC0382135363E02E3122D7DB3E33874` |

No full build, protocol change, deployment or native run occurred for this
repair. Current build and installed DLL both read
`81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`;
neither includes this source change. The previously observed installed-file
change is not attributed to this turn and was not reverted. The delivered
experimental ZIP is unchanged. Tail-first explosions, body continuity,
resource admission and the complete native death sequence remain open.
Continue the concentrated repair batch before review, freeze and unified
native testing.

## Historical Pooled-Effect Lease Checkpoint (2026-10-08 17:35)

The following build/protocol/formal-file identities describe that checkpoint,
not the current source candidate or the later protocol 115 native outcome.

Native pool retirement/reborrow now revokes the previous death capture's
attached sprite/particle bindings and removes its captured root. The sampler
keeps retired component tombstones, including components encountered again
through an active parent. A later scoped spawn must pass complete binding
validation before readmission and receives fresh wire IDs; retired IDs are
not reused. Ordinary hide/show does not end a lease.

This follows the shipped boundaries, not an activity/age heuristic:

- `decompiled/SpawnManager.cs:274` has two `Despawn` overloads, both ending in
  pool return or `Object.Destroy` (a false return means destruction, not an
  unchanged live lease). Both now have retirement prefixes.
- `decompiled/PathologicalGames/PrefabPool.cs:144` removes the spawned entry,
  adds the despawned entry, broadcasts and deactivates. Its common
  `DespawnInstance(Transform, bool)` prefix also covers FIFO/direct-pool use.
- `decompiled/PathologicalGames/PrefabPool.cs:206` can reuse the identical
  transform. Its `SpawnInstance(Vector3, Quaternion)` postfix revokes any old
  capture before a new scoped `SpawnVFX` can admit it.
- All three shipped `SpawnVFX` overloads are observed. An unrelated spawn
  revokes an old lease even outside the death/pool scope; it cannot readmit it.
  Children already detached before parent retirement retain their independent
  lease until their own retirement. No native destruction, AI or damage is
  invoked by these observers.

Binding registration is staged before mutation. Failure invalidates the
capture without escaping into native gameplay, including logger failure.
Capture disposal clears sampler bindings, tombstones, effects, segments,
pools, actor/head/frame references and resource catalogs. The limits remain
32 captures, eight seconds and 255 lifetime wire identities. The 128-effect
limit counts lifetime spawns, not the shrinking active-root list. Retirement
uses a reusable scratch list and non-capturing pruning, but this is not a
measured performance improvement.

Current evidence, independently checked:

- `build/bashellisk-death-capture-20261008-173512-340`: 22 capture checks,
  66 lease checks and 17 complete mutants. Every mutant exits 1 after all
  66 checks with its expected failure and no unexpected exception. This runs
  actual capture/sampler/B9 code with engine stand-ins, including foreign
  reborrow at position 999, fresh IDs, detached sprite/particle lifetimes,
  nested retirement, cross-capture transfer, failed binding, bounds and cleanup.
  Twelve current input/snapshot pairs have zero drift. The runner always
  executes the complete mutation suite; the temporary development skip
  switch was removed.
- The same run reflects seven exact shipped API contracts, including
  parameter names/types, return types and staticness; both actually loaded
  game/Unity assemblies have unchanged hashes. This does not execute Harmony
  installation or native Unity methods.
- `build/bashellisk-death-visual-20261008-173024-477`: integration 89 / 18
  complete mutants, diagnostics 31 / 15 complete mutants, legacy view
  54 / 17 first-failure mutants and particle checks 40. Thirteen source pairs,
  the runner and ten shipped API assemblies have zero drift.
- `build/bashellisk-death-sampler-20261008-173119-888`: 433 checks / eight
  detected mutants, six unchanged source pairs.
  `build/bashellisk-death-lifecycle-20261008-173119-766`: 13 checks, eleven
  unchanged source pairs. Material/resource/transport evidence from the
  previous checkpoint remains separately qualified below.

| Current Lease Input | SHA256 |
| --- | --- |
| `src/EtgMultiplayerBashelliskDeathCapture.cs` | `1DB6884A6761A25DBD7803FEF480CC3F8B55AAA597630AA9A21D4EB9E3B8FC9F` |
| `src/EtgMultiplayerBashelliskDeathSampler.cs` | `ED67AB7D1527E81FC8078DF545D879170204519922750B4849BB8517A1D983CA` |
| `tests/BashelliskDeathLeaseTests.cs` | `7E8CAC89EEB588CF47D05EC79667482A2ABD11E849DE658F5C76C1D6E762CD9B` |
| `tests/BashelliskDeathLeaseApiTests.cs` | `B8639BB10E968615D3B4E7BBF832B1AE3D82F615E93A7194B6E65402AB74B4EB` |
| `tests/test_bashellisk_death_capture.ps1` | `92B6584A1A0F710A1044DEB32B5C1AC44F1A5D381548AB670A6F8E20186AFE00` |

Full `build_and_run.ps1 -BuildOnly` returned `BUILD-OK NOT-DEPLOYED`.
The current unfrozen `build/EtgMultiplayerMod.dll` has SHA256
`1F2A53D1BEE4C2DB2A56D14BC929B07DDF107D33B8DD9A24A9D5B8E6D9EFD28A`.
The formal plugin remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
Protocol remains 114; `tests/goal-audit.json` still reviews R90, not this
candidate. No coordinated freeze, deployment or native run occurred.

Next: batch review, coordinated protocol bump/freeze and the existing unified
native run. Actual Harmony execution, resource/shader admission, detached
effect fidelity and tail-first death presentation are unverified. R90's
flags25/overrideMatch0 and the user's visual failure remain open; this lease
fix is not retrospective proof of that native failure's cause.

## Runtime Material Checkpoint (2026-10-08 17:04)

Historical checkpoint before the lease changes above. Capture/sampler/runner
hashes and the then-open lease work below describe that checkpoint.

The catalog is now connected to the actual capture, sampler, resolver, view
and transport lifecycle. Host capture resolves the authored enemy resource
prefab instead of admitting the live actor's overrides. `CaptureMaterial`
supplies owned value descriptors to actual sampled sprite parts; capture
bindings do not create or own Unity materials. Supported-schema capture
failures cannot silently fall back to the legacy representation.

On the client, resource/material preflight happens before allocating the
frame's views. Each part has its own material binding, released on removal,
material-id/collection/kind replacement, failure, terminal frame or disposal.
The view uses `OVERRIDE_MATERIAL_COMPLEX` and reapplies the descriptor after
sprite setup. Native `tk2dSprite.UpdateMaterial` in SIMPLE mode writes the
bound material's texture; COMPLEX avoids that write. The test depth setter's
additional material write is deliberately adversarial, not a claim that the
shipped depth setter performs that write.

Unsupported authored schemas can only use the existing exact legacy path.
Override materials are cloned for the view; capture also checks the exact
non-override instance material and sorting-layer identity. Legacy playback
restores the authored sorting layer. New negative tests reproduced three
failures in `build/bashellisk-death-visual-20261008-165125-180`
(`BASHELLISK-INTEGRATION checks=89 failures=3`) before those guards and
sorting-layer replay were repaired.

Evidence independently checked against sources at that checkpoint:

- `build/bashellisk-death-visual-20261008-165258-722`: integration 89 checks /
  18 complete mutants, diagnostics 31 / 15 complete mutants, legacy view
  54 checks / 17 first-failure mutants, and particle checks 40. Integration
  uses separate host/client platform/material tables through the actual
  sampler, B9 encode/assembly, resources and view. It covers all three shader
  schemas, HDR, local texture ownership, sorting, shader changes, rebinding,
  borrowed-material immutability, atomic rejection and cleanup. All 18
  integration mutants exit 1 with all 89 checks and the expected failure;
  diagnostic mutants similarly complete all 31 checks.
- That visual run has 13 unchanged input/snapshot pairs, a matching runner
  snapshot, and 10 unchanged shipped API assemblies. Its real API compilation
  is not native Unity execution.
- `build/bashellisk-death-transport-20261008-165258-799`: 49 checks / 10
  detected mutants, 10 unchanged source/snapshot pairs (six harness plus four
  real-API sources), a matching runner and 10 unchanged API assemblies.
  Catalog cleanup is checked on end, departure, world replacement, draw
  failure, reset, deadline, session end and view-constructor failure. This
  legacy harness stops at the first failed assertion in each mutant; it does
  not complete all 49 checks for every mutant.
- `build/bashellisk-materials-20261008-164334-374`: 1021 checks / 130 complete
  mutants, 10 unchanged input/snapshot pairs and seven unchanged shipped API
  assemblies. Shared material stubs were extracted for the integration suite;
  this supersedes the nine-input catalog test snapshot below.
- Adjacent resource checks: `build/bashellisk-death-resources-20261008-165258-906`,
  29 checks / four detected mutants. Sampler checks:
  `build/bashellisk-death-sampler-20261008-163602-254`, 433 / eight.
  `tests/test_bashellisk_death_capture.ps1` also passes 20 checks, including
  authored prefab selection, callback wiring and owner cleanup. This last
  script reports console results only, without a frozen evidence directory,
  mutation suite or real Harmony/native execution.
- Joint transport/resource/view lifecycle:
  `build/bashellisk-death-lifecycle-20261008-170439-123`, 13 checks and 11
  unchanged input/snapshot pairs. The preceding run at
  `build/bashellisk-death-lifecycle-20261008-170323-459` failed compilation
  because this older runner omitted the new material module and shared stubs.
  Adding those two compilation inputs restored the existing assertions;
  no product guard or assertion was removed.

| Material Checkpoint Input | SHA256 |
| --- | --- |
| `src/EtgMultiplayerBashelliskDeathCapture.cs` | `B9227B77B9DB7D9B73809B93CD7E9019017F5707CEC3947A299AB21A0C4B9693` |
| `src/EtgMultiplayerBashelliskDeathResources.cs` | `EAD6EA3C26F467CE89C5D167AE74016A485AA342557CCF9AEF78D8EA7D7D68B5` |
| `src/EtgMultiplayerBashelliskDeathSampler.cs` | `6785B7F152ACA693CB741FC4DC8506097CC44AFED2247B918721A54D8A6C8F8D` |
| `src/EtgMultiplayerBashelliskDeathVisual.cs` | `638095756D6C7FF1D177B639AB68D91326540DA9480F53888E52FCE070B7A7A4` |
| `src/EtgMultiplayerBashelliskDeathTransport.cs` | `964EA97B1A2F25582794DACC0E61A1E75E7A94331CD42EE661A7CA22744EB731` |
| `tests/BashelliskDeathMaterialIntegrationTests.cs` | `C4991B5202C2F8E26B052B0CF2672618942CAE977F9A083618E5EE7D496C6507` |
| `tests/test_bashellisk_death_capture.ps1` | `FFFC890F470B18895FECAE3E1A80489F9BAE02EAB59D41952812D787AE8132F1` |
| `tests/test_bashellisk_death_lifecycle.ps1` | `D4BEE011BDC59F170DAC51A9DA57ABB828C4680F85F2D807EF58E40572880B74` |

At that checkpoint, next: repair pooled-effect lease provenance before the batch review/freeze;
then verify actual native collection/shader admission and tail-first death
presentation in the unified run. Retaining an object reference does not prove
that a pooled object still belongs to this death sequence. R90's
flags25/overrideMatch0 and the user's visual failure remain open.

Subsequent `build_and_run.ps1 -BuildOnly` completed with
`BUILD-OK NOT-DEPLOYED`. That checkpoint's unfrozen product
`build/EtgMultiplayerMod.dll` SHA256:
`A9C85CAF71246728D10FA343D0BAC92C661DC432C9AE58DECA0BD535F57602F8`.
This is compilation evidence only, not an immutable reviewed batch.
Protocol remains 114 and must be bumped before the next coordinated freeze.
`tests/goal-audit.json` still identifies the reviewed R90 product
`3440FA6A18481703143C103189FADCBDBF7472962556BBA513B1E94D771F2B92`;
it was not changed to authorize this candidate. No freeze, deployment or
native run occurred here.
Formal plugin SHA256 is still
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
Pi was not started; the user's next permitted retry remains local 19:00.

## Material Catalog Checkpoint (Historical, 16:21)

The following records the catalog-only stage before the runtime integration
above; its source hashes and pending implementation list are historical.

`BashelliskDeathMaterials.Catalog` now pins the caller's already-admitted
collection references, initialized platform references, and complete authored /
instance material table snapshots. It is not a resource-admission mechanism:
callers must supply the exact authored enemy/effect collections, not live actor
overrides or collections inferred from received keys. Runtime wiring is still
absent in the sampler, resources, capture owner and view.

The catalog bounds construction to 1024 collections and 4096 total material
slots. Repeated declarations of the same source reference are idempotent;
different source references with the same stable key are rejected. A real
UTF-16 FNV collision is covered: `catalog-1316568374-1798516979` and
`catalog-1263840282-484935364` both map to `2310369018`.

Host capture looks up the exact admitted source reference, validates the pinned
table and definition, and returns the pinned collection key / material index
only after successful material capture. Failure leaves caller state unchanged
and outputs zero identities. Renaming an already-admitted object does not
replace its pinned identity. Unknown material schemas cannot use this
descriptor; they remain rejected, not an automatic legacy fallback.

Client `Valid` preflights the local table, definition and shader/texture binding.
`CreateBinding` returns a separate manager for each view, with deferred owned
material creation. Capture bindings never own view materials. Disposing one
view cannot destroy another view or an authored material; disposing the catalog
invalidates catalog operations without taking ownership of existing views.
The eventual view owner must still dispose those views on every lifetime exit.
These are engine-substitute object checks, not native allocation measurements.

Evidence: `build/bashellisk-materials-20261008-162137-196`, 1021 checks /
130 complete mutants and real shipped-API compile. Independent result and
manifest readback found nine unchanged source/snapshot pairs, seven unchanged
assemblies, and every mutant exiting 1 with all 1021 checks completed and the
expected failure. New coverage includes independent peer catalogs through
actual B9 encode/assemble/decode and owned material application, HDR and both
outline shaders, per-part ownership, atomic rejection, same-name / hash
collisions, table and shader drift, disposed/dead resources, unsupported
schemas, and individual / cumulative capacity boundaries. Thirteen new
mutants target catalog identity, capacities, snapshots, all-slot validation,
preflight, output identities and per-part ownership.

Intermediate runs exposed a test helper arity error, an uncaught exception
when a null-definition guard was mutated, and an old textual mutant matching
`sprite.spriteId` instead of the intended local `spriteId` condition.
The helper call, negative-test exception accounting, and mutation anchor were
corrected; exceptions are failures, not accepted negative cases. No runtime
guard was weakened.

| Input | SHA256 |
| --- | --- |
| `src/EtgMultiplayerBashelliskDeathMaterials.cs` | `3B49A37CC6079CA6DFABFCC84B5A19CCC8F68E15D7336BE201419C04077A9B5B` |
| `tests/BashelliskDeathMaterialsTests.cs` | `1A560AE85D1D3ED231835009056F7FAEC1152FDCFB9A8469FD78ECFC60692A72` |
| `tests/BashelliskDeathMaterialCatalogTests.cs` | `1687A625DD87116359CA2E48988D14FA7B21417810E352873D14A451F2136053` |
| `tests/test_bashellisk_materials.ps1` | `D530995874D16DC26C0B91B7350CAC231A15D436CC26E1C1DF39703390A30304` |

Next required implementation: create catalogs from immutable authored resource
admission (the current capture path constructs resources from the live actor);
populate sprite `Part.Material` during actual sampling; preflight all incoming
resources/materials before publication; apply per-view owned materials after
native sprite setup with the correct override mode; and integrate disposal
with replacement, errors, terminal frames, room/world changes and expiry.
Pooled-effect lease provenance and native outline/resource fidelity remain
separate open requirements. This checkpoint does not fix native R90
flags25/overrideMatch0, prove tail-first death animation, or close any goal.
No full build, protocol bump, freeze, deployment or native execution occurred.
Formal plugin SHA256 remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
Pi was not started; the next batch remains restricted to local 19:00 or later.

## B9 Material Frames And Conflict Barrier

The standalone descriptor is now carried by optional `Part.Material`.
Header size remains 20. Format 0 retains 80-byte records, 14 per packet;
format 1 uses 240-byte records (80 + 160), four per packet. Any material-bearing
part selects format 1 for the whole frame. Absent descriptors have canonical
zero padding; particles cannot carry a material. Reserved fields, exact sizes,
finite values, material schemas and all-or-nothing encode checks remain strict.
This is a candidate wire extension, not completed native material integration.

`build/bashellisk-materials-20261008-144241-818` previously passed 864 checks /
112 complete mutants. It added actual frame boundaries 0/1/4/5/14/15/255,
reverse chunk order, mixed authored/particle/clipped parts, independent peer
bindings, malformed fields, raw float bits, ingress ownership and terminal
nonresurrection. It supersedes the descriptor-only 633-check stage below.

Independent Pi review
[pi-bashellisk-integration-review-20261008.md](pi-bashellisk-integration-review-20261008.md)
found that a contradictory duplicate was ignored, allowing A0, B0, B1 to
publish a hybrid frame. The coordinator reproduced values -2/37 with unchanged
baseline source. New tests against the old assembler failed 7 of 903 checks in
`build/bashellisk-materials-20261008-153347-488`.

The assembler now compares same-slot bytes exactly. Identical retransmissions
are idempotent; valid contradictory metadata/content discards pending storage
and retains a rejected-sequence barrier. Only a strictly newer sequence can
recover, including wraparound. Malformed packets and foreign owners do not
poison a valid pending frame. Existing owned ingress, complete-frame publication,
stale/loss handling and terminal nonresurrection remain unchanged.

Final evidence: `build/bashellisk-materials-20261008-153743-823`, 905 checks /
117 complete mutants, real shipped-API compile. Independent readback verified
eight source/snapshot pairs and seven assemblies unchanged, every mutant exit 1,
all 905 checks completed and nonzero expected failures. Five new mutants target
content conflicts, sequence barriers, newer recovery, metadata conflicts and
identical retransmission. An intermediate 903-check run caught the barrier
mutant through metadata assertions but not its intended duplicate assertion;
two explicit complete-frame replay checks were added, without weakening guards.
Adjacent `build/bashellisk-death-wire-20261008-153626-424` passed 5608 checks /
16 mutants.

SHA256 for the conflict-only checkpoint (the test runner has since changed):

| Input | SHA256 |
| --- | --- |
| `src/EtgMultiplayerBashelliskDeathWire.cs` | `BD01B1E934C04BE819DE1A2D51B3CB1BED6AD7C9215135676D270D7C093BE8DE` |
| `tests/BashelliskDeathMaterialWireTests.cs` | `18C79F49EF6DA92D35E0B97FC9BF87C3A9C43366C8F4F68EB10135E800820792` |
| `tests/test_bashellisk_materials.ps1` | `F4D824C495A43C8F19FD69B46F48ACF42B175DC9782C13EA3987BE1DEEABF029` |

Still open: actual sampler population, exact client material/resource binding,
owned view materials, outline admission, pooled-effect lifetime provenance and
native paired evidence. No full product build, protocol bump, freeze, deployment
or game execution occurred. R90's flags25/overrideMatch0 failure is not closed
or retrospectively attributed to this boundary defect. The older review
manifest records its pre-fix source, not this candidate.

## R90 Material State Candidate

R90 remains a native failure. In
`build/real-play-20261008-110002-970/B/BepInEx/LogOutput.log:3751`,
sequence 3, part 0, collection `EBACB6DA`, sprite 21, flags 25 had five live
resource candidates but `overrideMatch=0`. The log did not identify the host
shader, material properties or whether this part was an outline. Native
`HealthHaver` creates runtime material clones, changes `_OverrideColor` and
brightness-clamp keywords. `SpriteOutlineManager` creates separate override
sprites. Neither fact retrospectively identifies that rejected part.

Read-only inspection:
`build/bashellisk-material-assets-20261008-134234-232/assets.json`, from
`tools/inspect_bashellisk_material_assets.py`, UnityPy 1.25.4, nine unchanged
asset inputs. The collection is path 2925365054886261231 in
`CAB-42ab63df5f6567654c12f066d52a9200`. Its materials -3377270077671028439
and 1422482938527397843 use `Brave/LitCutoutUber`, shader 5508484369724970488
in `CAB-c08bb01b886a371577487435434d15c0`; emissive parameters and keywords
differ. `resources.assets` contains `tk2d/SpriteOutlineCutout` at 114 and
`Brave/Internal/SinglePassOutline` at 137. Core assets also contain a separate
LitCutoutUber shader; the module compares actual admitted shader references,
not names when sampling. Initial inspector attempts failed on an unrelated
default-resource script and a core MonoBehaviour without its type tree; the
collection lookup now targets its known bundle and still requires one result.

New standalone `src/EtgMultiplayerBashelliskDeathMaterials.cs` captures the
three known shader schemas, ten lit float properties, tint/outline/emissive
colors (including the native saved `_EmissiveColor` uniform), texture
scale/offset, outline atlas vector, keyword set and render queue. Textures must
match the caller's authored material. It rejects unsupported shader references,
textures, keywords, conflicting keyword pairs, invalid bindings and nonfinite
values. Failed capture leaves the destination unchanged. Apply uses an owned
Material copy, replaces the full keyword set, retains full float color range,
reuses unchanged keyword arrays, and disposes only that copy on failure/end.
No native enemy, renderer, AI, physics or death method is instantiated.

`tests/test_bashellisk_materials.ps1`:
`build/bashellisk-materials-20261008-135027-166` passed 75 checks / 38 complete
mutants and real shipped-API compilation. Independent audit verified three
source/snapshot pairs and seven assembly hashes unchanged, all mutants normal
exit 1 with all 75 checks and expected failures. Tests cover hit clones,
both outlines, transitions, HDR/signed-zero/subnormal values, binding
replacement/destruction, null authored palette, invalid states, atomic capture,
owned cleanup and reuse. An earlier 69-check mutation attempt exited abnormally
after removing validation; the fixture now counts such exceptions as failed
rejection and continues all cases. The prior 69/37 run is superseded.
Adjacent resource tests at
`build/bashellisk-death-resources-20261008-135027-244` passed 29 checks and the
existing four mutation guards.

### Exact Collection Material Binding

The same module now contains `SpriteBinding`, which requires a collection
already admitted by the enemy resource resolver. It binds the selected
`materialId`, original collection, initialized platform collection, authored
material and `materialInsts` entry. A sprite definition must retain that exact
table index and both material references. Matching names, shared atlas textures
and renderer instance IDs are not substitutes for the table identity.
The inner material capture uses the initialized instance because native
`tk2dSpriteCollectionData.Init` can load a platform atlas that differs from the
serialized material. Collection replacement, table/definition drift, destroyed
references, invalid indices and Physics2D box definitions fail validation.
Animation frames may reuse the same admitted entry; runtime hit/outline clones
still require the known shader and texture schema. This adds no renderer or
native gameplay component and leaves the existing B9 rejection guards intact.

`build/bashellisk-materials-20261008-140535-062` passed 137 checks / 61 complete
mutants and shipped-API compilation. Independent audit verified three
source/snapshot pairs and seven assembly hashes unchanged, every mutant normal
exit 1 with all 137 checks, and no unexpected exception logs. Cases distinguish
two same-name/same-atlas entries, original versus platform collections, platform
atlas replacement, outline-to-lit transitions, definition changes, animation
reuse, maximum index 65535, oversized tables, disposal and invalid identities.
The preceding `sprite-selected-table` mutation run stopped on a null wrong slot
in the maximum-index fixture. That wrong slot now contains a different valid
material so the mutation fails identity assertions and completes all checks;
no product guard or assertion was removed. Adjacent resource tests at
`build/bashellisk-death-resources-20261008-140407-331` passed 29 checks and the
existing four mutation guards.

### Material Descriptor Codec

The existing `BashelliskDeathWire` now contains a Unity-independent,
160-byte material descriptor helper, with adapters in
`BashelliskDeathMaterials`. Its 24-byte header preserves material-table index,
known shader kind, layer, sorting layer/order, render queue, keywords and
ignore-tilt state. The remaining 34 floats preserve main/palette transforms,
atlas vector, ten scalar slots and three RGBA colors without quantization.
Unused slots and reserved bytes are validated, as are known kinds, keyword
sets/conflicts, rendering ranges and finite floats. Reads validate the whole
slice before allocating; writes validate before modifying the destination;
invalid adapter input leaves the destination state unchanged.
Little-endian integer/float helpers use the existing explicit-layout bit
pattern rather than allocating a temporary byte array per field. This is
not a native allocation or frame-time measurement.

`build/bashellisk-materials-20261008-143156-903` passed 633 checks / 112
complete mutants and shipped-API compilation. Independent audit verified
eight source/snapshot pairs and seven assembly hashes unchanged, all mutants
normal exit 1 with all 633 checks and no unexpected exception logs.
Cases include all three material styles, independent peer collection
bindings through capture/encode/decode/owned apply, a literal little-endian
header, full float bits, every truncation, invalid offsets/headers/reserved
bytes, all 34 nonfinite slots, canonical padding and atomic rejection.
These are actual modules in engine stand-ins, not native GPU execution.
An earlier unknown-kind mutant survived because other invalid fields masked
the missing kind guard; that fixture now isolates kind with otherwise valid
fields. A later keyword-pair mutant failed compilation by removing a
single-statement loop body; it now replaces only the condition with false.
Neither failure was accepted as a passing mutation test. Adjacent existing
B9 wire checks at `build/bashellisk-death-wire-20261008-142902-641` passed
5608 checks and 16 legacy mutation guards.

The B9 packet remains Header20/Record80/PerPacket14. This helper is not
referenced by `Part`, `Encode`, the assembler or the live sampler/view;
no material state is sent yet and no protocol revision changed.

This material module and descriptor are NOT yet called by the B9 sampler/resolver/view. They do not
admit an enemy, independently establish collection identity across peers, transmit
material state, capture renderer property blocks or establish GPU equivalence.
The existing resolver still cannot disambiguate shared head/body collections
with different layers/sorting, nor resolve runtime outlines from the existing
descriptor. These require exact source/style identity, rendering metadata and
wire integration with a reviewed protocol change; removing override or
ambiguity guards is not a solution. No full product build, freeze, deployment
or game run followed this candidate. Full 83/16/67 status is unchanged.

## R87 Native Admission Failure

The completed run `build/real-play-20261007-203248-829` reproduced the user's
missing tail-first death presentation. Its B `realplay.log` records the
Bashellisk replica with `ParentRoom=none` while both physical and transform
room are BashelliskRoom01 (including lines 11231 through 13895). Received B9
traffic alone did not prove that a view was admitted.

The frozen `TryBeginBashelliskDeathView` rejected a null native `ParentRoom`.
The new candidate requires the exact actor in `enemyStates` and resolves
the room from that state's authoritative coordinates before removal. It
rejects missing state, a different actor instance, invalid cells, and
unresolved rooms before allocating or hiding a replica. A stale native
room cannot override the authoritative room.

`build/bashellisk-death-transport-20261007-212117-944` passed 40 actual-source
checks, eight compiled mutants, and compilation against the shipped game
and Unity APIs. Tests include unregistered replicas, actor replacement,
terminal-before/after-frame ordering, room departure, world replacement,
late packets, and fallback preservation. This is not Unity execution.

The adjacent actual transport/resource/view fixture also passed 13 checks
at `build/bashellisk-death-lifecycle-20261007-212602-578`, including admission
of an unregistered replica, segment replacement, terminal disposal and room
departure. The visual suite passed 54 checks and 17 compiled mutants plus
real API compilation at `build/bashellisk-death-visual-20261007-212602-761`.

This candidate is newer than the R87 product and has not been fully built,
frozen, or natively verified. Complete tail-to-head explosion timing and
body-motion smoothness remain open; correcting admission is not their
acceptance evidence.

## Current R87 Review State

Earlier worker conclusions below are historical and were not release approval.
In particular, prefab-reference matching, per-frame particle IDs, invisible
particle flags, sprite-only finite validation, disabled native killers,
Play-plus-Simulate timing and flat particle rotation were rejected and repaired.

The actual head effect is `VFX_Ring_Explosion_001`, PathID
`5243546660362736755`, with particle child `vfx_explosion_subsidiary_001`,
PathID `4077537402361582844`. Read-only shipped-asset inspection found the
child's native `ParticleKiller.deparent=0`, local rotation quaternion
`(1,0,0,0)`, local position `(0,0,3)` and unit scale. Other same-name effects
are not interchangeable. The parent animator can detach children later.

The native SpawnVFX observation now binds its exact prefab/instance pair by
authored child indices and names. The sampler retains those bound instances
after detach and uses stable per-instance identities across hundreds of frames.
It sends visible particle parts, full world position/rotation/scale, native
age and raw uint seed. Unknown renderers and malformed poses still fail closed.

B9 now has a 20-byte header, 80-byte records, 14 records per chunk and the
existing 255-part limit. Particle X/Y rotation and Z scale occupy offsets
52..60; non-particles require that extension to be zero. Only the raw uint seed
is exempt from finite-float validation. This incompatible candidate still
requires the batch's coordinated global protocol bump before use.

The exact head effect also contains `scorch`, PathID `1566857367362033828`,
which is a `tk2dClippedSprite`, not a plain sprite. Kind2 now carries its four
native clipping bounds at offsets64..76. The client creates only a fresh
clipped sprite with no box collider, TileSpriteClipper or DecalObject.
The observed effect's detached sprites remain sampled after native reparenting.
Bounds, kind replacement, collider rejection and detached updates are covered
by the actual sampler/codec/view path. Latest wire evidence is
`build/bashellisk-death-wire-20261007-192234-652` (5608 checks/16 mutants);
view `build/bashellisk-death-visual-20261007-192626-847` (54/17, real API
compile); resources `build/bashellisk-death-resources-20261007-192653-183`
(29/4). These are candidates, not native visual acceptance.

The view resolves only exact authored pure particle resources, clones beneath
an inactive parent, removes the admitted native killer before activation and
never runs client AI or explosion gameplay. Its allowlist is Transform,
ParticleSystem, ParticleSystemRenderer and ParticleKiller, not arbitrary
behaviours. The clone has neutral local transform; the staging object receives
the complete sampled world transform. Simulation stays paused and advances
only from authoritative age. Newer-frame age rollback or changed seed restarts
a pooled effect; zero is a valid seed. Failure and terminal paths destroy owned
objects without modifying the native source or resource.

Latest focused evidence, all offline:

- `build/bashellisk-death-wire-20261007-191158-860`: 4725 checks, 12 mutants.
- `build/bashellisk-death-sampler-20261007-191158-910`: 433 checks, eight mutants.
- `build/bashellisk-death-visual-20261007-191158-911`: 46 checks, 12 mutants,
  including actual sampler -> wire -> view visibility and full orientation.
  The seven product source files also compile against shipped Unity APIs.
- `build/bashellisk-death-resources-20261007-190756-519`: 25 checks, three mutants.
- `build/bashellisk-death-transport-20261007-191232-686`: 32 checks.
- Capture16, lifecycle10 and native-contract12 checks also passed. The last
  contract test executes a decompiled iterator with stand-ins, not Unity.

No full product build, reviewed-hash update, freeze, deployment or native visual
acceptance follows from these results. Native pooled resources, materials,
particle equivalence and the complete body/death/disappearance sequence still
require the unified paired run. The following sections retain earlier stages.

## Integrated Lifecycle Gate

`build/bashellisk-death-lifecycle-20261007-155732-389`: ten checks compile the
actual transport, codec, resource resolver and visual renderer together against
engine stand-ins. Neither resources nor view are replaced by dummy classes in
this gate. Early packets alone cannot draw; gameplay-terminal provenance admits
the view; actual head/tail sprite creation, authored-pool effect replacement,
stale-frame rejection, terminal/room cleanup, untouched prefab resources, and
whole-view failure on an undeclared collection are checked.
This does not execute native capture/Harmony, native networking, serialized
game resources or a GPU. Product source/DLL was not changed by this gate.

## Observation Candidate

`src/EtgMultiplayerBashelliskDeathCapture.cs` observes the actual death iterator
with the existing scoped iterator and sampling wrappers. It retains the owner
before gameplay removal, actual segment references and exact native prefab/
spawn result pairs. Observation is host/session/floor/generation bounded:
32 owners, head plus at most32 body parts, 128 effect references, eight seconds.
Expired records and world-reset records release references without destroying
native objects. No packets or client presentation are produced yet.

The native VFX complex calls the four-argument SpawnVFX overload. Its pool's
Vector3 SpawnAtPosition is scoped to the head/body death pools, not arbitrary
VFX in the death iterator (which also damages pickups). Nested unrelated pools
clear observation until the outer pool resumes. Prefix/finalizer preserve the
native exception and restore scope; observer/logger failure cannot escape.
Actual effects need downstream pose/material/resource sampling before sending.

`tests/test_bashellisk_death_capture.ps1`: 15 checks executing all three actual
source files with engine/Harmony stand-ins, including enemy zero, owner removal,
exact spawn identity, native yields, nested pools, exception restoration,
deadline, duplicate capture, reset, host/client guard and failing observer/logger.
`tests/test_bashellisk_native_death.ps1`: original12 checks passed again.
BuildOnly passed NOT-DEPLOYED, candidate
`A787147D1AFA3C0AB302CCA81D398B0EC050E1204A07658A1CEE8E48CDE2D157`.
Formal plugin remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
Protocol110 unchanged; no native hook installation or GPU execution was tested.
The reviewed-product audit deliberately remains at the previous candidate.

## Current Evidence

- `decompiled/BashelliskDeathController.cs:25` is the actual `OnDeathCR`.
  It stops the head AI, damages every available pickup, plays `die`, then walks
  `head.Body.Last` through `Previous`. Each body emits its own
  `majorBreakable.breakVfx` and is destroyed. The head emits `HeadVfx`.
  Intervals start at 0.3 seconds and multiply by 0.9; finalization follows.
- `src/EtgMultiplayerMod.cs:3563` drops all replica body parts synchronously
  upon the gameplay terminal, before evaluating streamed presentation retention.
  `src/EtgMultiplayerReplicaParts.cs:255` destroys all those sprites/hitboxes.
  Tombstones and removal from `enemyStates` then prevent ordinary body packets
  from maintaining the death sequence.
- `src/EtgMultiplayerBossDeath.cs:32` does not classify Bashellisk as a manual
  presentation. Adding only that classification would still lose the parts
  first, and invoking the native coroutine would execute pickup damage.
- `src/EtgMultiplayerBossChildren.cs:67` admits only the Dragun death/map pair
  to streamed retirement. This is a useful lifetime pattern, not existing
  Bashellisk support: its child hierarchy map does not represent the separate
  dynamically grown segment instances.
- R85 OMP body-presence/explosion differences remain diagnostic image evidence
  with timestamp limitations documented in that review. No coordinator image
  viewing or new visual acceptance occurred.

## Native Contract Test

`tests/test_bashellisk_native_death.ps1` extracts and executes the decompiled
iterator against engine stand-ins. Twelve checks passed: factory laziness,
tail/near/head order, exact native intervals, stopped AI, pickup damage,
finalization and repeated completion. The engine/VFX implementations are
stand-ins; this neither tests the product replay nor proves GPU output.
No source algorithm is rewritten into a substitute test implementation.

## Repair Boundaries

### Lifecycle Integration Candidate

`HandleEnemyRemove` now tries the Bashellisk-specific view after the existing
silent-retire branch and ordinary body-part removal, before generic death
presentation. Only an actual identified replica with native head controller
and room can authorize the resource catalogue. Early B9 snapshots alone cannot
hide a live actor. Accepted terminal provenance disables replica collision,
hides/destroys the ordinary actor, and leaves gameplay removal unchanged.
Resources are loaded from the declared native prefab, never replaying client
death AI/damage. Admission failure returns to the existing visual fallback.

The transport tick now applies complete frames and disposes the view on explicit
end, first-packet deadline, room departure, world replacement, session loss,
reset or draw failure. End-before-terminal does not create a stale view.
The initial deadline is not extended. Closed slots remain until world reset.

`build/bashellisk-death-transport-20261007-155134-272`: 32 checks executing the
actual lifecycle/transport methods with fake renderer/resources/engine; this is
NOT an integrated native rendering test.
`build/boss-children-retirement-20261007-154758-355`: adjacent lifetime59 and
retirement32 checks plus mutation suite passed.
`build/companion-admission-20261007-155023-769`: 310 checks/22 mutants passed.
Its first run failed compile because its extracted removal method needed a new
test-only view stub; the stub records death-effect entry, preserving the silent
retire assertion rather than bypassing it.

BuildOnly passed NOT-DEPLOYED, candidate
`61798F8855A4359414E283CC26973DB5B361A72311E1690C143FC6A8DB5A39A5`,
protocol111; formal plugin unchanged. No fresh freeze or native run.
Real serialized resource ambiguity, unsupported non-sprite/material effects,
unseen-spawn recovery and dense native paired acceptance remain unverified.
Older "not wired" notes below describe earlier stages, not current code.

### Pure Sprite Drawing Candidate

`EtgMultiplayerBashelliskDeathVisual.cs` adds an owner-bound, disposable
view. It validates all resources before applying a complete frame, creates
only bare tk2dSprite objects, applies native poses/scales/material/flags/depth,
and removes absent parts. Empty active frames can resume; explicit terminal,
Dispose or draw failure clears owned objects and prevents reopening.
It never instantiates authored AI/VFX prefabs or alters resource objects.

`build/bashellisk-death-visual-20261007-153703-843`: 16 checks/four compiled
mutants passed with engine stand-ins; no Unity renderer/GPU execution.
Adjacent resource resolver18 checks/three mutants passed at
`build/bashellisk-death-resources-20261007-153549-205`.
BuildOnly passed NOT-DEPLOYED; candidate
`33B765CC87E1F9ED736EA2A4671477C9945B53846CBB99BEDF23460EE2DA9AAF`,
protocol111. Formal plugin remains unchanged.

The view is not yet called from the game loop. Native prefab/resource
disambiguation, packet-before/after-gameplay-terminal ownership, no overlapping
ordinary sprites, room/world/reset/deadline cleanup and native paired evidence
remain required. This does not close the user's death-animation feedback.

### Native Resource Admission Candidate

`EtgMultiplayerBashelliskDeathResources.cs` reads only the provided native
Bashellisk prefab, segment prefabs, head VFX pool, segment break VFX pools and
their animation collections. It never instantiates those gameplay prefabs.
Resolution checks collection/frame identity, override material, layer, sorting
and tilt-depth ambiguity, and rejects sprite definitions that create a 2D box
collider. Missing/ambiguous resources have no generic-explosion fallback.
The 1024-entry cap fails explicitly rather than silently truncating.

`build/bashellisk-death-resources-20261007-153020-814`: 18 stand-in checks and
three compiled mutants passed. These exercise declared head/segment effects,
animation collections, missing/ambiguous identity, override materials and
collider rejection; they do not inspect the real serialized asset inventory.
Native-reference BuildOnly passed, NOT-DEPLOYED, product
`618DD526FC50B4334893D147BBE93E5DC43E2B7493DCC02D0A8AD647423F33FF`,
protocol111; formal plugin remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

The resolver is not yet called by a drawing path. Current sprite packets
cannot distinguish multiple authored materials with otherwise identical
collection/frame/override identity; rejection keeps that gap explicit.
Actual resource disambiguation, client drawing, ownership through gameplay
terminal, room/world/reset/deadline cleanup and native paired verification
remain required. No freeze, reviewed-hash update or visual closure.

### Transport Candidate

B9 is now admitted through the world payload list, validated client dispatch
and the audited State/UnreliableNoDelay policy. Capture ticks sample/publish
at most20Hz; native iterator observations remain read-only. Revision111
replaces110 for this candidate. The receiver stores complete frames only,
with at most32 owner slots per world and a nonrenewable eight-second lifetime
from first admitted packet. Terminal/expired owner slots cannot reopen until
the existing reset clears the cache. No client render objects are created yet.

`build/bashellisk-death-transport-20261007-151518-427`: 16 checks execute actual
transport methods with stand-in broadcast/engine/capture objects, including
authority/session guards, atomic assembly, duplicates, fixed expiry, terminal,
loading and capacity. This is not native network or world-envelope injection.
Capture15 checks passed with publication/reset stubs; wire3932 checks/seven
mutants passed at `build/bashellisk-death-wire-20261007-151518-990`.
BuildOnly passed, NOT-DEPLOYED, product
`17AC99F59A80577E63AB9D0FEAD4FEFECC7D1E97DDC57EBD6A2A56CBE49AFAA9`.
Formal plugin remains unchanged. Reviewed audit hash remains older pending
complete integration/review; no new freeze or native run.
Earlier no-transport/protocol110 statements below describe historical stages.
Room admission289 checks and full mutation/wiring suite passed on revision111
at `build/room-admission-20261007-151558-882`; its exact revision pin is111.
Goal audit128 checks/83 IDs/16 closures passed after these updates.

### Sprite Frame Contract Candidate

Current sampling update: `EtgMultiplayerBashelliskDeathSampler.cs` now samples
the captured head/segment roots and exact spawned effect instances after native
iterator steps and on subsequent capture ticks. Stable managed-reference sprite
identities survive traversal reorder; duplicate roots do not duplicate parts.
The sampler copies native sprite identity, pose, scale, flags and color. Native
completion alone does not end the stream: active roots, even with temporarily
disabled renderers, retain it. Explicit terminal remains terminal thereafter.
Active non-sprite renderers, missing resources, invalid poses and capacity
overflow are rejected, not silently called complete visual coverage.

`build/bashellisk-death-sampler-20261007-150710-935`: 14 checks/two mutants,
including the premature hidden-renderer terminal counterexample. The adjacent
capture test passed15 checks; its sampler is a stand-in, so it does not prove
native end-to-end sampling. No Unity renderer or native coroutine was executed.
BuildOnly passed NOT-DEPLOYED; current candidate
`4F2FC6686F79BC11BF065F5C227F67DCDFDABC63804EDC81F5A8C45E27E6412E`.
Formal plugin hash below remains unchanged. Transmission and client rendering
are still missing; protocol110 and the older reviewed-product audit remain.
Earlier statements below that sampling is absent describe the wire-only stage.

`EtgMultiplayerBashelliskDeathWire.cs` adds an independent B9 frame format:
20-byte header, 52-byte sprite record, 21 records/chunk, at most255 records.
Each sprite has a stable ushort identity, collection/sprite identity, flags,
world pose, transform/sprite scale, height and byte RGBA. Complete frames alone
replace prior parts. An explicit empty terminal differs from an empty active
frame; an assembler is bound to one enemy (including0 and65535) and never
reopens after terminal. World/session scoping must still be provided externally.
Inputs are cloned at assembly, sequences ordered across wrap, duplicates
rejected across chunks, malformed/reserved/nonfinite values rejected.

`build/bashellisk-death-wire-20261007-145727-596`: 3932 offline assertions
(mostly exhaustive count/chunk boundaries) and seven compiled mutants passed.
The first mutation run could not print the CLR unhandled exception; the test
entry now catches and prints the exact failure message, without changing checks.
BuildOnly passed, NOT-DEPLOYED, product
`29EE7A63DFA7E1784DF9EFF3B2D6BF171AFEEFA583ED00ADFBDE0EC6344DE319`.
Formal plugin remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

This codec is not wired to sampling, transport or client rendering.
It does not represent arbitrary particle systems or custom material state;
resource admission and the actual native effect inventory still need evidence.
Protocol remains110 while B9 is unused. No network/Unity/GPU acceptance,
no new freeze, and no change to the reviewed-product audit hash are claimed.

Keep the gameplay terminal immediate, but give head/segment visuals a separate
bounded retirement lifetime. Observe native coroutine steps and exact VFX
resources/spawned instances, retaining floor and owner identity across yields.
The existing scoped-native-iterator pattern can carry observation context.
Do not run native death AI/damage on the client, infer explosions merely from
body-count reductions, or replace authored VFX with generic explosions.
Out-of-order terminal/pose/effect packets, duplicate delivery, missing resources,
owner zero, room departure, world reset and deadline cleanup need matching tests.
Only a complete implementation followed by normal native paired evidence can
close the user's feedback. No new frozen candidate or live run was made here.

### R87 Native Particle Death Effect Representation

The R86 rejection `Bashellisk non-sprite renderer is not represented` is fixed
without narrowing acceptance. The unrepresented renderer was identified from the
shipped bundles (read-only UnityPy parse, no game launch) as the
`ParticleSystemRenderer` on child `vfx_explosion_subsidiary_001` of the native
head death VFX prefab `VFX_Ring_Explosion_001` (`BashelliskDeathController.
HeadVfx`, orphaned). It is genuine native presentation, not a collider, and it
lives on no body/head sprite prefab.

The B9 death stream now carries a part kind. The wire record's reserved byte at
`+3` is the discriminator (`KindSprite=0`, `KindParticle=1`); the record size and
header are unchanged. A particle part carries the namespaced effect key
`particle/<name>` and zero sprite fields (enforced by `Valid`). The resolver
declares authored pure-visual particle roots (whitelisted component names, no
`SpeculativeRigidbody`) and exposes them by key. The sampler represents a
renderer as a particle **only by instance identity** against the declared list,
never by a broad type test, and still throws for every undeclared enabled+active
renderer (named message for a particle renderer). The view instantiates the
exact declared prefab under an inactive staging object, disables all child
colliders, then activates it; only the pose is driven from the wire and the
effect owns its particles/materials/lifetime.

This is presentation only: no client AI, damage, rewards or explosion gameplay.
The B9 record change means the **global ProtocolVersion must be raised by the
coordinator**; this worker did not edit `WireProtocol.Revision`.

Harnesses (offline, engine stand-ins, no Unity/GPU execution):
`BASHELLISK-DEATH-WIRE PASS` 3936 checks/7 mutants
(`build/bashellisk-death-wire-20261007-180300-335`);
`BASHELLISK-SAMPLER PASS` 19 checks/2 mutants
(`build/bashellisk-death-sampler-20261007-180301-980`);
`BASHELLISK-RESOURCES PASS` 22 checks/3 mutants
(`build/bashellisk-death-resources-20261007-180402-267`);
`BASHELLISK-VISUAL PASS` 25 checks/4 mutants
(`build/bashellisk-death-visual-20261007-180611-699`);
`BASHELLISK-LIFECYCLE PASS` 10 checks and `BASHELLISK-CAPTURE PASS` 15 checks.
Each particle check fails if the particle representation is dropped.

Remaining native limits: no live end-to-end run in this revision; the client
effect's visual equivalence to the authority effect is not byte-compared; no
freeze, reviewed-hash update, BuildOnly candidate or deploy was performed. See
`docs/r87-bashellisk-worker.md`.


### R87 Particle Representation — Review Repairs

Coordinator review `msg_67d023e3a829` (P1) and `msg_9ae018a1de24` (gates)
required repairs to the representation above before settlement. Applied:

- **Inactive construction.** `InstantiateEffect` now builds the effect under an
  inactive staging parent (`Object.Instantiate(prefab, staging.transform)`), so
  the clone is born inactive and no authored `Awake`/`OnEnable` can run before
  setup; only then are colliders disabled and the object activated. A disabled
  collider is *not* treated as purity.
- **Authoritative host age + seed; seek not restart.** The particle record carries
  `Age` (host seconds) and a deterministic `Seed` in the two floats previously
  reserved for sprite scale (disambiguated by the kind byte; a particle part's
  sprite id must be zero and age non-negative). The client seeds once, seats the
  effect with `Simulate(age, true, true)` then `Play()`, and on later frames only
  advances when the wire age is greater (`Simulate(delta, true, false)`); equal or
  older frames never restart or reseed.
- **Resource-kind identity.** Effects are keyed by `(id, resolved authored
  prefab, kind)`; re-binding an id to a different authored effect resource
  replaces the live effect rather than silently reusing it.
- **All-component purity allowlist.** `ParticlePrefabSafe` now walks every
  `Component` and permits only `Transform`, `ParticleSystem`,
  `ParticleSystemRenderer` and whitelisted MonoBehaviours (tk2d sprite/animation
  types or the exact names `ParticleKiller`, `TimedObjectKiller`,
  `ObjectHeightController`, `EmissionSettings`); a `Light`, another renderer, any
  collider or a rigidbody makes the node **not a pure visual**. This matches the
  bundle-verified composition of `vfx_explosion_subsidiary_001`
  (`Transform`+`ParticleSystem`+`ParticleSystemRenderer`+`ParticleKiller`). The
  gameplay-bearing `VFX_Ring_Explosion_001` **root** (which has
  `ExplosionRadiusDefiner` and an `ExplosionDebrisLauncher` child) is never
  instantiated.

Updated harness results: `BASHELLISK-DEATH-WIRE PASS` 3939/7 mutants;
`BASHELLISK-SAMPLER PASS` 20/2; `BASHELLISK-RESOURCES PASS` 23/3;
`BASHELLISK-VISUAL PASS` 34/4; `BASHELLISK-LIFECYCLE PASS` 10;
`BASHELLISK-CAPTURE PASS` 15. New negative checks: unknown part kind, legacy
sprite record, particle-with-sprite-frame, particle negative age, collider-bearing
particle refused, no-restart on same/older frame, seek on advancing age, and
resource-kind rebind replacement. See `docs/r87-bashellisk-worker.md`.


### R87 Particle Representation — Second Review Repair Pass

A further review pass (dispatch `ctx_28651a9d27b2`) tightened the repairs above:

- **Raw uint seed, no float reinterpretation.** `Part.Seed` is now `uint` and the
  wire writes it with `BitConverter.GetBytes(uint)` at `+40` (the byte formerly
  carrying `SpriteScaleY` for particles). The finite-pose validation loop over
  `+12..+44` now runs **only for `KindSprite`**, so legal seeds whose float bit
  patterns are NaN (`0x7FC00000`, `0xFFFFFFFF`, …) survive exactly; the wire test
  round-trips `{0, 1, 0xFFFFFFFF, 0x7FC00000, 0x7F800000, 0xFFC00000}`.
- **Paused seek, no double-aging.** The clone is readied with
  `main.playOnAwake = false` and `useAutoRandomSeed = false`, then
  `Stop(true)`/`Clear(true)`. On first sight (or a wire-seed change)
  `Seat()` sets `randomSeed`, `Simulate(age, true, true)` and **`Pause(true)`**,
  so the client never advances its own clock on top of the host timeline; later
  frames only `Simulate(delta, true, false)` when the wire age is greater. This
  replaced the earlier `Play()` + float-seed design.
- **Renderer sorting + native killers disabled.** `sortingOrder` is applied to
  the `ParticleSystemRenderer` (not the `ParticleSystem`, which has no such
  property), and while the clone is still inactive every non-tk2d `MonoBehaviour`
  (including the shipped `ParticleKiller`/`TimedObjectKiller`) is disabled so the
  client copy cannot self-destruct on the authority's clock.
- **API-compat negatives.** New tests refuse a bare `ParticleSystemRenderer` with
  no sibling `ParticleSystem` and a particle node carrying an un-allowlisted
  `MonoBehaviour`.

The whole `src/` tree also **compiles with 0 errors / 0 deprecations** against
the real `EtG_Data/Managed` assemblies (scratch output
`build/bashellisk-realcompile-20261007/B9RealCompile.dll`; no shared DLL, no
deploy), confirming the `randomSeed` (uint), `ParticleSystemRenderer.sortingOrder`,
`Simulate/Stop/Clear/Pause` and `MainModule.playOnAwake` APIs exist on the
shipped Unity version.

Updated harness results: `BASHELLISK-DEATH-WIRE PASS` 3951/7 mutants;
`BASHELLISK-SAMPLER PASS` 20/2; `BASHELLISK-RESOURCES PASS` 25/3;
`BASHELLISK-VISUAL PASS` 36/4; `BASHELLISK-LIFECYCLE PASS` 10;
`BASHELLISK-CAPTURE PASS` 15. No freeze, reviewed-hash update, BuildOnly
candidate or deploy was performed; native acceptance is still not claimed. See
`docs/r87-bashellisk-worker.md`.
