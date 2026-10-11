# Pi Bashellisk Integration Review - 2026-10-08

Read-only review, consolidated by the coordinator from six numbered messages.
Paths below are relative to `G:/SteamLibrary/steamapps/common/Enter the Gungeon`.
Reviewed source was rehashed unchanged at 15:13:08 +08:00.

- Run: `run_ede7bd5829cd`.
- Task: `task_8a5263d0a7f3`; dispatch: `ctx_86aa0f9f3ab2`.
- Worker: `term_3f18891b-e4df-400f-b199-82182e7f9181`, Pi configured model.
- Reports: `msg_309fc2d791f3`, `msg_c8c3e88f44a5`, `msg_ff1c47b24cb5`,
  `msg_959163435093`, `msg_6d40eada4ed9`, `msg_67533b8bcdac`.
- Accepted completion: `msg_55ae2be39a07`, outcome `succeeded` for REVIEW ONLY.
  Dispatch subsequently released; the user-owned Pi terminal was not touched.
- Worker changed no files. Coordinator persisted this report with `apply_patch`.
  No product/test edits, build, protocol change, deployment, image inspection,
  game launch, save changes or native acceptance occurred in this review.

## 1. Findings And Retained Failure

### F1 - Blocker: Descriptor Framing Exists, Live Integration Does Not

`multiplayer_mod/src/EtgMultiplayerBashelliskDeathWire.cs:17` already defines
MaterialFormat 1, a 160-byte descriptor and 240-byte part records, four per packet.
However, `multiplayer_mod/src/EtgMultiplayerBashelliskDeathSampler.cs:118` never
sets `Part.Material`, `multiplayer_mod/src/EtgMultiplayerBashelliskDeathResources.cs:219`
does not resolve it, and
`multiplayer_mod/src/EtgMultiplayerBashelliskDeathVisual.cs:126` does not apply it.
The live path still emits legacy records. The resolver at line 239 still requires
`source.usesOverrideMaterial == ((part.Flags & 16) != 0)`.
The view uses authored layer/order/ignoreTilt, and omits sortingLayerID.
Simply sending a descriptor would not change that behavior.

Keep R90 FAIL at
`multiplayer_mod/build/real-play-20261008-110002-970/B/BepInEx/LogOutput.log:3751`:
enemy 1, sequence 3, index 0, parts 34; part 0, kind 0, collection `EBACB6DA`,
sprite 21, flags 25, candidates 5, live 5, kindMatch 5, overrideMatch 0,
definitionMatch 0. Candidates include head layer 28/order 0 and body layer 22/order 2,
all override 0. Removing the override filter would substitute ambiguity or an
incorrect candidate for this failure. The log does not identify the host shader;
an outline diagnosis is not established.

### F2 - P1: Contradictory Fragments Can Publish A Hybrid Frame

`multiplayer_mod/src/EtgMultiplayerBashelliskDeathWire.cs:337` ignores inconsistent
format/total/chunk metadata, and line 338 ignores an occupied slot without byte
comparison or sequence quarantine. A0, conflicting B0 with the same owner,
sequence and shape, then B1 publishes A/B state at line 371.
Existing baseline reproduction: part 0 material value -2 from A, part 4 value 37
from B. A total-5/total-6 contradiction also leaves the sequence publishable.
The coordinator independently reproduced the hybrid against unchanged source.

Fix distinction: identical immutable retransmission is idempotent; conflicting
header/slot content quarantines that pending sequence until a strictly newer one.
Do not advance the applied watermark on quarantine or let later fragments revive
the contradicted sequence. Wrong-owner rejection must remain isolated.
Existing ingress cloning at line 339 is correct and passed the mutation-after-
acceptance control. This bug is not established as the cause of R90's failure.

### F3 - P2: Borrowed Material Is Passed To A Native Mutating Path

`multiplayer_mod/src/EtgMultiplayerBashelliskDeathVisual.cs:128` sets
usesOverrideMaterial, borrows `resource.Source.renderer.sharedMaterial`, then calls
SetSprite. Native `multiplayer_mod/decompiled/tk2dBaseSprite.cs:128` maps the fresh
true flag to SIMPLE. `multiplayer_mod/decompiled/tk2dSprite.cs:305` changes the
bound shared material's mainTexture and optionally emissive properties;
`multiplayer_mod/decompiled/tk2dClippedSprite.cs:264` changes its texture too.
Different definition atlases can therefore mutate the source and other users.
Current inspected boss materials share an atlas: texture divergence was NOT
demonstrated in R90. This is a confirmed source path with conditional visual impact.

Owned descriptor materials need explicit COMPLEX override and complete
post-build application. A legacy SIMPLE override also needs an owned clone.
`multiplayer_mod/tests/BashelliskDeathResourcesTests.cs:148` currently models
plain fields/simple SetSprite, not the native mutation.

### F4 - P2: Retained Effect References Lack Pool-Lease Provenance

`multiplayer_mod/src/EtgMultiplayerBashelliskDeathSampler.cs:34` retains effect
sprites, line 69 retains particle instances, and line 84 adds retained references
as roots. `multiplayer_mod/src/EtgMultiplayerBashelliskDeathCapture.cs:156` ignores
out-of-scope SpawnVFX while line 193 retains the original instance root.
Native `multiplayer_mod/decompiled/SpawnManager.cs:274` and line 417, plus
`multiplayer_mod/decompiled/PathologicalGames/PrefabPool.cs:144` and line 206,
establish deactivation and same-object reuse.

Worker's unchanged-sampler fixture probe registered an effect once, deactivated
it, then reactivated the same reference at x999 without RegisterEffect: old part
id 1 was emitted visible at x999. This models stale reference retention, not a
native R90 occurrence and not proof every hide/show is a new lease.
Track actual observed despawn/rescope/generation; preserve independently detached
children until their own lease ends. Particle age rollback is not owner provenance.

## 2. Descriptor Assessment And Host-To-Client Design

Existing useful foundations, not native rendering proof:

- `multiplayer_mod/src/EtgMultiplayerBashelliskDeathMaterials.cs:38` binds
  `admitted.inst`, exact serialized/initialized material-table entries and
  definition materialId/material/materialInst, validating platform/table identity
  on use and rejecting Physics2D box definitions. Native collection initialization
  at `multiplayer_mod/decompiled/tk2dSpriteCollectionData.cs:392` can use
  platform-loaded textures; serialized material identity alone is insufficient.
- `multiplayer_mod/src/EtgMultiplayerBashelliskDeathMaterials.cs:115` uses admitted
  local shader references and exact main/palette textures, rejects unsupported or
  conflicting keywords, captures into scratch before copying and preserves finite
  HDR/negative material floats separately from sprite Color32.
- `multiplayer_mod/src/EtgMultiplayerBashelliskDeathMaterials.cs:157` owns a clone
  and restores shader/textures/transforms/scalars/colors/queue/full keywords;
  line 232 deep-copies independent wire values. Wire validation at
  `multiplayer_mod/src/EtgMultiplayerBashelliskDeathWire.cs:31` bounds layer 0..31,
  signed-16-bit sort order, queue -1..5000, kinds/masks, finite values and zero
  unused fields/padding, with atomic descriptor read/write.

### A. Immutable Authored Admission

Build an enemy-authorized catalogue from the actual prefab and declared effect/
animation collections on the Unity thread. Map each collision-checked collection
key to an exact local collection, definition and material-table slot. Keep live
pool scope/provenance separate. Current construction from the live actor at
`multiplayer_mod/src/EtgMultiplayerBashelliskDeathCapture.cs:90` must not elevate
a runtime hit/outline material into authored admission.

### B. Sample Actual Per-Part State

At `multiplayer_mod/src/EtgMultiplayerBashelliskDeathSampler.cs:94`, obtain admitted
collection/definition/materialId, call SpriteBinding.Capture(actualSprite, scratch),
and assign fresh ToWire state with actual layer, sortingLayerID, sortingOrder and
ignoresTiltworldDepth. Retain `renderer.enabled && activeInHierarchy` visibility
at line 112; hidden sprites still need updated descriptors for reappearance.
Read sharedMaterial, never the allocating renderer.material getter.
Scratch reuse is safe only because ToWire deep-copies each part/frame.
Host-only bindings need no owned material allocation.

Descriptor-supported non-override Lit sprites can still need runtime state.
Unsupported shaders/textures must fail with bounded identity diagnostics, not
silently drop the descriptor. Null remains only for genuinely represented exact
authored paths; the inspected boss schema is not blanket admission for every VFX.

### C. Resolve Exact Local Tables

Keep legacy null-material override/layer/ambiguity/collider rejection in
`multiplayer_mod/src/EtgMultiplayerBashelliskDeathResources.cs:219`. A separate
descriptor branch verifies the authorized collection, definition and MaterialId
against the initialized table and creates a SpriteBinding. It must neither require
authored override=true nor select whichever candidate shares an atlas.

Material.Kind selects admitted local shader references. Acquire exact native
outline shaders once during catalogue setup, then enforce reference equality.
Transport collection key/definition index/material-table index/kind/values, never
instance IDs, cross-peer pointers or name-based material/texture/shader admission.

Native `multiplayer_mod/decompiled/SpriteOutlineManager.cs:143` and line 177
construct outlines from the target collection/frame and texture; line 133 maps
layer 22 to 21; line 353 derives single-pass _AtlasData from scale/flipped texture.
`multiplayer_mod/decompiled/HealthHaver.cs:1102` creates runtime flash overrides
and BRIGHTNESS_CLAMP changes. These support capturing actual state, not permissive
name matching or a claim that the failing R90 part was an outline.

## 3. Owned View, Atomicity, Lifecycle And Compatibility

### D. Part-Local Ownership

Replace the sprite-only ownership at
`multiplayer_mod/src/EtgMultiplayerBashelliskDeathVisual.cs:11` with slots owning
sprite, exact binding and material manager. Share immutable catalogue metadata,
never SpriteBinding.Owned across part IDs: simultaneous body/flash/outline states
can differ despite the same materialId. Reuse compatible clones; explicitly
replace on collection/materialId, sprite/clipped kind or generation changes.
Unexpected admitted-table mutation remains rejection.

Initialize bare native-required tk2d components disabled. Bind the owned clone via
sharedMaterial and explicitly set `OVERRIDE_MATERIAL_COMPLEX`; host flag16=false
must not reset a descriptor-backed view to NONE. SetSprite, clip, scale/flips,
perpendicular, pose/height/depth first; apply complete material and authoritative
layer/sortingLayerID/order/ignoreTilt afterward; then enable visibility.
IsPerpendicular can ForceBuild at
`multiplayer_mod/decompiled/tk2dBaseSprite.cs:250`. Preserve HDR, complete keyword
replacement and queue across Lit/single/cutout transitions. Never invoke
renderer.material on this path or mutate/destroy borrowed authored materials.

Read-only Mono.Cecil confirmed actual managed APIs: tk2dBaseSprite
OverrideMaterialMode NONE=0/SIMPLE=1/COMPLEX=2, ShaderCache.Acquire(System.String),
IsPerpendicular/usesOverrideMaterial setters, Renderer sharedMaterial/material/
sortingLayerID/sortingOrder, GameObject.layer, Material.shader/mainTexture/
shaderKeywords. API existence is not Unity/GPU execution.

### E. Preflight Before Mutation

Keep wire-shape rejection at
`multiplayer_mod/src/EtgMultiplayerBashelliskDeathVisual.cs:38`. Extend all-part
resource preflight at line 46 to validate material tables/definitions/shaders and
render-layer contracts without Apply on live slots. Decode immutable values and
prepare replacements disabled, then commit a complete frame and visibility.
Simple malformed-wire rejection leaves the previous view unchanged.

Resource/native-upload failure currently disposes the owner at
`multiplayer_mod/src/EtgMultiplayerBashelliskDeathVisual.cs:161` and closes the
stream at `multiplayer_mod/src/EtgMultiplayerBashelliskDeathTransport.cs:77`.
Preserve explicit fail-closed behavior while releasing every prepared/existing
owned material, without exposing mixed state.

### F. Cleanup And Terminal Provenance

Sprite-only GameObject destruction at
`multiplayer_mod/src/EtgMultiplayerBashelliskDeathVisual.cs:225` must become
slot cleanup: disable, detach owned reference if needed, dispose the material
once, destroy the view. Never destroy authored material/materialInst/shader/texture.
Cover disappearance, kind/resource replacement, Ended, exceptions and Dispose.

Transport at `multiplayer_mod/src/EtgMultiplayerBashelliskDeathTransport.cs:46`
and line 62 already provides closed-stream, room/dungeon/session and eight-second
timeout hooks. Attach cleanup for reset/disconnect/lost terminal and late packets.
Keep terminal/gameplay provenance at line 100: B9 alone must not authorize arbitrary
resources or hide a live enemy. End/replay cannot recreate owned materials.
Release host capture bindings and lease maps at
`multiplayer_mod/src/EtgMultiplayerBashelliskDeathCapture.cs:181`, line 197 and
construction/capture failure. Keep paused particle age/seed handling and removal
of particle killers separate; never instantiate enemy AI or run client death.

Material frames use 9 packets for 34 parts instead of 3; 255 parts use 64.
At 20 Hz, require loss/reorder coverage, not only codec roundtrips. No incomplete
snapshot may update/remove parts; a newer complete snapshot can supersede it;
timeout reclaims ownership. Preserve raw uint particle seeds and conflict quarantine.
`multiplayer_mod/src/EtgMultiplayerProtocol.cs:478` still says revision 114:
compatibility/version gating is required before a new freeze. R90 revision 114
is not proof a pre-descriptor peer accepts this candidate.

Unknown: R90 failing host shader/material/palette/keywords, other VFX schemas,
runtime ShaderCache refs, actual outline/HDR/sort fidelity, GPU/material lifetime
and remote visual agreement. Sprite Color32 is distinct from material float color.
All require reviewed implementation and separate native evidence.

## 4. Required Regression Matrix

These are specifications, not claims that unimplemented integration tests pass.
Keep existing negative assertions.

1. Conflict quarantine: owner65535, MaterialFrame(5,1) A/B with A part0=-2,
   B part0=17, B part4=37; A0,B0,B1,A1 must never publish. Sequence2 completes.
   Identical duplicate A0 remains idempotent.
2. Header contradiction: total5 vs total6, same owner/sequence; later original
   remainder cannot publish. Repeat legacy/material same-total format conflict
   and chunk permutations. Wrong owner does not poison the correct stream.
3. Immutable ingress: accept chunk0, overwrite caller float at byte124, then
   chunk1 still yields -2. Mutating scratch after ToWire, decoded consumer state,
   another part or a later frame cannot change retained data.
4. Independent host/client BindingFixture objects with distinct textures, two
   same-name/shared-atlas table entries and differing emissive state: definition1/
   MaterialId1 resolves client binding1 and only local textures. Wrong materialId,
   swapped materialInst, changed .inst/table, same-name collection and Physics2D
   box reject before active mutation; no cross-peer pointer requirement.
5. Runtime override against authored override=false: descriptor-backed exact
   binding succeeds, but flags25 with Material=null retains R90-style rejection.
   Conflicting legacy layer/material candidates remain ambiguous.
6. Atomic invalid material: on the last of five parts inject each of 34 NaNs,
   infinity, kind3, conflicting BRIGHTNESS bits, keyword1024, layer32, order32768,
   queue5001, nonzero unused/padding, particle descriptor or wrong marker/size.
   No partial view/allocation/source mutation. Invalid WriteMaterial leaves 0x5A
   sentinel bytes, ReadMaterial returns null, FromWire leaves destination intact.
   Semantically wrong table binding follows whole-owner cleanup, never mixed state.
7. Exact shader/texture identity: same-name replacement shader/main/palette,
   unknown/duplicate/conflicting keyword, destroyed admitted refs or changed
   platform table reject atomically. Actual admitted outline refs/atlas succeed.
8. Native-like SetSprite/ForceBuild: model SIMPLE texture writes and perpendicular
   rebuilds using distinct A/B atlases. Frame/scale/flip/perpendicular transitions
   leave source and other parts unchanged, owned clone bound, exact post-build
   texture/queue/keywords and no renderer.material-created clone.
9. Part-local HDR: two IDs share collection/materialId but differ in OverrideColor,
   emissive Color(-1,4,8,0.25), queue and Lit/SingleOutline. Distinct Owned refs and
   exact values survive reversed iteration; 50 Lit->Single->Cutout->Lit transitions
   do not accumulate clones, keywords or cross-talk. Include -0/subnormal bits.
10. Visibility matrix: enabled/active, disabled/active, enabled/inactive-parent,
    disabled/inactive-parent. Only first is visible, all supported hidden sprites
    retain fresh descriptors. Hidden layer21/sortingLayerID/order -32768 and 32767/
    ignoreTilt/HDR changes appear exactly on re-enable. Hide/show is not despawn.
11. Replacement/disposal: same ID table0->table1, sprite->clipped->particle->sprite,
    disappearance/return; dispose replaced slots once. Ended, room/world/session
    reset, eight-second timeout, post-allocation upload failure and double Dispose
    leave zero owned views/materials and never destroy shared assets. Delayed data
    cannot reopen; no gameplay/collider components.
12. Complete-frame loss/reorder/replay: counts0,1,4,5,34,255; material record240,
    capacity4, max64 packets, each within MaxInnerPayload. Reverse/random order,
    identical duplicates, missing fragment then newer complete frame; publish
    complete snapshots only. No stale/applied/Ended resurrection. Mixed legacy,
    clipped descriptor and particles with uint seeds0xFFFFFFFF/0x7FC00000 and age
    rollback never reinterpret seed bits.
13. Pool lease: keep another root active; scoped spawn/register, actual observed
    despawn, unrelated respawn at x999 of the same reference must not emit or keep
    the old capture alive. Fresh scoped lease rebinds deliberately without stale
    material. Preserve detached-child lifetimes and ordinary non-despawn hide/show.
    Exercise both effectSprites/root retention and particleInstances.

## 5. Executed Probes And Evidence Limits

Worker reran existing executables, not artifact-writing mutation scripts:

- `multiplayer_mod/build/bashellisk-materials-20261008-144241-818/baseline.exe`:
  exit0, `Bashellisk materials: 864 checks, 0 failures.`
- `multiplayer_mod/build/bashellisk-death-wire-20261008-144241-985/test.exe`:
  exit0, `BASHELLISK-DEATH-WIRE PASS checks=5608 nativeNetworkExecution=False`.
- Existing material result.json: 864 checks/112 killed mutants, realApiCompile=true,
  nativeUnityExecution=false, productBuilt=false, formalPluginDeployed=false.
  Adjacent wire supplied baseline is 5608/16; its evidence is output.txt, not result.json.
- In-memory material probes: conflicting duplicate firstPending=True,
  duplicateDropped=True, completedMixed=True, part0=-2, part4=37;
  total conflict dropped=True/stillCompleted=True; ingress original value=-2.
- Unchanged sampler baseline: firstParts=2, hiddenEffectFlags=30, reborrowParts=2,
  reborrowEffectId=1, x=999, visible=True. This is a stand-in observation, with
  native pooling and missing lease observation established separately by source.

Fresh PowerShell 7 process, no file writes; final assertion deliberately fails on
the reviewed baseline:

```powershell
Set-Location "G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod"
[void][Reflection.Assembly]::LoadFrom((Resolve-Path "build/bashellisk-materials-20261008-144241-818/baseline.exe").Path)
$f = [BashelliskDeathMaterialsTests].GetMethod("MaterialFrame", [Reflection.BindingFlags]"Static,NonPublic")
$a = $f.Invoke($null, [object[]]@([int]5,[uint32]1))
$b = $f.Invoke($null, [object[]]@([int]5,[uint32]1))
$b.Parts[0].Material.Values[0] = 17
$b.Parts[4].Material.Values[0] = 37
$rev = [EtgMultiplayer.WireProtocol]::Revision
$pa = [EtgMultiplayer.BashelliskDeathWire]::Encode($a,$rev)
$pb = [EtgMultiplayer.BashelliskDeathWire]::Encode($b,$rev)
$assembler = [EtgMultiplayer.BashelliskDeathWire+Assembler]::new([ushort]65535)
[void]$assembler.Accept($pa[0],$rev)
[void]$assembler.Accept($pb[0],$rev)
$r = $assembler.Accept($pb[1],$rev)
if ($null -ne $r) {
    "Hybrid part0={0} part4={1}" -f $r.Parts[0].Material.Values[0],$r.Parts[4].Material.Values[0]
    throw "Regression: conflicting chunks published a hybrid"
}
```

Total conflict: new assembler, construct MaterialFrame(6,1), then accept pa[0],
the six-part frame's chunk0, pa[1]; current final result is non-null.
Ingress: new assembler, accept pa[0], replace caller bytes124..127 with float91,
then accept pa[1]; retained first value remains -2.

Separate fresh PowerShell process for sampler probe; fake Unity types in these
two fixture executables are incompatible and must not be loaded together:

```powershell
Set-Location "G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod"
[void][Reflection.Assembly]::LoadFrom((Resolve-Path "build/bashellisk-death-sampler-20261007-192135-977/test.exe").Path)
$f = [BashelliskDeathSamplerTests].GetMethod("Root", [Reflection.BindingFlags]"Static,NonPublic")
$head = $f.Invoke($null,[object[]]@())
$prefab = $f.Invoke($null,[object[]]@())
$effect = $f.Invoke($null,[object[]]@())
$sampler = [EtgMultiplayer.BashelliskDeathSampler]::new()
$sampler.RegisterEffect($prefab,$effect)
$first = $sampler.Sample([ushort]1,[UnityEngine.GameObject[]]@($head),$false)
$effect.activeInHierarchy = $false
$hidden = $sampler.Sample([ushort]1,[UnityEngine.GameObject[]]@($head),$false)
$effect.activeInHierarchy = $true
$sprite = $effect.components[0]
$pose = $sprite.transform.position
$pose.x = 999
$sprite.transform.position = $pose
$again = $sampler.Sample([ushort]1,[UnityEngine.GameObject[]]@($head),$false)
$again.Parts | Format-Table Id,X,Flags
```

R13 must exercise actual lease-hook events, not label every visibility toggle a
despawn. Asset evidence at
`multiplayer_mod/build/bashellisk-material-assets-20261008-134234-232/assets.json:41`
records two boss entries sharing atlas7491291914331221246 with different EMISSIVE
state; line896 records Lit/outline metadata including same-name distinct Lit assets.
This supports exact tables/refs, not runtime draw acceptance or peer pointer equality.

R90 DLL `3440FA6A18481703143C103189FADCBDBF7472962556BBA513B1E94D771F2B92`,
revision114, remains old frozen FAIL evidence. Full 83-item GOAL stays open.

## 6. SHA256 Manifest And Remaining Work

Worker read disk hashes; scoped files were unchanged during review. Coordinator
must recheck these before later edits. Paths in this manifest use the root above.

| Path | SHA256 |
| --- | --- |
| multiplayer_mod/src/EtgMultiplayerBashelliskDeathMaterials.cs | 8DAC866F79D9A510EDCD55FF3CD9E6FD1AC81C8DA4BE1FAD7789CDC8B9E209CF |
| multiplayer_mod/src/EtgMultiplayerBashelliskDeathWire.cs | AC0B16E41B53622C256F9A7B6C3DE11F8BB40CD24CB0B1A8CC6FA53C86F93AA4 |
| multiplayer_mod/src/EtgMultiplayerBashelliskDeathSampler.cs | 2B6DC882E127997A902926CD51D7772FE58F91DF7C66302F6C0173F39EAA1119 |
| multiplayer_mod/src/EtgMultiplayerBashelliskDeathResources.cs | DE76AF9BA1F8133B705A9CC6FBBF986B285F8B258BF7E0D0EA5C78A2D492530C |
| multiplayer_mod/src/EtgMultiplayerBashelliskDeathVisual.cs | 23C8626529536FC5900551F84E14EA0FFD13E3BADA6007260BA4625F1F6702C0 |
| multiplayer_mod/src/EtgMultiplayerBashelliskDeathCapture.cs | 33B03F0A1BD5FD0F20FCF7DBAD9E9481B206D73900D3EF220D71DE34B6208979 |
| multiplayer_mod/src/EtgMultiplayerBashelliskDeathTransport.cs | C30B1351B7C762C6C8FA46932CE1385BDB8B5E7B8C9C6241E52935EC9D005D58 |
| multiplayer_mod/tests/BashelliskDeathMaterialsTests.cs | F272A6395F75C7B0DF1A74123ED38ACA71A6CE4940FC8F05C90711059D0F44DF |
| multiplayer_mod/tests/BashelliskDeathMaterialWireTests.cs | 9556EFEC182311338EC8F7F9FD1A0EC7927B0C4CED0F0AD3D059CE84B3683F78 |
| multiplayer_mod/tests/BashelliskDeathSamplerTests.cs | 2E596B504D6495D954B93CFA1614D4D82636A0B894B636DC339ABFDA0E3E39F6 |
| multiplayer_mod/tests/BashelliskDeathResourcesTests.cs | 24F3686730F493C2D2E7D2CB7EB4FDD78261623DC9BF651F3F29538B331D5A4B |
| multiplayer_mod/tests/BashelliskDeathVisualTests.cs | B7030947D6104548273A5AA8CD1746F652EA54B9846C60C8B539404AABC3FE5D |
| multiplayer_mod/tests/BashelliskDeathWireTests.cs | 23F4238B5C9E29508C7CA0678D1559FD97C3C41FB0AE5A29725AE38BE2A18136 |
| multiplayer_mod/build/bashellisk-materials-20261008-144241-818/baseline.exe | CFE4CEC08D907B7D0CB7A062FAD91E3B7D536BB8FC4ADB9AE98180665F3E9D72 |
| multiplayer_mod/build/bashellisk-materials-20261008-144241-818/result.json | 7B84330627F79EB92A795156FB4F67A21C1FF8B89A2BF7A8B54771C0EF8AC596 |
| multiplayer_mod/build/bashellisk-death-wire-20261008-144241-985/test.exe | 3DD1121F6DAFB369ABF5A5DE9C75451414106E033918A98B36106A9D3EC07E2E |
| multiplayer_mod/build/bashellisk-death-sampler-20261007-192135-977/test.exe | 1FA69C55175475CD6A7BB08494B32B3F8669602F409D9C3300F1BE83ABA01325 |
| EtG_Data/Managed/Assembly-CSharp.dll | C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3 |
| EtG_Data/Managed/Assembly-CSharp-firstpass.dll | 322BB31495C3FEDD72DBB06753475CB14599D9F2C032FEBC845C6540C36674DF |
| EtG_Data/Managed/UnityEngine.CoreModule.dll | D73E195DB6C401324EAC0CB96EB987B36849DDF15B2977DCBB60960A7BD16EA0 |
| EtG_Data/Managed/UnityEngine.dll | 7BD482E8494AABA675ADE29527FA38A2D115D80286DEA74D43C1F3FAF7F81622 |

Material/wire baseline source snapshots match current reviewed files; sampler
snapshot also matches. Worker read AGENTS/GOAL/focused documentation, tried
CodeGraph first, then current unindexed source without rebuild/SQLite access.
The old statement that B9 lacks descriptor framing is superseded only for framing;
live integration remains absent.

Remaining: conflict quarantine and lease provenance, exact sampler/catalogue/
part-local owned view integration and cleanup, the regression matrix, compatibility
gate/build/freeze, then separate reviewed native evidence. Do not infer native
texture divergence or pooled reborrow in R90. The full applicable GOAL, including
ordinary/hidden routes and performance/real-network gates, remains open.
