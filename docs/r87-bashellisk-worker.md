# R87 Bashellisk Worker — Native Particle Death Effect Represented

Scope: worker `task_1d5b77f49ed2`, dispatch `ctx_7c7f6773c23f` (follow-up to the
settled `task_aed9e44508c9`). The prior worker revision *counted* the native
`ParticleSystemRenderer` and continued sampling; the coordinator rejected that as
a no-ignore violation. This revision keeps the sampler **fail-closed** for every
unknown renderer and additionally **represents** the exact native particle death
effect end-to-end through the existing B9 observer/sampler/resources/view/
lifecycle. The B9 part-kind/wire/resource/sampler/view extension was authorized
by the coordinator (msg_6fd5f99a50d4 / msg_c4420d8d7057); the global protocol
revision remains coordinator-owned, so no `WireProtocol.Revision` bump is made
here.

After the coordinator review (`msg_67d023e3a829` P1, `msg_9ae018a1de24` gates)
this revision was repaired (dispatch `ctx_28651a9d27b2`) so that: the client
effect is built **under an inactive staging parent** (never
instantiated-then-disabled), the record carries an **authoritative uint host
seed** (raw, never bit-reinterpreted as a lossy float) plus a host age, the
client **seeks and stays paused** rather than auto-playing (no double-aging), the
authored `sortingOrder` is applied to the **`ParticleSystemRenderer`** (not the
deprecated `ParticleSystem` property), native killer behaviours on the clone are
disabled while it is still inactive, and the purity check is an **all-component
ownership allowlist** proven from the real prefab.

No new live run, freeze, deploy, shared DLL, GOAL or goal-audit change was made.

## Actual renderer (bundle-verified, not collider speculation)

The unrepresented renderer is the **`ParticleSystemRenderer` on child
`vfx_explosion_subsidiary_001` of the native head death VFX prefab
`VFX_Ring_Explosion_001`** (root `BashelliskDeathController.HeadVfx`, `orphaned
1`). It is genuine native death presentation with no `tk2d` sprite pose. It is
not a collider and not on any body/head sprite prefab.

Evidence (read-only bundle parse, no game launch) — `build/asset-inspection-deps`
UnityPy over `enemies_base_001` + `shared_auto_001/002` + `brave_resources_001`:

- `Bashellisk` prefab `5461524486048553201`: root is the head `tk2d` sprite;
  children `center`, `bite vfx` (pure `Transform`), `shadow` (itself a
  `tk2dSprite`, `_spriteId 37`) whose `MeshRenderer` is therefore a sprite
  renderer and stays accepted.
- `Bashellisk Body Super/Mid/Large/Small` and `Bashellisk Body Pickup` hold only
  sprite (`MeshRenderer`) renderers plus the sprite `shadow` child.
- Every `Bashellisk*` / `VFX_Bashellisk*` prefab has **zero** non-sprite
  renderers.
- Head effect `VFX_Ring_Explosion_001` (path_id `5243546660362736755`): root
  `[Transform, MeshFilter, MeshRenderer, tk2dSprite, tk2dSpriteAnimator,
  SpriteAnimatorKiller, ExplosionRadiusDefiner]` — note the root carries
  **gameplay** behaviours (`ExplosionRadiusDefiner`) and a
  `ExplosionDebrisLauncher` child, so the root must NOT be instantiated client
  side. Children: `scorch` (clipped sprite + `DecalObject`), `light`
  (`Light`, not a `Renderer`), `vfx_explosion_debris_001`
  (`ExplosionDebrisLauncher`), `VFX_Big_Dust_Ring` (sprite), and
  `vfx_explosion_subsidiary_001` = **`[Transform, ParticleSystem,
  ParticleSystemRenderer, MonoBehaviour ParticleKiller]`** — **the target**,
  a pure-visual node.
- `MajorBreakable.breakVfx` on every body (`path_id -7958174013081650944`) is
  `VFX_Shelleton_Death`, a pure `tk2dSprite` with no children.

`decompiled/VFXComplex.cs:194 InternalSpawnAtLocation` confirms the spawn route
and that `ParticleSystem`-based effect prefabs are legal native VFX; the effect
is `orphaned`, so the capture samples the spawned instance root directly.

## Representation (B9 part kind, with authoritative age/seed)

The B9 death stream now carries **two part kinds** instead of sprites only. The
record's reserved byte at `+3` (previously forced to zero) is now the kind
discriminator; the record size and header are unchanged.

`src/EtgMultiplayerBashelliskDeathWire.cs`:

- Added `public const byte KindSprite = 0, KindParticle = 1;` and
  `public const string ParticleKeyPrefix = "particle/";` (the prefix lives on the
  wire type so the sampler harness, which does not compile the resources type,
  can share it).
- `Part` gained `public byte Kind;` as its first field plus
  `public float Age;` and `public uint Seed;`. For `KindParticle` the bytes at
  `+36` carry the authoritative host **age** (seconds) and `+40` carries the
  **seed as a raw 32-bit uint** (written with `BitConverter.GetBytes(uint)`), so
  no legal seed — including `0x7FC00000`/`0xFFFFFFFF`, whose float bit patterns
  are NaN — is lost to a float reinterpretation. The layout is disambiguated by
  the kind byte, so a sprite part still uses `+36`/`+40` for `SpriteScaleX/Y`.
- `Valid` accepts only `KindSprite`/`KindParticle` (unknown kinds are rejected).
  For `KindParticle` it requires the sprite id to be zero, a **finite
  non-negative age** (`ToSingle(+36) >= 0`), and a zero height — a particle part
  can never carry a sprite frame. The finite-pose loop over `+12..+44` runs
  **only for `KindSprite`** (a particle's `+40` seed is deliberately *not*
  float-validated). All prior field and reserved-byte checks are retained.
- `Assembler` reads `Kind` back from `chunk[at + 3]` and, for particles, reads
  `Age` from `+36` and `Seed = BitConverter.ToUInt32(chunk, +40)`.

`src/EtgMultiplayerBashelliskDeathResources.cs`:

- `Resource` gained `GameObject ParticlePrefab`, `int ParticleSortingOrder` and
  `IsParticle`. `Resolve(Part)` early-branches to `ResolveParticle` for
  `KindParticle`.
- `AddParticles(root)` scans the prefab for `ParticleSystemRenderer`s, requires
  each to have a sibling `ParticleSystem`, requires
  `ParticlePrefabSafe(renderer.gameObject, 0)`, and requires a non-empty authored
  name. It keys the prefab by `ParticleKeyPrefix + name` and exposes the list via
  `DeclaredParticles`.
- `ParticlePrefabSafe` is now an **all-component ownership allowlist**, not a
  MonoBehaviour-only check: it walks `GetComponentsInChildren<Component>(true)`
  and permits **only** `Transform`, `ParticleSystem`, `ParticleSystemRenderer`,
  and whitelisted MonoBehaviours (`tk2dBaseSprite`, `tk2dSpriteAnimator`,
  `tk2dSpriteAnimation`, `tk2dSpriteCollectionData`, or the exact names
  `ParticleKiller`, `TimedObjectKiller`, `ObjectHeightController`,
  `EmissionSettings`). Anything else — `Light`, another `Renderer`, any
  `Collider`/`Collider2D`, an audio/event MonoBehaviour — makes it **not a pure
  visual**, and a `SpeculativeRigidbody` is rejected outright. A **disabled
  collider is still a collider**, so disabling colliders is not treated as
  purity.
- Failure to be a pure visual throws
  `Bashellisk particle effect is not a pure visual`.

`src/EtgMultiplayerBashelliskDeathSampler.cs`:

- Constructed with the declared particle roots (`DeclaredParticles`). A renderer
  is treated as a particle **only by instance identity** against that declared
  list — never by a broad `ParticleSystemRenderer` type test, so an undeclared
  particle can never slip through. A declared particle renderer emits one
  `KindParticle` part (sprite fields zero, pose from the effect transform) with
  `Age = effect.GetComponent<ParticleSystem>().time` (NaN/∞/negative clamped to
  0) and `Seed = ParticleSystem.randomSeed` **as a raw uint**, and reserves an
  identity slot.
- Every remaining enabled+active renderer not represented throws, unchanged:
  `Bashellisk native particle renderer is not represented: <name>` for an
  undeclared particle renderer, `Bashellisk non-sprite renderer is not
  represented` otherwise. **No count-and-continue path exists.**

`src/EtgMultiplayerBashelliskDeathVisual.cs`:

- Tracks a separate `Dictionary<ushort, Effect>`. An `Effect` records the staging
  object, its `ParticleSystem`, the **authored resource prefab it was built from**
  and the part kind. A `KindParticle` part rebuilds the effect when the id is
  unknown **or** the part's resolved resource prefab is not the one the live
  effect was built from **or** the part kind changed — this is the
  resource-kind identity validation, not merely an id map.
- **Inactive construction**: `InstantiateEffect` creates an inactive staging
  `GameObject` and calls `UnityEngine.Object.Instantiate(prefab,
  staging.transform)`, so the clone is **born under an inactive parent** and no
  `Awake`/`OnEnable`/`Update` on the authored prefab can run before setup. While
  the clone is still inactive it disables every `Collider`/`Collider2D` in the
  clone and, for every `MonoBehaviour` that is not a `tk2dBaseSprite`/
  `tk2dSpriteAnimator`, sets `enabled = false` — this disables the shipped
  `ParticleKiller`/`TimedObjectKiller` so the client copy cannot self-destruct or
  kill its own particles on the authority's clock; the `sortingOrder` is applied
  to the **`ParticleSystemRenderer`** (the `ParticleSystem` has no such property).
  Finally the staging object is activated.
- **Deterministic lifecycle / seek, not restart or double-age**: the clone is
  readied with `playOnAwake = false` (via `system.main.playOnAwake`),
  `useAutoRandomSeed = false`, then `Stop(true)`/`Clear(true)` so it does not
  auto-advance. On first sight (or when the wire **seed** changes) the effect is
  seated once: `randomSeed = seed` (when non-zero), `Simulate(age, true, true)`
  jumps to the authoritative host age, then `Pause(true)` holds it — so the
  client clock never adds aging on top of the host timeline. On later frames with
  the same seed it advances only when the wire age is **greater** than the seated
  age (`Simulate(delta, true, false)`), which never re-seeds or restarts. Equal or
  older (late/reordered) frames are no-ops, so a duplicate frame cannot reopen or
  restart the effect. Hidden (`Flags` bit 0 clear) effects are deactivated;
  removed/terminal effects destroy the staging object. The sprite path and its two
  guard checks are unchanged.
- Constructing the resources and sampling in `BeginBashelliskCapture` can throw;
  callers already wrap the iterator in try/catch → `BashelliskCaptureFailed`.

`src/EtgMultiplayerBashelliskDeathCapture.cs`: the capture now owns a
`BashelliskDeathResources` and constructs the sampler with
`resources.DeclaredParticles`.

No AI, damage, reward or explosion gameplay was added; the represented object is
presentation only (the gameplay-bearing `ExplosionRadiusDefiner`/
`ExplosionDebrisLauncher` are never instantiated).

## Tests (each fails if particle representation is dropped)

- `BASHELLISK-DEATH-WIRE PASS checks=3951` + 7 mutants —
  `tests/BashelliskDeathWireTests.cs`: particle part encodes and round-trips with
  age+**uint** seed; the seed round-trips **exactly** for
  `{0, 1, 0xFFFFFFFF, 0x7FC00000, 0x7F800000, 0xFFC00000}` (proving NaN-pattern
  seeds survive); a particle part carrying a sprite frame is rejected; a particle
  with negative or non-finite age is rejected; an unknown kind byte is rejected; a
  legacy `+3 == 0` record still reads as a sprite; the corrupt-offset set (where
  `23` is record-0's kind byte) still rejects.
- `BASHELLISK-SAMPLER PASS checks=20` + 2 mutants —
  `tests/BashelliskDeathSamplerTests.cs`: a declared particle is emitted as a
  `KindParticle` part with the namespaced key, zero sprite fields, and the
  authoritative `Age`/`Seed` (raw uint `0x11223344`) read from its
  `ParticleSystem`; the same particle **not** declared is rejected by the named
  message; a bare `ParticleSystemRenderer` is rejected; a plain non-particle
  renderer keeps the generic message; a disabled particle is not scanned.
- `BASHELLISK-RESOURCES PASS checks=25` + 3 mutants —
  `tests/BashelliskDeathResourcesTests.cs`: the declared particle root is exposed
  via `DeclaredParticles` and resolves by identity to the exact prefab; the
  particle key can never resolve as a sprite; a rigidbody-bearing particle effect
  is refused (`not a pure visual`); a **collider-bearing** particle node is
  refused too (proving a disabled collider would not have been enough); a bare
  `ParticleSystemRenderer` with no sibling `ParticleSystem` is refused; a particle
  node carrying an **un-allowlisted** MonoBehaviour is refused (`not a pure
  visual`).
- `BASHELLISK-VISUAL PASS checks=36` + 4 mutants —
  `tests/BashelliskDeathVisualTests.cs`: the declared particle effect is
  instantiated exactly once (two owned objects); it is a **child of the inactive
  staging parent** (born inactive); the pose is driven from the wire; no sprite
  is allocated; it is stopped/cleared then **seeded from the raw uint wire seed
  and seated paused at the host age**; same-age/older frames **never restart or
  reseed**; a greater age **seeks without restart**; a **seed change** restarts at
  the new authoritative age; a native `ParticleKiller` on the clone is
  **disabled**; it is deactivated when hidden, destroyed when removed/terminal,
  and a duplicate frame cannot reopen it; re-binding the same id to a different
  authored effect resource **replaces** the live effect.
- `BASHELLISK-LIFECYCLE PASS checks=10` — real transport + resources + visual.
- `BASHELLISK-CAPTURE PASS checks=15` — capture native-spawn provenance.

Additionally the full `src/` tree (all 5 Bashellisk modules included) compiles
with **0 errors and 0 deprecations** against the real game `EtG_Data/Managed`
assemblies + BepInEx/Harmony/PlayMaker (scratch output
`build/bashellisk-realcompile-20261007/B9RealCompile.dll`; no shared DLL, no
deploy), proving the `ParticleSystem.randomSeed` (uint),
`ParticleSystemRenderer.sortingOrder`, `ParticleSystem.Simulate/Stop/Clear/Pause`
and `MainModule.playOnAwake` APIs used here exist on the shipped Unity version.

Evidence directories: `build/bashellisk-death-wire-20261007-1834*`,
`build/bashellisk-death-sampler-20261007-1834*`,
`build/bashellisk-death-resources-20261007-1834*`,
`build/bashellisk-death-visual-20261007-1834*`,
`build/bashellisk-death-lifecycle-20261007-1834*`,
`build/bashellisk-death-capture-20261007-1834*`,
`build/bashellisk-realcompile-20261007/`.

## Required follow-up (coordinator-owned)

The B9 record gained a part kind (and repurposed two reserved pose floats for
particles), so the global **ProtocolVersion must be increased by the
coordinator**; this worker did **not** edit `WireProtocol.Revision` (not owned).
A version change request was sent.

## Remaining native limits

- No native end-to-end run: the particle representation is validated against the
  deterministic harnesses, a **real-engine compile** of the whole `src/` tree
  against `EtG_Data/Managed`, and the real bundle-derivable prefab shape
  (`Transform`+`ParticleSystem`+`ParticleSystemRenderer`+`ParticleKiller`), **not**
  against a live game frame in this revision.
- The client instantiates the authored pure-visual node; its particle simulation,
  seed and materials are the game's own, and the effect is seated **paused** at
  the authority-reported age, but full per-particle visual equivalence to the
  authority-side native effect is not byte-compared here.
- `ParticleSystem.Simulate(age, withChildren, restart)` matching native spawn
  timing is assumed to be the correct seek primitive (verified to *exist* by the
  real compile, but not verified to visually match inside a live Unity player).
- The client does not advance the clone's own clock (it stays paused between
  authoritative frames), so between wire frames the effect is static rather than
  interpolated; this is the deliberate no-double-aging trade-off, not a claim of
  continuous parity.
- No freeze, reviewed-hash update, BuildOnly candidate, deploy, or paired native
  acceptance was performed.
