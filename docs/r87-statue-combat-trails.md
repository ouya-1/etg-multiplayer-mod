# R87 Statue Combat Trails — BossStatueController Red Eye Trails (WORLD-point)

Scope: worker `task_ec3b70387e0b`, dispatch `ctx_c0b050904138`. The native
`BossStatueController` shows two distinct eye effects: the **intro blue sprite
glow** and the **combat red eye trails** that appear *after a level-up*. The
multiplayer statue-eye pipeline already replicated the intro glow but never the
combat trails; this revision adds the combat trails while leaving the intro path
byte-for-byte unchanged.

A prior attempt (`ctx_24ceb546b200`) was **rejected**: it streamed only local
child offsets and let each client `TrailRenderer` re-invent its own history;
its `-20` staging offset plus a `LocalToReplica(z) = -20 + z` step *doubled* the
depth; and it validated the authored prefab **after** cloning it. This document
describes the corrected world-point design.

No native AI, damage, reward or controller runs on the client. No shared DLL
build, live game run, deploy, GOAL or goal-audit change was made. The global
protocol revision is coordinator-owned, so `WireProtocol.Revision` is **not**
bumped here.

## Actual authored effect (bundle-verified, not speculative)

`decompiled/BossStatueController.cs` proves the effect's origin. In
`LevelUpCR`, after a level-up:

```
if (m_currentEyeVfx != null) UnityEngine.Object.Destroy(m_currentEyeVfx);
if (CurrentLevel.EyeTrailVFX != null) {
    m_currentEyeVfx = UnityEngine.Object.Instantiate(CurrentLevel.EyeTrailVFX);
    m_currentEyeVfx.transform.parent = base.transform;
    m_currentEyeVfx.transform.localPosition = new Vector3(0f, 0f, -20f);
    TrailRenderer[] r = m_currentEyeVfx.GetComponentsInChildren<TrailRenderer>();
    for (...) r[j].sortingLayerName = "Foreground";
}
```

So the combat effect:

- exists **only after a level-up** (before that `m_currentEyeVfx` is null and
  `m_level` is 0/unset);
- is a pure `GameObject` tree parented at `localPosition (0, 0, -20)` on the
  actor, whose children carry **only** `Transform` + `TrailRenderer` (no script
  and no collider);
- is selected by the private `m_level` (`CurrentLevel => levelData[m_level]`).
  `levelData` has 4 entries (levels 0..3, `IsKali => m_level >= count-1`).

Read-only inspection of the authored bundles (`statue_trails_dump.json` /
`statue_trails_summary.json`; `UnityPy 1.22.5`) found 8 trail roots
(`AK47_L1/L2`, `DesertEagle_L1/L2`, `Shotgun_L2`, `Uzi_L1/L2`, `Kali_L3`). Each
root carries 1–3 `trail mix*` children; each child is `Transform` +
`TrailRenderer` only. Child local Z = `3.6875` (root local position 0) for all
of them. Authored parameters are identical across all roots:

- `m_Time = 0.2`, `m_MinVertexDistance = 0.1`, `widthMultiplier = 1.0`;
- width curve `(0 -> 0.2, 1 -> 0.15)`;
- a white -> red -> transparent 5-stop gradient, `alignment = View (0)`,
  `textureMode = Stretch (0)`, `numCornerVertices = 0`, `numCapVertices = 0`,
  `m_Autodestruct = false`;
- one shared trail material, authored name `BossStatueEyeTrailMaterial` (bundle
  path id `-1784986215635030502` is only the authoring handle).

`sortingLayerName = "Foreground"` is applied **at runtime** by `LevelUpCR`, not
authored; the client replica reproduces it.

## Design: authoritative WORLD points, replayed on a fresh LineRenderer

The **host is authoritative**: it samples each authored `TrailRenderer`'s own
live WORLD-space world history with
`TrailRenderer.GetPositions(Vector3[])` (the returns-count variant) and streams
those absolute points. The client never lets a `TrailRenderer` re-invent
history; it draws the exact host points on a fresh `LineRenderer` with
`useWorldSpace = true`.

This build's real Unity metadata exposes
`TrailRenderer.GetPositions(Vector3[]) -> int`, `GetPosition(int)` and
`Clear()`, but **no `BakeMesh` and no `SetPositions`** on `TrailRenderer` (both
are `LineRenderer`-only). The world points are therefore carried over the wire
and re-seated on a `LineRenderer`.

**No double `-20`.** The host's `GetPositions` already returns world points that
include the `-20` root offset (the prefab is parented on the actor at
`(0,0,-20)` at runtime). The client applies **no extra root offset** —
`StatueTrailGeometry.RootOffsetZ == 0f` and `WorldToReplica(wx,wy,wz) = (wx,wy,wz)`
— so the depth is exact, never doubled.

## Wire: opcode `0xB6`, variant 1, bounded multipart

The intro glow already rides opcode `0xB6` (`StatueEyeWire`, a thin wrapper over
`BeholsterChargeWire`). The combat trails **extend the same opcode** using
header byte `[5]` as a *variant discriminator*, so no global protocol change is
needed:

- **variant 0** (`data[5] == 0`) — existing intro sprite frames (unchanged,
  byte-identical). `StatueEyeWire.Encode` still writes `packet[4] = 0xB6` and
  leaves `[5] = 0`.
- **variant 1** (`data[5] == 1`) — combat trail frames, codec
  `src/EtgMultiplayerStatueTrailWire.cs`.

`BeholsterChargeWire.TryRead` requires `data[5] == 0`, so it auto-rejects any
variant-1 packet; `StatueEyeWire.TryRead` returns false when `[5] != 0`, and
`StatueEyeWire.Valid` dispatches on the variant. The two decoders can never
confuse the two frame families even though they share a byte.

### Header (20 bytes)

`[0-3]` magic, `[4] = 0xB6`, `[5] = 1` variant, `[6-7]` node count (LE u16,
`<= MaxTrails = 4`), `[8-11]` sequence (LE u32), `[12-13]` enemy id (LE u16),
`[14]` level (0..3), `[15]` flags (bit 0 = visible; every other bit must be 0),
`[16]` chunk index, `[17]` chunk count, `[18]` revision, `[19]` reserved `0`.

### Node record (44 bytes) + world points

`Id` (u32, semantic child id), `PointCount` (u32, 1..`MaxPoints = 64`),
`MaterialIndex` (u32, 0 = no hint else 1-based), `Enabled` (u32 0/1),
`StartWidth`, `EndWidth`, `WidthMultiplier` (3 floats), `NumCornerVertices`
(u32), `NumCapVertices` (u32), `Alignment` (u32 0..1), `TextureMode`
(u32 0..3), then `PointCount * 12` bytes of **WORLD-space** points (float x, y,
z). A snapshot's total point budget is `MaxPointBytes = 2400` bytes.

### Material table (chunk 0 only)

Carried **once per snapshot**, in the FIRST chunk, so it is not duplicated:
`[count byte <= MaxMaterials = 4]`, then per entry
`[u16 byteLength <= MaxMaterialBytes = 64]` + UTF-8 bytes, terminated by a
single `0` pad byte. A decoder that overflows the table, an entry over the byte
cap, or a missing/incorrect pad byte is refused.

### Bounded multipart

Every chunk is bounded to `WireProtocol.MaxInnerPayload = 1164` bytes, so a
snapshot is delivered as a **bounded, atomic multipart** (the chunk index/count
are `u8`, so a snapshot can never exceed 255 chunks). Nodes are emitted in
**sorted id order**, and
**nodes are never split across chunks**, so a reordered chunk stream reassembles
identically. The client reassembles into a whole frame and validates the
**whole** frame (`ValidFrame(whole, revision, authoring:false)`) before it is
allowed to draw — a partial snapshot is never drawn.

## Value validation (fail-closed)

`ValidFrame` re-checks every field the encoder would have produced:
`Level < 4`; authoring frames require a non-zero sequence; a zero-trail frame is
a legal **explicit end**; ids are unique and non-zero; every float is finite and
within its bound (`MaxWorld = 10000`, `MaxWidth = 100`,
`MaxWidthMultiplier = 16`, caps `<= MaxCapVertices = 64`, `Alignment <= 1`,
`TextureMode <= 3`); widths are non-negative and not both `<= 0`; the material
table is bounded and every node's material index must exist in it; the total
point budget is respected. Reserved flag bits, a wrong variant, a wrong
revision, a short buffer or a missing pad terminator are refused. `TryReadChunk`
never mutates the received buffer.

The nested `Replay` keeps a per-enemy monotonic sequence
(`unchecked((int)(seq - prior)) <= 0` is dropped), a tombstone, a
`MaxOwners = 32` cap, and a `StaleAfter = 0.35 s` freshness window; `Fresh` is
`0 <= now - at <= StaleAfter`.

## Authority sampling (reflection, read-only)

`src/EtgMultiplayerStatueTrailResources.cs` is the read-only bridge. It reads
the controller's private `m_level` and `m_currentEyeVfx` via `System.Reflection`
FieldInfo (codebase precedent `EtgMultiplayerCurrency.cs`). It never touches
material/AI/damage.

`Sample` walks `root.GetComponentsInChildren<TrailRenderer>(true)` and, for each
renderer, reads `positionCount` (NOT the obsolete `numPositions`), copies the
raw positions into a `Vector3[]` and calls `GetPositions(raw)` to obtain the
live WORLD history (`0..MaxPoints` points), plus `startWidth`/`endWidth`/
`widthMultiplier`/`numCornerVertices`/`numCapVertices`/`alignment`/`textureMode`/
`MaterialKey`/`enabled`. It reports `visible` honestly (at least one authored
renderer enabled), so a transient invisibility is distinguishable from a
terminal end. It fails (returns false) on `0` or `> MaxNodes = 4` renderers, on
a duplicate/zero semantic id, or on any non-finite / out-of-bounds point or bad
parameter — it never drops geometry silently.

### Semantic child identity (per-resource, not index)

The authored tree assigns each child a **semantic name path** from the VFX root
(`PathOf(root, child)`); `StableId(path)` folds it to a non-zero FNV-1a `uint`.
The same path hash is computed on the host (from the live tree) and on the
client (from the cloned prefab), so ids agree across both sides **without**
`GetInstanceID` (a process-local handle) and **without** a material-name-only
guess. `AssertPureTrailTree` allow-lists **only** `Transform` and `TrailRenderer`
and fails closed on any other component (script, collider, `ParticleSystem`,
`Animator`, ...), and requires every renderer to carry a material.

### Material identity

Material identity is the authored **name** (`MaterialKey` = `sharedMaterial.name`,
or null for a null/unnamed material = "no hint"). A non-zero wire hint that
disagrees with the cloned renderer **fails closed** rather than substituting a
generic material.

## Authority gate (host)

`src/EtgMultiplayerStatueTrail.cs` samples only **live, authoritative** statues:
alive (not tombstoned, `healthHaver` present and not `IsDead`), on the host's
current floor, in the host's current room. It reads `LevelOf` (private
`m_level`), samples the world points, and broadcasts one bounded multipart
snapshot per enemy, cadenced by `SampleInterval = 0.05 s`. When an enemy
disappears it sends an **explicit end** (zero trails) and keeps replaying that
end for `EndReplayFor = 0.75 s` before forgetting the owner. A level-0 statue
(pre-eye-up) is not sampled. `statueTrailSequence` is bumped and never `0`.

## Client replay (pure renderers, exact material, exact points)

The client keeps only the ids the frame names and draws them on a freshly
authored `LineRenderer`. For each node:

- look the `LineRenderer` up by **semantic id** (a missing id **throws/fails
  closed** — never a best-effort bind);
- check the material-name hint matches (else fail closed);
- `WorldToReplica` each world point (no offset) and
  `line.positionCount = count; line.SetPositions(world);`
- `line.useWorldSpace = true`, copy `startWidth`/`endWidth`/`widthMultiplier`/
  `numCornerVertices`/`numCapVertices`/`alignment`/`textureMode`,
  `sortingLayerName = "Foreground"`, `enabled = node.Enabled`;
- unused ids are disabled; a zero-trail (explicit end) frame hides the tree.

### Admission happens BEFORE cloning

`AdmitStatueTrailResource(view, level)` resolves the prefab for the shipped
level and **pre-validates** it with `AssertPureTrailTree` **before** any
`Instantiate`. Only then does it build the copy: an inactive staging
`GameObject` (so `Awake`/`OnEnable` never run) parented to the **actor's
transform** at `localPosition (0,0,0)` (no extra offset — the world points are
absolute), one child `GameObject` per authored `TrailRenderer` copying
`widthCurve`/`colorGradient`/`alignment`/`textureMode`/`numCornerVertices`/
`numCapVertices`/`widthMultiplier`/`sharedMaterial`, `useWorldSpace = true`,
`positionCount = 0`, `enabled = false`. The view is admitted **only after
success**; on a **level change** the previous staging clone is destroyed before
the new one is swapped in, so no stale tree leaks. On any failure the
half-built staging object is destroyed (`statueTrailErrors` increments) and the
client never authors a partial or generic view.

### Cleanup

`DestroyStatueTrailView` clears every seated `LineRenderer`
(`positionCount = 0`, `enabled = false`) before `Object.Destroy`, so no
renderer survives its view. A tombstoned / stale / out-of-room / wrong-floor /
inactive / dead actor's view is destroyed. `ClearStatueTrailGlow` drops every
view, every owner and the whole replay table and bumps the epoch, so a room or
floor change (or a failed creation) leaves nothing behind.

## Unity-free geometry core

`src/EtgMultiplayerStatueTrailGeometry.cs` is a deliberately Unity-free core
(like `EtgMultiplayerEnemyScope.cs`): `RootOffsetZ = 0f` (world points get no
extra offset), `WorldToReplica(wx,wy,wz) = (wx, wy, wz)`, the authored width
band (`AuthoredStartWidth = 0.2`, `AuthoredEndWidth = 0.15`), the parameter
bounds, and the material-**name** hint sentinel (`MaterialHint(name)`). Keeping
it Unity-free lets it be pinned offline.

## Routing / integration (no forbidden edits)

The owned files (`EtgMultiplayerStatueEye.cs`, `EtgMultiplayerStatueEyeWire.cs`
and the trail files) are wired so the existing opcode `0xB6` dispatch in
`EtgMultiplayerMod.cs` reaches both frame families without editing that file:

- `TickStatueEyeGlow` calls `TickStatueTrailGlow(now)` right after the intro
  pass (same session gate, same room resolution, independent cadence).
- `HandleStatueEye` dispatches to `HandleStatueTrail` when
  `StatueEyeWire.Variant(packet) == StatueTrailWire.Variant`.
- `ClearStatueEyeGlow` also clears the trail state.

`EtgMultiplayerMod.cs` and the global protocol are untouched; no revision bump
is made by this worker.

## Tests (offline, no game launch)

- `tests/test_statue_eye_wire.ps1` — intro codec, must stay green;
  **13/13 PASS**.
- `tests/test_statue_trail_wire.ps1` — combat codec: variant isolation (intro
  decoder rejects variant 1 and vice-versa), roundtrip of level + exact world Z
  + material table + `Enabled`, non-mutating parser, revision, bounds
  (out-of-range level, excessive trails, duplicate/zero id, `NaN`/over-budget
  points, infinite/zero width, over-wide multiplier, excessive caps, bad
  alignment/texture mode, over-long material name, dangling material index),
  explicit end frame, multipart split/reassembly, replay monotonicity /
  tombstone / stale / fresh, reserved flag bit rejection, and structural
  **mutants** (wrong opcode, wrong variant, wrong revision, short buffer,
  missing pad terminator, chunk index/count/revision corruptions) all rejected.
  **55/55 PASS.**
- `tests/test_statue_trail_geometry.ps1` (Windows PowerShell 5.1) — the
  Unity-free core: no root offset, world passthrough, width band, parameter
  bounds, material-name sentinel. **0 failures.**
- `tests/test_statue_trail_runtime.ps1` — compiles the shipped runtime against
  local engine stand-ins and drives the real private entry points
  (`HandleStatueTrail` -> chunk reassembly -> replay -> `DrawStatueTrail`): the
  reflection sampler reads authored WORLD geometry/width/material name and the
  authored `enabled` state; admission refuses a script- or collider-bearing tree
  **before instantiating**; the client draws the exact world points on a
  `LineRenderer` (`useWorldSpace`, one `SetPositions`, no double-`-20`),
  parented to the actor transform; fails closed on a material-name mismatch (no
  generic substitute) and on a missing node id; keeps only the named ids
  enabled; reassembles reordered and duplicated chunks; never draws a partial or
  lost-chunk snapshot; ignores older sequences; drops malformed chunks; and
  destroys the previous clone on a level change (no leak);
  tombstone/capacity/reset are covered. **53 checks, 0 failures.**
- `tests/test_statue_trail_api_probe.ps1` — compiles the shipped wire/geometry/
  resources sources against the game's **real** `UnityEngine.CoreModule.dll` +
  `Assembly-CSharp.dll` (scratch probe, no game launch) to prove every
  `TrailRenderer`/`Renderer` member used really exists on this build.
- `tests/test_statue_full_compile.ps1` / `tests/test_statue_owned_compile.ps1` —
  full / owned-subset compile against the real references. The owned
  `StatueTrail*`/`StatueEye*` files compile clean. (The owned-subset probe still
  reports `ChargeTemplate`/`EnemyState` unresolved in `StatueEye.cs` because
  those are `partial`-class members supplied by the plugin fixture and are not
  present when the subset is compiled in isolation; they are not API errors and
  the full compile resolves them.)

## Files

- `src/EtgMultiplayerStatueTrailWire.cs` — combat codec (0xB6 variant 1) +
  bounded multipart + bounded replay.
- `src/EtgMultiplayerStatueTrailResources.cs` — reflection sampler, semantic
  StableId, pure-tree assertion, authored prefab lookup.
- `src/EtgMultiplayerStatueTrailGeometry.cs` — Unity-free geometry core.
- `src/EtgMultiplayerStatueTrail.cs` — runtime authority sample / multipart
  reassembly / replay / world-point view.
- `src/EtgMultiplayerStatueEyeWire.cs` (owned) — variant dispatch added.
- `src/EtgMultiplayerStatueEye.cs` (owned) — trail tick/dispatch/clear wired in.
- `tests/StatueTrailWireTests.cs`, `StatueTrailGeometryCases.cs`,
  `StatueTrailEngineStubs.cs`, `StatueTrailRuntimeFixture.cs`,
  `StatueTrailRuntimeHarness.cs`, `StatueTrailRuntimeTests.cs` and the matching
  `test_statue_*trail*.ps1` / `test_statue_eye_wire.ps1` runners.
