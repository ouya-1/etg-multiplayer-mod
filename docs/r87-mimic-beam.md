# R87 — BossDoorMimic (Door Lord) laser-beam visual lane

Status: **implemented in NEW files, unit-tested, NOT natively accepted.** This record is an
open implementation note, not a native visual acceptance. The native in-game stage is
explicitly *unverified* (see "Native stage / limits").

## Current Coordinator State

### 2026-10-08 21:26: Overlapping Generations Candidate

The shared Door Lord / Beholster receiver now admits bounded concurrent
generations. This is a source fix with offline evidence, not native visual
acceptance. The protocol115 run `build/real-play-20261008-191941-864` remains
terminal FAIL, and both user reports remain open.

The prior receiver keyed pending geometry only by enemy. Every newer head
replaced the preceding incomplete frame. The actual runtime test reproduces
this with zero loss: complete sequence10 at time100, sequence11 head at100.01,
then sequence12..50 heads at `100.01 + (sequence - 11) * .05`. Each preceding
generation's tails arrive in order2,1 at
`100.02 + (sequence - 11) * .05`, 60ms after its own head. Each frame has
100 vertices and three fragments. A 50ms publication cadence therefore
prevents every overlapping prior generation from completing in the old code.
These are synthetic inputs to the actual receiver, not measured network timing.

- Pending identity is `(enemyId << 32) | sequence`; each generation owns its
  decoded arrays, received flags and original start time. A newer head cannot
  evict an admitted older generation.
- Limits remain 384 pending frames globally, 4MiB decoded retention, 0.25s
  assembly deadline and 0.35s display lease. A new per-enemy cap of eight
  generations bounds one owner's contribution. Capacity rejection preserves
  admitted work; completing a frame releases its bytes.
- Completion, expiry and conflict prune only generations retired by that
  owner's replay watermark. Newer partials and other owners survive. Expiry
  and conflict preserve the last complete frame's original receive time.
  Duplicate fragments, retired tails and repeated stops cannot renew a lease.
- A valid cease frame bypasses geometry capacity, but a cease conflicting with
  visible fragments of the same sequence retires that sequence without
  publishing the contradiction. A newer cease prunes obsolete generations;
  still newer visible frames can recover.
- Sequence wrap, half-range ambiguity, terminal owner cleanup and world reset
  retain their guards. Two reusable key lists support pruning without modifying
  a dictionary during enumeration. The wire layout, revision, host capture,
  view renderer and client gameplay authority are unchanged.

| Stage | Evidence Directory | Result |
| --- | --- | --- |
| Old receiver with continuous-overlap regression | `build/mimic-beam-20261008-210328-195` | 419 wire passed; 259 runtime checks / 40 failures |
| Cease-conflict regression before correction | `build/mimic-beam-20261008-211937-548` | 419 wire passed; 285 runtime checks / 3 failures |
| Current complete run | `build/mimic-beam-20261008-212412-788` | 419 wire / 285 runtime / 92 full mutants / 8 wiring checks and real API compile passed |

The final run includes the prior capacity, conflict, expiry, material,
capture and view checks, plus continuous overlap, exact unmixed pose,
per-owner/global capacity, decoded-byte accounting, loss/expiry recovery,
same-sequence size mismatch, cease conflicts, wrap and cleanup. Test accesses
now assert pending/frame existence before dereferencing, so deliberate loss
reports a failure instead of aborting the remaining checks. The mutation gate
still requires exit1, the full corresponding 419/285 checks and the expected
failure; it does not accept a crash or a shortened run.

Independent readback checked all 92 individual mutant logs, 17 source/snapshot
pairs, ten API hashes and the generated native-capacity snippet. All matched.
The earlier isolated slice-allocation measurement remains 288 bytes per
fragment; this change makes no native allocation, FPS or stutter claim.

| Changed Input | SHA256 |
| --- | --- |
| `src/EtgMultiplayerMimicBeam.cs` | `938D0695D3B4CF2DC8A8DA24DD0FA3EB4D35580EDF7CEC203F959BAB535C88BB` |
| `src/EtgMultiplayerMimicBeamWire.cs` | `34B57BEDC2CE96A9437602047A029DD35C922813B7E67B4C43AF68C4E42DB4BA` |
| `tests/MimicBeamRuntimeTests.cs` | `1E959CC3C7DE31BCD6908AA53D5689E420F7D4FD57E20EEE818BE7D2A3759DB5` |
| `tests/test_mimic_beam.ps1` | `E1C656E7C7B5C532B938F8B1A3631C8D57BE4DC208B8958FB535A5DB9303A118` |

No full build, protocol increment, freeze, deployment or game launch was
performed for this fix. The delivered experimental ZIP remains SHA256
`6B4E353FA0E68DD931D15BE66D556E308E371705AB2516FA51E62A34B5033F42`
and does not contain these edits. The build DLL remains
`81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
Read-only inspection at 2026-10-08T21:26:54+08:00 found that the installed
`../BepInEx/plugins/EtgMultiplayerMod.dll` now also has that hash, unlike the
earlier installed `83F034...` baseline. The coordinator did not write it;
the actor and change time are unknown, and the observed file is preserved.
Its last-write timestamp matches the build timestamp and is not evidence of
when it was installed. The other four protected bootstrap/bridge hashes still
match the packaging baseline. Historical unchanged-file audits remain bounded
to their original intervals, not the current installed state.

Next: continue the concentrated Boss batch, review and freeze the resulting
candidate before the existing unified native runner. Sustained paired beam
visibility, onset/stop, actual loss/jitter, GPU resources and client combat
performance remain unaccepted. Ordinary/hidden routes and the full goal are
not replaced by this regression.

### 2026-10-08: Native Capacity And Conflict Candidate

The post-R90 candidate fixes two reproduced source boundaries shared by
Beholster and Door Lord. Neither user-reported visual failure is closed.

- Native `tk2dTiledSprite` grows its vertex and index arrays independently.
  `BraveUtility.SmartListResizer` can turn active 12/18 geometry into capacity
  100/102 when the active geometry grows to 16/24; `SetTiledSpriteIndices`
  zeroes unused index entries, and the native sprite uploads full capacities.
  The old exact 4:6 capacity ratio rejected this ordinary native growth.
- The codec now preserves both complete arrays, including degenerate index
  padding. Vertex and index counts have independent existing bounds
  (4..1024, multiple of four; 6..1536, multiple of three). Canonical fragment
  starts clamp at each array's end, allowing one exhausted slice to be empty.
  The 104-byte header and 44-vertex/66-index slice limits remain; the maximum
  fragment is 1116 bytes within the 1164-byte inner-payload limit. Finite,
  quantization, UV, normal, index-bound, reserved-field and exact-length
  validation remains enforced. No active-prefix trimming was introduced.
- A contradictory pending header or duplicate slice now retires that sequence
  with `Replay.RejectThrough` and releases the pending allocation. The last
  complete frame and its original receive time remain unchanged. Identical
  duplicates do not write geometry, increment completion or refresh a timer.
  `MatchesSlice` compares all decoded position/UV/color/normal/index fields
  without retaining another packet copy or allocating full geometry arrays.
  Strictly newer frames can recover. The 0.25-second assembly deadline,
  0.35-second display lease and existing ledger/memory limits are unchanged.

The test runner snapshots and extracts the actual native resize/allocation and
index-fill code from `decompiled/BraveUtility.cs`,
`decompiled/tk2dTiledSprite.cs` and `decompiled/tk2dSpriteGeomGen.cs`.
`tests/MimicBeamNativeCapacityTests.cs` supplies explicit geometry inputs around
those methods; this is not execution of the complete native beam controller.
For both bosses, growth/shrink and repeated sample tests exercise actual
capture, encode, receive and pure-view code through engine stand-ins. They
retain all triangle padding, check continuous fresh leases, and keep capture
throttling before expensive geometry getters.

Evidence from `tests/test_mimic_beam.ps1`:

| Stage | Evidence Directory | Result |
| --- | --- | --- |
| Capacity regression before fix | `build/mimic-beam-20261008-155037-348` | 394 wire checks / 60 failures; 179 runtime checks / 16 failures |
| Capacity fix before conflict cases | `build/mimic-beam-20261008-155245-417` | 394 wire / 179 runtime / 76 full mutants passed |
| Conflict regression before fix | `build/mimic-beam-20261008-155649-431` | 394 wire passed; 219 runtime checks / 24 failures |
| Current candidate | `build/mimic-beam-20261008-155859-722` | 419 wire / 219 runtime / 81 full mutants / 8 wiring checks and real API compile passed |

Conflict cases cover different pose headers, duplicate position/UV/normal/
color/index data, different fragment counts and different vertex totals.
Full retries of a poisoned sequence cannot publish at original age 0.44s;
newer reverse-order fragments recover. Direct comparison has 22 byte-field
counterexamples and is read-only even on mismatch. Decode and comparison each
measured 288 managed bytes for a 1024-vertex target in the isolated harness,
below its 4096-byte bound; this is not a native-frame allocation measurement.

Independent readback verified all 81 mutants compiled, exited 1, completed
their corresponding 419/219 checks and emitted the intended failure. All 17
source/snapshot pairs, 10 real API assemblies and the generated native snippet
were hash-stable. `source-manifest.json`, `api-manifest.json`, individual logs
and `result.json` are in the current evidence directory.

| Input | SHA256 |
| --- | --- |
| `src/EtgMultiplayerMimicBeamWire.cs` | `6C01218F83BD2B5307E4863A75ADBC391152052E46EA8B8895DC3B5E95E96AD8` |
| `src/EtgMultiplayerMimicBeam.cs` | `3B125BA8C893FCBC2E903D1D6BAC2021348ACA3635859D4A7D3C243571923017` |
| `tests/MimicBeamWireTests.cs` | `2A57AEA6015ECE14D69DD52B01A4B02B09DA9DB679ABFFCDB75867951435886A` |
| `tests/MimicBeamRuntimeTests.cs` | `DD4124D58477D909B3B1B31382A465CD5205F5EBE5FEB903C18EF6BAAC4D3399` |
| `tests/MimicBeamNativeCapacityTests.cs` | `0B178B3AAF7C931A7388D169164779C34D79EE6867AF311658A7672F90927A07` |
| `tests/test_mimic_beam.ps1` | `92E6B697406CBE9E40C7C68F02B4388B1A1E7EB971199200BF7E8911B95A61B9` |
| Generated `MimicBeamExtractedNativeCapacity.cs` | `C5ADBA1F2266CF7C80287571280CD560039B8607CE95746F47F78819FC8C5DBF` |

No full product build, protocol increment, freeze, deployment or game launch
was performed. The wire semantics require a coordinated protocol revision
before the next freeze; current protocol 114 and the reviewed R90 product hash
are not acceptance for these edits. Formal plugin SHA256 remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
R90 rejection counters did not record each rejected array's exact capacity,
so this reproduced mechanism is not retroactive proof of every historical
rejection. Paired native sustained-beam visibility, onset/stop, actual bounded
geometry and performance/network evidence remain open.

### Earlier Coordinator Context

The implementation sections below retain earlier development context. The
frozen R87 native run `build/real-play-20261007-203248-829` ended FAIL at
HighPriest. The user reported Door Lord beam stutter/disappearance and
Beholster's missing laser. Aggregate transmit/receive counts or a visible
single frame do not close either report.

The current, not-yet-built candidate admits exactly Door Lord
`9189f46c47564ed588b9108965f975c9` and Beholster
`4b992de5b4274168a8878ef9bf7ea36b`. Beholster uses the native controller's
`LaserBeam` reference and its authored beam-module collection. It does not
instantiate a native beam controller, damage object, or AI on the client.
Thus older statements that no product code captures `LaserBeam` are
historical, not a description of current source.

Geometry is captured from native local mesh coordinates through the actual
world transform, with inverse-transpose normals; replay does not apply the
host scale twice. Owned view/upload buffers are reused, material changes
dispose the old owned view, and failed construction cleans up all resources.
Multipart validation binds each slice and header to one sequence and
accounts for decoded allocation size. Direct slice decoding avoids temporary
full-frame arrays; completed stale/duplicate frames are rejected before
allocating pending geometry.

Earlier evidence: `build/mimic-beam-20261007-215103-197`, 315 wire checks,
108 runtime checks, 53 compiled mutants, eight integration checks, and
real game/Unity API compilation. See
`docs/r87-client-stutter-20261007.md` for the isolated allocation comparison.
No native continuity, performance, or Beholster acceptance is claimed.

## Problem

The native `BossDoorMimic` / **Door Lord** (EnemyGuid
`9189f46c47564ed588b9108965f975c9`) fires a sustained **beam** that the multiplayer client
does not reproduce. This is the "Door Lord … earlier missing laser effects" item in
`build/real-play-20261007-161135-942/user-visual-feedback.md`.

Feedback-row attribution (see the machine-readable retained set,
`build/real-play-20261007-161135-942/reconcile/r87-r86-retain-set.json`, round 3):

- **R87-05** = `doorlord-body-animation + laser`, room `BossDoorMimicRoom01` (w3r6), boss
  **DoorLord** = **this lane** (status UNVERIFIED; the host-vs-client "sustained
  magenta/green light beams vs sparser/fainter client beams" observation,
  `A/captures/000958-room-view-f3-71-149.png` vs `B/captures/000947-room-view-f3-71-149.png`).
- **R87-08** = `dragun-intro-effects + eyes`, room `DraGunRoom01` (w5r1), boss **DraGun** —
  a **different** boss, **NOT** the Mimic. **R87-08 is the Dragun, not this lane.**

  > Correction: an earlier revision of this note cited "row R87-08" as the mimic-beam
  > evidence. That was wrong. R87-08 is the **Dragun** (intro effects + eyes); the Door
  > Lord / Mimic beam row is **R87-05**. (The markdown table inside
  > `docs/r87-r86-visual-qualification.md` still lists the pre-renumber rows and is stale;
  > the retained-set JSON and its `note` are authoritative: "R87-05 renamed to
  > doorlord-body-animation+laser; … R87-08 Dragun intro+eyes added.")

Every existing projectile/beam product path deliberately *excludes* beams:

- `src/EtgMultiplayerPlayerMeshes.cs:249` — `customBody = projectile.GetComponent<BeamController>() != null || body is tk2dTiledSprite;`
- `src/EtgMultiplayerPlayerShots.cs:286` — `if (projectile.GetComponent<BeamController>() != null) { playerShotBeamSkipped++; return; }`
- `src/EtgMultiplayerProjectiles.cs:531` — `|| projectile.GetComponent<BeamController>() != null) return;`

No product source references `AIBeamShooter`, `m_laserBeam` or `LaserBeam`, so no AI-beam
visual is captured or transported anywhere today. `EtgMultiplayerBossChildren.cs` mirrors the
mimic's two `Eye Fire` child *sprites*, but those use a different sprite collection than the
beam and cannot supply beam geometry.

## Why the ordinary tiled-sprite path cannot reproduce the beam

The client view is **not** built by cloning the native beam prefab, and **not** by re-deriving
a `tk2dTiledSprite` from authored dimensions — that default geometry does **not** match what
the native beam actually draws. Per the decompiled `BasicBeamController` and
`tk2dTiledSprite.SetTiledSpriteGeom`:

- The tiled sprite rotates its vertices by `Quaternion.Euler(0, 0, Direction.ToAngle())` and
  lays out **four-pixel sub-quads** with **nonuniform UV ranges** (not uniform tiling of a
  single sprite).
- At the first tile the sprite definition is swapped to `beamStartAnimation` for
  `CurrentBeamStartAnimation` (Mimic: `shelleton_beam_flare`); the last tile uses
  `beamEndAnimation`.

So a faithful reproduction must carry the **actual final mesh** (vertices / UVs / colours /
indices) that the host's `MeshFilter` produced, not a re-derived approximation. This lane
therefore **captures and transports the real mesh** (see Implementation) instead of cloning a
template sprite.

## Authored owner / prefab (resolved, read-only UnityPy)

Resolved by read-only UnityPy bundle parsing (no game launch), Python 3.12 + deps at
`build/asset-inspection-py312`, bundles under `EtG_Data/StreamingAssets/Assets/`:

- The mimic GameObject `BossDoorMimic` (path_id `1879267110389208846`, bundle
  `enemies_base_001`) carries a genuine **`AIBeamShooter`** with `heightOffset=1.9`,
  `beamProjectile=null`, `beamModule.projectiles[0]={m_PathID:875968743016813371}`,
  `beamTransform={m_PathID:-8618954060853767391}` (the child `beam point` transform).
  It also carries `AIActor`, `AIBulletBank`, `HealthHaver`, `BehaviorSpeculator`,
  `BossDoorMimicIntroDoer`, `BossDoorMimicDeathController`, `tk2dSprite`/`tk2dSpriteAnimator`.
- `beamModule.projectiles[0]` (path_id `875968743016813371`) is the `Projectile` on the
  authored beam prefab GameObject **`BossDoorMimic_Beam`** (path_id `6099137104756473890`).
  Components in order: `Transform, Projectile, MeshRenderer, MeshFilter, tk2dTiledSprite,
  tk2dSpriteAnimator, BasicBeamController, GoopModifier`.
  - `tk2dTiledSprite`: collection `{m_FileID:1, m_PathID:2596477428585852717}`, `_spriteId=79`,
    `_dimensions=(16,16)`, `_anchor=0`, `_createBoxCollider=0`.
  - `BasicBeamController`: `beamAnimation='shelleton_beam_middle'`, `beamStartAnimation='shelleton_beam_flare'`,
    `beamEndAnimation=''`, `collisionRadius=1.5`, `collisionLength=320`, `collisionWidth=64`,
    `boneType=0`, `TileType=0`, `endType=0` (Vanish).
- Beam collection path_id `2596477428585852717` lives in bundle `shared_auto_001` =
  **`VFX_Enemy_Collection`** (GUID `6d79c4acd0327ab479e44997f483c063`, 893 sprite defs);
  def[79] = `shelleton_beam_middle_002`.

### Client-reachable resource (no authored prefab instancing needed)

Client code must NOT instantiate the active `BossDoorMimic_Beam` prefab (it carries
`Projectile`/`BasicBeamController`/`GoopModifier` — combat). Probe `build/mimic-beam-probe/`
proved the bundle `brave_resources_001` prefab **`VFX_LaserSight_Enemy`**
(`assets/resourcesbundle/global vfx/vfx_lasersight_enemy.prefab`, i.e.
`BraveResources.Load("Global VFX/VFX_LaserSight_Enemy")`) has a `tk2dTiledSprite` whose
`collection` **is** path_id `2596477428585852717` — the *same* `VFX_Enemy_Collection`.
So the client resolves the beam **collection** (and its authored `shelleton_beam_middle_002`
material, layer and sorting) through the laser-sight resource already used by
`EtgMultiplayerEnemyLaserSights.cs`, and draws the **captured mesh** with that authored
material. No `BossDoorMimic_Beam` prefab reference is required client-side, and the template is
used only to resolve the collection/material/ordering — **never** as a geometry source.

Mimic child hierarchy (probe_children.py): root → `vfx layer`, `left eye vfx`→`Eye Fire`,
`right eye vfx`→`Eye Fire`, `shoot point`, **`beam point`** (Transform-only; the AIBeamShooter
muzzle), `jump_vfx`, `puke point`, `ground shoot point`, `left eye`, `right eye`. The `Eye Fire`
children use a different collection (`Environment_Gungeon_Collection`, GUID
`3e57b1284b31b4c4ca29acd6bfb64a0a`) → cannot supply beam geometry.

### Native mechanism (decompiled)

`AIBeamShooter.StartFiringLaser(angle)` → coroutine `FireBeam` → `Object.Instantiate(beamProjectile.gameObject)`
into a **separate world object**, then per frame sets `m_laserBeam.Origin = GetTrueLaserOrigin()`,
`m_laserBeam.Direction`, `LateUpdatePosition(origin)`. `BasicBeamController` then rebuilds the
beam's `MeshFilter` mesh each frame (`SetTiledSpriteGeom`) and drives `transform.eulerAngles.z`
for aim. The beam is world-positioned (`HeightOffGround = 0.75 + HeightOffset`), not parented to
the mimic. **The host observes this final `MeshFilter`/`MeshRenderer` mesh directly.**

## Implementation (NEW files only)

- **`src/EtgMultiplayerMimicBeamWire.cs`** — `public static class MimicBeamWire` (pure C#, no
  Unity). `Message=0xBA`, `HeaderSize=104`, `VertexSize=20`, `IndexSize=2`,
  `ChunkVertices=44`, `ChunkIndices=66`, `MaxVertices=1024`, `MaxIndices=1536`,
  `MaxPendingFrames=384`, `MaxPendingBytes=4MB`, `PendingReassemblySeconds=0.25f`. Flags
  `Visible=1, FlipX=2, FlipY=4, Perpendicular=8`. `SampleInterval=0.05f`, `StaleAfter=0.35f`,
  `EndReplayFor=0.75f`, `MaxTracked=512`.

  `Frame{EnemyId, Sequence, Flags, SpriteId, Collection, X,Y,Z, Radius, ScaleX=1, ScaleY=1,
  ScaleZ=1, Layer, Shader, SortingLayerName, SortingOrder, ColorR..A=255, Vertices[], Indices[]}`.
  `MimicBeamVertex{X,Y,Z,U,V floats; R,G,B,A bytes}` — the **captured native mesh** at
  20 bytes/vertex. `ValidFrame` rejects zero sequence; `ValidGeometry` bounds
  `flags & ~15`, `Collection!=0` when visible, `|X|/|Y|/|Z|<=4096`, `Radius 0..16384`,
  `Scale<=32`, `Layer<=31`, sorting order within `int16`; visible frames carry
  `Vertices.Length 4..1024 (%4==0)`, `Indices.Length 6..1536 (%3==0)` with exactly 6 indices
  per 4 vertices (`Indices.Length == Vertices.Length / 2 * 3`), every index `< count`,
  finite positions and UVs in `0..1`.

  `Encode(frame,revision,chunk)` / `EncodeFragment` write the 104-byte header plus a bounded
  slice of 20-byte vertices and `uint16` indices; `FragmentCount` derives
  `max(ceil(verts/44), ceil(indices/66))` (min 1, 1 for a cease frame). `TryRead`,
  `TryReadFragment`, `ValidFragment`, `Valid`, `ReadInto`, `HeaderOnly` implement a
  **bounded, fail-closed multipart reassembly** contract. Nested `Replay` = the
  **bounded-ordering/lifecycle** model (mirrors `EnemyLaserWire.Replay`): `Dictionary<ushort,
  Entry>` keyed by `EnemyId`, watermark `unchecked((int)(frame.Sequence - previous.Sequence))
  <= 0` rejects duplicates/reorders, tombstone reject, NaN/Inf receive-clock reject,
  `MaxTracked` ledger cap, `Remove`/`Clear`.

- **`src/EtgMultiplayerMimicBeam.cs`** — plugin partial. Host hooks
  (`InstallMimicBeamHooks`): postfix on `AIBeamShooter.LateUpdate`/`StartFiringLaser`/`StopFiringLaser`
  → `MimicBeamShooterPostfix` → `ObserveMimicBeam`. The shooter must be a session host, the actor
  must be the **Mimic GUID only** (`9189f46c47564ed588b9108965f975c9`; companions, dead, gone and
  inactive actors are refused), and the actor's floor must equal the host floor.

  `CaptureMimicBeam` reads the native beam's **`MeshFilter.sharedMesh` + `MeshRenderer`
  verbatim**: pivot `X/Y/Z` = the filter transform world position; per-vertex positions are
  stored **relative to that pivot**; `Radius` = max local extent; `ScaleX/Y/Z` = `lossyScale`;
  `Layer`/`SortingLayerName`/`SortingOrder` and the tint (`ColorR..A`) come from the renderer;
  `SpriteId`/`Collection` come from the authored `tk2dBaseSprite` (collection keyed by
  `BossChildrenWire.Key(collection.name)`). A visible sample requires a live renderer and a mesh
  whose vertex count is `>=4`, a multiple of 4, and `<=MaxVertices`. `BuildFrame` finishes with
  `ValidGeometry`. Visible samples are rate-limited to `SampleInterval`; an invisible but
  previously-tracked beam emits an immediate **cease** (`Visible=0`, no live resource), with
  redundant ceases throttled. Sequences are stamped after validation and skip zero.

  Client replay (`TickMimicBeams`, `DrawMimicBeam`, `CreateMimicBeamView`,
  `UploadMimicBeamMesh`) builds a **pure `MeshFilter` + `MeshRenderer` view** using the existing
  `EtgMultiplayerPlayerMeshes` patterns — `new GameObject("EtgmMimicBeam_<id>")`, a
  `MarkDynamic` `Mesh`, `AddComponent<MeshFilter>().sharedMesh = mesh`,
  `AddComponent<MeshRenderer>().sharedMaterial = new Material(authored)`, then
  `mesh.vertices/uv/colors32/triangles` + `RecalculateBounds`, and the pivot transform set to the
  captured world position/scale with identity rotation. The renderer keeps the **authored**
  material (from the resolved `shelleton_beam_middle_002` sprite def), layer and sorting —
  it does **not** borrow the laser-sight template's material. The view carries **no**
  `Projectile`, `BasicBeamController`, `AIBeamShooter`, `GoopModifier`, collider or
  `tk2dSpriteAnimator`. Construction is fail-closed: an unknown/ambiguous collection, a
  missing sprite definition, or a construction exception registers **nothing** (the partially
  constructed GameObject is destroyed before any dictionary registration) and never falls back
  to a native object.

  Reassembly is bounded (`MaxPendingFrames`, `MaxPendingBytes`, `PendingReassemblySeconds`) and
  keyed by enemy id with a sequence watermark; strangers, tombstoned ids and stale partials are
  dropped. Terminal cease, staleness (`StaleAfter`), bounded reclaim of idle views and
  `ClearMimicBeams` mirror the enemy-laser lane. There is **no** native client AI, damage,
  reward, beam-controller replay or active-prefab instantiate.

## Tests

`tests/MimicBeamWireTests.cs` + `tests/MimicBeamRuntimeTests.cs`, driven by
**`tests/test_mimic_beam.ps1`** (PS7 direct); `tests/test_mimic_beam_realcompile.ps1` adds the
real-assembly compile proof (see "Native stage / limits"). Latest evidence:
`build/mimic-beam-20261007-192014-808` →
`Mimic beam wire: 298 checks, 0 failures.` and `Mimic beam runtime: 76 checks, 0 failures.`,
**30/30 mutations rejected** (`MUTATION-REJECTED …`). The wiring gate reports
`Mimic beam integration pending coordinator injection: 8/8 hunks absent.` (non-fatal until the
coordinator injects the integration hunks).

The wire suite exercises the pure protocol: message id distinct from `EnemyLaserWire`, header
and fragment budget, roundtrip of identity/flags/asset identity/pivot+radius/tint, **retained
mesh detail** (per-vertex positions, nonuniform first-tile (`flare`) UV window, per-vertex
colour, exact index buffer), multipart fragment count, malformed/truncated/trailing/magic/
revision/type/flags rejections, zero-sequence, visible-needs-collection, cease-needs-no-live-
resource, misaligned/oversized geometry, unsafe floats, out-of-range indices, the reassembly
slice contract, and the bounded-ordering replay (first sample, duplicate/no-allocate, visible
lease incl. boundary, lost-cease expiry, cease frame never draws, missing/tombstoned/hidden
actor, invalid clocks, capacity/overflow, sequence wrap, floor reset, terminal release).

The runtime suite uses hand-written engine stand-ins (`UnityEngine`, `HarmonyLib`). Coverage
includes: null/offline/non-host/loading never observes; client never captures or emits native
beam logic; only the Mimic GUID is observed; capture reads the **actual native mesh** (pivot in
world axes, authored asset+layer+sorting, exact vertex/index counts, vertices relative to the
pivot, nonuniform flare UV window, per-vertex colour, exact index buffer); sampling edges
(bounded rate, continuous repair, off/on edges incl. churn, short repeated ceases, stays
ceased, next attack reopens); floor/dead/companion/gone/inactive/tombstone refusals; the client
draws a **pure MeshFilter+MeshRenderer** view with correct pivot, layer/sorting, authored
material, exact mesh counts/UV/colour/winding, no native beam controller/shooter/damage/goop
components and no collision; hidden/old-floor/inactive/gone/dead/mimic-mismatch replicas never
draw; lease expiry, duplicate/cannot-revive, fresh sequence, reorder, before-spawn cases;
unknown/out-of-range/null/unregistered-sibling collection fails closed; inactive session
cannot draw/receive; host cannot consume remote beams; Drop/Clear/floor-reset/terminal
cleanup; idle views are bounded and reclaimed; cleanup never destroys native assets/sources.

The script's `$mutations` list (30 mutants) exercises each behavioral guard (message-id
collision, zero sequence, visible-without-collection, wrong chunk count, revision, trailing
bytes, magic, unknown flags, origin/radius/layer bounds, duplicate refresh, tombstone,
ledger overflow, lost-stop stickiness, cease visibility, client capture, stale floor source,
GUID mismatch, companion, disabled renderer, sequence stamping, native-firing, tombstone view
store, hidden actor, replica pivot, view GUID, dead replica, loading).

## Integration (coordinator-owned — NOT edited here)

`src/EtgMultiplayerMod.cs`, `src/EtgMultiplayerWorld.cs`, `src/EtgMultiplayerTransportPolicy.cs`
and `WireProtocol.Revision` are shared/coordinator-owned; the lane is inert until the
coordinator applies the hunks below. The test script asserts these are absent and reports
`integrationInjected: false` (non-fatal) until then. Message id **0xBA** is reserved for this
lane (0xB0 = EnemyLaser, 0xB9 = Bashellisk are taken).

1. `src/EtgMultiplayerMod.cs:1171` — after `try { InstallEnemyLaserHooks(h); }` add
   `try { InstallMimicBeamHooks(h); }`
2. `src/EtgMultiplayerMod.cs:1537` — after `TickEnemyLaserSights(dt);` add
   `TickMimicBeams(dt);`
3. `src/EtgMultiplayerMod.cs:3908` — after `ClearEnemyLaserSights();` add
   `ClearMimicBeams();`
4. `src/EtgMultiplayerMod.cs:4727` world upstream-type allow list — add
   `|| type == MimicBeamWire.Message`
5. `src/EtgMultiplayerMod.cs:5189` client dispatch — add
   `else if (type == MimicBeamWire.Message) { if (IsClient) HandleMimicBeam(data); }`
6. `src/EtgMultiplayerMod.cs:5384` validity switch — add
   `case MimicBeamWire.Message: return MimicBeamWire.Valid(data, ProtocolRevision);`
7. `src/EtgMultiplayerTransportPolicy.cs:329` — add after the `0xB9` row:
   `Row(0xBA, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited)   // MimicBeamWire.Message,`
8. `WireProtocol.Revision` bump — **coordinator-owned**, do not edit here.

## Native stage / limits

UNVERIFIED. This lane has **not** been run in-game and no native visual acceptance is claimed.
The native deploy is coordinator-owned and was not performed (no BuildOnly / game launch /
deploy from this worker).

**Test honesty.** All unit checks run against **hand-written engine stand-ins** for
`UnityEngine`/`HarmonyLib` plus a `tk2dBaseSprite`/`tk2dTiledSprite` mock — there is **no
native Unity execution** in this suite (`nativeUnityExecution: false` in the harness
`result.json`). The stand-ins model the mesh/renderer API surface but not Unity's actual
behaviour, so the client-draw path is covered at the API/shape level only.

**Real-engine API compile check (no game launch).** To close the gap the stand-ins leave,
`tests/test_mimic_beam_realcompile.ps1` compiles the **whole `src` tree** against the REAL
Enter the Gungeon managed assemblies + `BepInEx.dll`/`0Harmony.dll`, using the SAME reference
set, compiler switches and response-file mechanism as `build_and_run.ps1` — output to a private
`build/` path, never `BepInEx/plugins`. Result: the mimic lane has **zero errors** against the
shipping binaries (every Unity/ETG/Harmony symbol the lane touches — `MeshFilter`,
`MeshRenderer`, `Mesh.vertices/uv/colors32/triangles`, `Material`, `tk2dBaseSprite`,
`tk2dSpriteDefinition`, `tk2dSpriteCollectionData`, `AIBeamShooter.LaserBeam/aiActor`,
`AIActor.EnemyGuid/CompanionOwner/IsGone/healthHaver`, `HealthHaver.IsDead`,
`BraveResources.Load`, `Harmony`/`AccessTools` — resolves). The only remaining errors in that
run belong to **other, mid-flight lanes** (`EtgMultiplayerStatueTrail.cs`,
`EtgMultiplayerDragunIntroResources.cs`) and are out of this lane's scope; the check fails only
if an error references the mimic files. This is a **compile-time API proof**, not a native
visual acceptance: it proves the lane builds against real assemblies, not that the in-game
picture is correct.

**Existing evidence does not accept this source.** The paired R86 PNGs
(`build/real-play-20261007-161135-942/`, row **R87-05** for the Door Lord beam — *not* R87-08,
which is the Dragun) predate this source and cannot accept it; that run also predates this
work and was a survival-progress FAIL. The client-draw resource assumption
(`VFX_LaserSight_Enemy` exposes the same `VFX_Enemy_Collection`, supplying the authored
`shelleton_beam_middle_002` material/layer/sorting) is probe-verified from bundle data but not
yet confirmed at runtime.

**Unverified / open points.** (1) That the captured host mesh, transported verbatim, exactly
matches what a real client renders under the same authored material is **not** confirmed by a
native run. (2) The `flip`/`perpendicular` flags are carried but their native draw effect is
unverified. (3) Engine stand-ins cannot reproduce Unity's tiled-sprite material animation or
Z-depth; the client view is a static mesh with the authored material only.
