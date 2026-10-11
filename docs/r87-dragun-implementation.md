# R87 Dragun intro hand-poof + eye effects — implementation (opcode 0xBB)

Task: task_b2897eb21579 / dispatch ctx_d4582a3a7aa2 / run_a94dd7cf176f — worker terminal
`term_bb48b142-f9b8-4ec2-9d41-f41fced2c231`; coordinator `term_e1aacfbf-04b2-460e-92ed-b88a9ce00573`.

## Current Coordinator Review

The worker report below is historical, not release approval. Its whole-actor
sampling, real-Unity renderer type check, fixed 8-second receiver lifetime,
ParentRoom admission, frozen existing sprite frames and incomplete particle
pose were rejected. The source was subsequently repaired by the coordinator.

Current candidates:

- Native `AIAnimator.OtherVFX` pools supply live instances through `ForEach`.
  Pool prefabs themselves, static B6 body children and death pools are not
  live roots. ThirdEye particles are explicit controller references.
- `DraGunThirdEyeController.LateUpdate` has intro and roar attachment points.
  Calling it combat-only was incorrect; this does not prove that it accounts
  for every reported intro-eye difference.
- 0xBB now has 20-byte headers, 64-byte records and 17 records per chunk.
  Full particle world rotation/scale, authoritative age and raw uint seed
  survive the actual sampler/codec/view path. Native killers are removed
  from the inactive owned clone; the source is not simulated or changed.
- Receiver freshness is 0.35 seconds after a newer complete frame. Old,
  duplicate and partial input cannot refresh it. Timeout disposes the stale
  picture but preserves sequence and actor binding. A newer complete frame
  can recover after packet loss; terminal, world/room departure, actor
  replacement and draw failure retain a closed owner until world reset.
- Host observation follows the actor lifecycle, not an arbitrary 120-second
  cutoff. It sends End once on terminal/replacement/floor/error, retains
  closed IDs, limits owners to 32 and rejects client observation.
- Client room admission resolves authoritative enemy coordinates against
  dungeon data. Display-only replicas need not have native ParentRoom.

Independent evidence:

| Suite | Evidence | Checks / Mutants |
| --- | --- | --- |
| Wire | `build/dragun-intro-wire-20261007-194638-150` | 4727 / 13 |
| Sampler/view | `build/dragun-intro-sampler-visual-20261007-194835-303` | 27 / 14 |
| Capture/transport | `build/dragun-intro-transport-20261007-194835-243` | 47 / 12 |
| Resources | `build/dragun-intro-resources-20261007-194947-296` | 16 / 6 |

Sampler/view also compiled seven actual source files against shipped game
assemblies. Capture/transport execute the actual product driver and receiver
with engine/resource/sampler stand-ins; that suite does not execute Unity.
Native asset equivalence, paired intro/eye appearance, shared packet/tick
integration, global protocol bump and the unified frozen run remain open.
No new product BuildOnly, deployment, freeze or native launch has occurred.

## Historical Worker Scope

Implement the user-reported Dragun gaps — **intro hand-poof effects** and **eye effects** —
as pure visual host→client mirroring of native, authored resources. No client AI, damage,
animation-event execution, rewards, or gameplay authority is added. This lane is sprite +
authored-particle rendering only.

## What the existing channels already cover (verified)

From the live run `build/real-play-20261007-161135-942` (A = host, B = client), Dragun guid
`465da2bb086a4a88a803f79fe3a27677`, client replica `EtgmEnemy_0`, floor 5, `DraGunRoom01`:

* **Body / authored children** (`Neck/*`, `Wings`, arms, `IntroDummy`, `TransitionDummy`,
  `DeathDummy`, `Heart`, `Neck/head`) and **the eyes sprite animator**
  (`Neck/head/eyes/eyes animator`) ARE already mirrored by the existing generic 0xAD
  BossChildren lane. Both ends log
  `boss children mapped id=0 guid=465da2bb086a4a88a803f79fe3a27677 count=29 valid=True`,
  and client `mirrored-boss-child` rows reproduce the host frames, including
  `flaming_eyes_idle_002/003/004/006` and `flaming_eyes_dissipate_002` once the host eyes
  animator leaves `blankframe` (host frames 53+).

  > Correction: an earlier R87 note claimed Dragun "host eyes stay blankframe, no synced
  > sprite entity". That was WRONG and is retracted here. The host eyes animator is a real
  > `tk2dSpriteAnimator` and its frames are mirrored by 0xAD.

* **Intro hand-poof** (`DraGun(Clone)/IntroDummy/IntroPoofLeft/VFX_DraGun_IntroHandPoofLeft(Clone)001`,
  sprite `dragun_intro_hand_poof_left_005`; and the right-hand twin) is **host-only** — the
  client dump has zero poof rows. Root cause: the poof is a runtime-`Instantiate`d `(Clone)`
  child spawned by an AIAnimator named-VFX pool during the intro, so it does not exist when
  the once-built 0xAD part map is created, and the path-hash key scheme has no client-side
  address for it.

The poof is reachable natively: `decompiled/AIAnimator.cs` `NamedVFXPool{name, vfxPool,
anchorTransform}` + `List<NamedVFXPool> OtherVFX` + `PlayVfx(...)` →
`vfxPool.SpawnAtPosition(..., keepReferences:true)`. Because the AIAnimator MonoBehaviour is
cloned onto the client replica, its serialized `OtherVFX` pools reference the exact authored
effect prefabs — the same reachable-root pattern the Bashellisk lane uses for its VFX pools.

## New lane: DragunIntro (opcode 0xBB)

Modules (all new, self-contained, host-authoritative visual only):

| File | Role |
| --- | --- |
| `src/EtgMultiplayerDragunIntroWire.cs` | 0xBB codec. `Message=0xBB`; `HeaderSize=20`, `RecordSize=52`, `PerPacket=21`, `MaxParts=255`; `End=1`; `KindSprite=0`, `KindParticle=1`; `ParticleKeyPrefix="particle/"`. Carries both sprite parts (by `Collection` key + `spriteId`) and authored-particle parts (by `particle/<name>` key + raw `uint` seed + host age). `Encode`, `Valid`, `Assembler`. |
| `src/EtgMultiplayerDragunIntroResources.cs` | Read-only resource admission from the prefab: `AddRoot(prefab.gameObject)`, each `AIAnimator.OtherVFX[i].vfxPool` → `AddPool` (admits the intro hand-poof), and `DraGunDeathController.explosionVfx` roots. `ParticlePrefabSafe` requires the effect to be a pure visual (Transform/ParticleSystem/ParticleSystemRenderer/`ParticleKiller` only; no `SpeculativeRigidbody`). Ambiguity/absent → throw. |
| `src/EtgMultiplayerDragunIntroSampler.cs` | Host observability: samples authored children each frame into sprite parts and declared authored-particle roots into particle parts, with stable per-part identity and a monotonic frame sequence. |
| `src/EtgMultiplayerDragunIntroVisual.cs` | Client draw (`IDisposable`): resolves ALL parts before touching renderers; draws sprite parts and seats authored particle systems (paused authoritative clock: `useAutoRandomSeed=false`, `Simulate(age, restart)`/delta, `Pause`). |
| `src/EtgMultiplayerDragunIntroTransport.cs` | Client assembly + lifecycle (see contracts below). |
| `src/EtgMultiplayerDragunIntroCapture.cs` | Host tick driver; no Harmony (intro state is observable from the live actor each tick). |

### Transport lifecycle contracts

Per coordinator review msg_04a18db6c0a5 (product bugs fixed here, not worked around in tests):

1. **Fixed capture lifetime** — `ExpiresAt` is set ONCE at owner creation; later chunks never
   refresh it (`new frames cannot extend lifetime`).
2. **Retained closed-owner tombstones** — expired/departed/failed owners are marked closed and
   kept until a world reset; a late chunk cannot reopen them (`late chunk cannot reopen
   expired owner`). `ClearDragunIntroStreams` is the only removal path (world reset).
3. **Dispose on End immediately** — a terminal frame closes the owner AND disposes the live view.
4. **Draw each accepted sequence once** (`LastDrawnSequence`).
5. **Authoritative room** — apply requires `actor.ParentRoom == PrimaryPlayer.CurrentRoom`
   (never trust `actor.ParentRoom` alone).
6. **Actor replacement rejected** — the lane binds to one actor instance.

## Tests (all green, actual-source + compiled negative mutants)

| Suite | Harness | Checks | Mutants |
| --- | --- | --- | --- |
| `tests/DragunIntroWireTests.cs` | `tests/test_dragun_intro_wire.ps1` | 3985 | 10 |
| `tests/DragunIntroResourcesTests.cs` | `tests/test_dragun_intro_resources.ps1` | 12 | 5 |
| `tests/DragunIntroSamplerVisualTests.cs` | `tests/test_dragun_intro_sampler_visual.ps1` | 18 | 6 |
| `tests/DragunIntroTransportTests.cs` | `tests/test_dragun_intro_transport.ps1` | 29 | 6 |

Transport mutants: `transport-refresh-lifetime`, `transport-drop-tombstone`,
`transport-dispose-on-end`, `transport-draw-once`, `transport-authoritative-room`,
`transport-actor-replacement`. Latest evidence dirs:
`build/dragun-intro-wire-20261007-192042-246`, `build/dragun-intro-resources-20261007-192044-172`,
`build/dragun-intro-sampler-visual-20261007-192045-148`,
`build/dragun-intro-transport-20261007-192046-401`.

Adjacent regressions (no Dragun-side changes): `test_boss_child_coverage` 12,
`test_boss_statue_identity` 21/0, `test_boss_children_wire` 668, `test_boss_parts_wire` 68,
`test_meduzi_crawl` 25/0, `test_mine_flayer_countdown` 26/0 — all green.

## Shared hooks the 0xBB lane still needs (coordinator-owned; NOT edited here)

`WireProtocol.Revision` is 111; 0xBB is the next free high byte. The lane compiles standalone
(harness copies only its own files). To activate in the product the coordinator must add:

1. `src/EtgMultiplayerTransportPolicy.cs` (~316–330) — `Row(0xBB, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited)`.
2. `src/EtgMultiplayerMod.cs` (~5186–5205) dispatch chain — `else if (type == DragunIntroWire.Message) { if (IsClient) HandleDragunIntro(data); }`.
3. `src/EtgMultiplayerMod.cs` (~5401–5425) validation switch — `case DragunIntroWire.Message: return DragunIntroWire.Valid(data, ProtocolRevision);`.
4. `src/EtgMultiplayerMod.cs` (~4724–4737) reliable-exemption list — `|| type == DragunIntroWire.Message`.
5. `src/EtgMultiplayerMod.cs` (~1551–1567) Update ticks — add `TickDragunIntroCaptures();` and `TickDragunIntroStreams();`.
6. `src/EtgMultiplayerMod.cs` (~3918–3932) world reset — add `ClearDragunIntroCaptures();`.

Helpers already public to the plugin: `BroadcastWorldPacket(byte[])` (src/EtgMultiplayerWorld.cs:483),
`ResolveEnemyResourcePrefab(string)` (src/EtgMultiplayerEnemyResources.cs:43).

## Honest remaining native QA (no PASS claimed)

* **Eye effects**: the visible host eye *particle* FX is `DraGunThirdEyeController.particleSystems`,
  a host-private ParticleSystem effect with NO tk2d sprite entity and not present in the
  sprite-only evidence instrument. This lane admits authored ThirdEye particle roots reachable
  off the replica prefab, but a live paired host/client capture of that particle effect is still
  required; do not claim it fixed without paired evidence.
* **Intro poof**: the resource is captured by authored pool identity (`AIAnimator.OtherVFX`), but
  live paired verification (host shows poof frames; client renders the mirrored poof) is still
  required.
* The 0xAD lane already covers the eyes sprite animator and the authored body/limb children;
  no duplication is intended.
