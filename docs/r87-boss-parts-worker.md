# R87 Boss-Parts Worker Audit (shared body/children path)

Scope: `src/EtgMultiplayerBossChildren.cs` (+ `src/EtgMultiplayerBossChildrenWire.cs`) only.
Worker: `term_bb48b142-f9b8-4ec2-9d41-f41fced2c231`.
Active task/dispatch: `task_62ac4ef2869b` / `ctx_a6078f26f501`
(prior rejected round: `task_f84377b004cb` / `ctx_af200b022fb4`).

This document records VERIFIED claims only, each with the specific `enemy-visuals`
frame filenames or log lines it rests on. No claim of a native visual PASS is made
without paired host/client evidence. Authoritative live run:
`build/real-play-20261007-161135-942/` (A = host, B = client).

Round 3 follow-up (this revision): Issue 3 (Dragun) was re-verified against the full
per-frame dumps. Result: the 0xAD mirror **does** reproduce host Dragun frames (client
`mirrored-boss-child` rows track host `shown` state); the earlier "no synced sprite
entity / metadata-only" framing was over-broad and is corrected. The only genuinely
unmirrorable Dragun deltas are a host-private `ParticleSystem` eye effect and
runtime-`Instantiate`d transient intro poofs — both structural to the hash-key design.
No source change was warranted or made this round; the owned suites were re-run green.

## Evidence instrument (limits)

Each `A|B/enemy-visuals/*.png.json` frame lists every **tk2d sprite** renderer under an
actor: `kind` (`actor` | `native-child`), `path`, `sprite`, `active`, `enabled`,
`rendererEnabled`, `rendererVisible`, `material`. It does **NOT** capture
`ParticleSystemRenderer` or any non-sprite renderer, and it dumps a *sampled* frame, not
a continuous time series. Consequences:

- The instrument can prove/refute **sprite-level** identity, frame and visibility.
- It canNOT, by itself, prove the full animation *path*, nor the absence or motion of a
  particle effect.
- Host/client frames are only usable when their `sampledUtc` timestamps are close. The
  earlier `w5-r1` "mirror works" table used **metadata pairing (frame N ↔ frame N)** that
  is NOT timestamp-aligned; those rows are retracted below.

## Replica mechanism (why unmapped children freeze)

Client replica = `UnityEngine.Object.Instantiate(prefab.gameObject)` +
`AddComponent<NetworkEnemyReplica>()` (`src/EtgMultiplayerMod.cs:2301-2363`). Every
cloned `MonoBehaviour` is then disabled EXCEPT `tk2dBaseSprite`,
`PlayParticleSystemDuringBossIntro`, `AdditionalBraveLight`. So the replica's native
`tk2dSpriteAnimator`s are OFF: any child sprite NOT mirrored by a host channel is frozen
at its prefab-default frame. The actor **body** sprite is separately driven by the
body-clip channel (`src/EtgMultiplayerMod.cs:3773` `TickEnemyGhosts` →
`ApplyEnemyBodyFrame` at `:3840`, reading host `clipIndex`/`frameIndex`), so a boss body
can look correct even when its children are frozen.

## Issue 1 — BossDoorMimic body + "laser" eye FX

guid `9189f46c47564ed588b9108965f975c9`. Frames
`bossrush-frame-w3-r6-001` (A `sampledUtc` 16:26:37) vs `...-001` (B 16:26:37), and
`...-020`/`...-030`.

Host (A):
- body `boss_door_skull_idle_east_003` (001) → `poof_007` (010) → `boss_door_barf_002`
  (020) → `idle_north_east_003` (030): the body animates.
- `vfx layer`: `blankframe` (001) → `blankframe` (010) → `boss_door_barf_vfx_002` (020)
  → `blankframe` (030): animates/toggles.
- `left eye vfx/Eye Fire`: `cartoon_fire_004` (001) → `cartoon_fire_002` (010) →
  `cartoon_fire_008` (020) → `cartoon_fire_002` (030); `active` toggles; `right eye
  vfx/Eye Fire` independently `active=False` at 001/030.
- `BossDoorMimicShadow(Clone)`: `boss_door_skull_shadow_010` → `shadow_001`: animates.

Client (B, `EtgmEnemy_3`):
- **body** `boss_door_skull_idle_east_003` (001, same sprite as host) → `idle_south_001`
  (020) → `idle_north_east_001` (030): the body **animates** on the body-clip channel.
  (Only the earliest sampled frame shows `rendererEnabled=False`.) The earlier claim that
  the client body is "frozen on the idle first frame forever" is WRONG and is retracted.
- `vfx layer` FROZEN at `boss_door_skull_idle_south_001` across 001/020/030.
- both `left/right eye vfx/Eye Fire` FROZEN at `cartoon_fire_001`, `active=True`.
- `BossDoorMimicShadow(Clone)` FROZEN at a name the host never uses
  (`demonwall_shadow_001` vs host `boss_door_skull_shadow_*`).

Both A and B logs contain **zero** `boss children mapped` lines for the mimic (only
Bullet King, Meduzi, TankTreader, BossStatues, DraGun emit it). So `HasMirroredBossChildren`
did not admit the mimic, and the client ran its **frozen disabled replica animators** for
the children — exactly the mechanism above. The `Eye Fire` sprites are ordinary sprite
children (decompiled `BossDoorMimicIntroDoer.StartIntro` adds all child
`tk2dSpriteAnimator`s except the base one), so the generic source path can mirror them.

It is NOT proven that the mirror, once admitted, reproduces host frames: the
`ShadowObject` is excluded from the map by design, so the mimic shadow will still differ.
That residual is a real, separate item (see "Remaining native QA").

Fix (implemented): admit `BossDoorMimicIntroDoer` in `HasMirroredBossChildren`. The mimic
then flows through the existing generic branch (`BossChildSources`/`BossChildSourcePath`),
mirroring `Eye Fire` and `vfx layer` by sibling-ordinal path. `left eye vfx/Eye Fire` and
`right eye vfx/Eye Fire` have distinct parents, so `BossChildPath` yields distinct keys.

Note: the mimic **attack** "laser/flames" = `BossDoorMimicFlames1` spawning
`new Bullet("flame")` at body muzzle transforms named `right eye`/`left eye`. Those are
projectiles on the existing bullet channel, OUT of BossChildren scope.

## Issue 2 — High Priest intro body, head, amulet, darkness

guid `6c43fddfd401456c916089fdd1c99b1c`, `w4-r2` frames
(`bossrush-frame-w4-r2-*`, e.g. A-001 vs B-001).

- **Body**: client tracks host within ~1 frame across the whole fight (A007
  `uncloak_005` / B008 `uncloak_004`; A010/B011 both `uncloak_002`; A021/B023 both
  `attack_left_002`; A022/B024 both `attack_001`). The HighPriest body is correctly
  mirrored by the body-clip channel. The body is NOT the defect.
- **Head**: host animates `gunface_south_001`→`north_west_001`→`appear_006`→…→`north_001`;
  client head FROZEN at `gunface_south_001` (`active=False`) across all sampled frames.
  The head is an authored `tk2dSpriteAnimator` added by `HighPriestIntroDoer.StartIntro`.
  The R87 candidate maps ONLY the exact authored head via `$etgm-high-priest/head/`
  (`BossChildSources`/`BossChildSourcePath`). PRESERVED unchanged by this work.
- **Amulet**: host has an authored direct child `HighPriest(Clone)/amulet` on collection
  `Boss_High_Priest_Collection` (material `amulet glow (Instance)`, `overrideMaterial`),
  which animates `vfx_amulet_uncloak_002`→`idle_002/004`→`uncloak_005`→…→
  `attack_left_002`→`vxf_amulet_fr_attack_001`→`cross_attack_002..004`→`idle_001`
  (44+ distinct frames sampled). The client `EtgmEnemy_1/amulet` is FROZEN on
  `vfx_amulet_attack_001` across all 53 sampled frames. Native exposes **no serialized
  field** for the amulet (only `HighPriestIntroDoer.head`), so the head-only branch did
  not map it. It is a real authored sprite child on the boss collection; no other lane
  owns it. Fix (implemented): resolve it by identity (`FindHighPriestAmulet`: direct
  child of the actor named `amulet` on `Boss_High_Priest_Collection`, ambiguity → null)
  and mirror it via `$etgm-high-priest/amulet/`.
- **Combat darkness**: already delivered on the client by the separate room-lighting lane
  (B log `dark=1 ambient=0.10 pointLightMult=0.00`). It is NOT a BossChildren concern
  (`docs/high-priest-darkness-20261007.md`, protocol110 B8 wire). Darkness delivery does
  NOT answer the INTRO body/children questions above and is not used as evidence for them.

## Issue 3 — Dragun intro / eye effects (0xAD mirror WORKS; residual deltas are non-sprite)

guid `465da2bb086a4a88a803f79fe3a27677`, `w5-r1` frames, client `EtgmEnemy_0`
(A `...-001`..`...-081` = 81 frames, B `...-001`..`...-082` = 82 frames; `sampledUtc`
within ±2 s, e.g. A `...-050` 16:32:23 vs B `...-050` 16:32:21). The earlier, retracted
"metadata pairing" table was wrong in its *reasoning*, but the underlying conclusion —
**the 0xAD mirror reproduces host Dragun frames** — is now verified directly from the
per-frame dumps, including the client-only `mirrored-boss-child` rows.

Verified from logs (both A and B `player.log`, identical):
`boss children mapped id=0 guid=465da2bb086a4a88a803f79fe3a27677 count=29 valid=True`;
zero `boss children rejected map` lines either end. So Dragun **is** admitted, the map
counts 29 parts, and the client count gate `bool valid = packet[6] == children.parts.Count`
**PASSES** (no host2/client4 divergence for Dragun).

Verified from the A `...-050` full dump (29 rows) — the host map is **exactly** these 29
authored children: actor body; `IntroDummy`; `TransitionDummy`; `DeathDummy`; `Heart`;
`Neck/neck piece 1..4`; `Neck/head`; `Neck/head/eyes/eyes animator`; `Neck/head/tongue`;
`Wings`; `LeftArm/{LeftShoulder,LeftArm(1..6),LeftHand}`; `RightArm/{RightShoulder,
RightArm(1..6),RightHand}`. **No** `IntroPoof*`/`VFX_DraGun_IntroHandPoof*` rows appear —
those are runtime-`Instantiate`d `(Clone)` children, not authored, so they are absent from
the once-built map by construction.

Verified from the B `...-050` full dump (57 rows) = 1 actor row + 28 native-child rows
(all `rendererEnabled=False`, hidden by `TickBossChildren`) + 28 client-only
`mirrored-boss-child` rows (`EtgmBossChild_0_<uintkey>`). Exactly **one** mirror is
`rendererEnabled=True`: `EtgmBossChild_0_1197081024 = dragun_transhit_003`
(the `TransitionDummy` mirror), matching the host, whose `TransitionDummy` is the shown
part at that instant. Every other mirror is `rendererEnabled=False`, including
`_0_2079263681=dragun_intro_030` (IntroDummy), `_0_24231126=body_core_001`,
`_0_2019082565=head_idle_003`, `_0_2969045771=wings_idle_002`, the neck mirrors, the
claw/arm mirrors, `_0_145181486=VFX_Enemy_Collection blankframe` (eyes mirror) and
`_0_1471419822=blankframe` (tongue). Conclusion: the per-part `shown` state (host
`renderer.enabled && activeInHierarchy`) tracks correctly across body/intro/transition/
combat; the mirror is **not** merely metadata.

`TickBossChildren` mechanics confirming the above (`src/EtgMultiplayerBossChildren.cs`):
`if (part.source != null) part.source.renderer.enabled = false;` (native child hidden),
then `shown = (packet[at+10]&1)!=0 && actor.gameObject.activeInHierarchy;`, lazily
`CreateRocketSprite`, `sprite.renderer.enabled = shown; SpriteOutlineManager.ToggleOutlineRenderers(sprite, shown); if (!shown) continue;`.

What the instrument/logs show is NOT mirrored by any channel:
- "Eye effects differ": partly covered, partly residual. CORRECTION (later re-analysis of
  the same dumps): the host `eyes animator` tk2d sprite is NOT permanently `blankframe` —
  it stays `blankframe` during the intro (frames ~1..52) and then animates
  `flaming_eyes_idle_001..006` / `flaming_eyes_dissipate_002`, and those frames ARE mirrored
  by the existing 0xAD lane. The genuine residual is the host-private
  `DraGunThirdEyeController.particleSystems` (`ParticleSystemRenderer`s) keyed off the active
  dummy/attach point, which has no sprite entity and which the sprite-only instrument cannot
  observe. Not expressible in BossChildren.
- "Introduction effects differ": the residual delta is the native `DraGunIntroDoer`
  `SetActive` choreography (host hides `Neck/*` + limbs and shows `IntroDummy`/
  `TransitionDummy`) plus runtime-`Instantiate`d one-shot `IntroPoof*`/`VFX_DraGun_
  IntroHandPoof*(Clone)` sprites. The `SetActive` choreography is irrelevant to the
  sprite-level result (the map's own `shown` bit already reproduces which persistent part
  draws). The transient spawns are host-only objects with no client-side counterpart key,
  so the hash-key protocol **cannot** address them (the client cannot resolve an unknown
  key). Not implementable in the current key-based design. **(Superseded: now carried by the
  dedicated 0xBB DragunIntro lane — see docs/r87-dragun-implementation.md, which admits the
  poof via `AIAnimator.OtherVFX` pool identity and the ThirdEye authored particle roots.)**

Honest caveat: host `renderer.enabled` read at sample time is transient/noisy (body
`en=False` at A014 yet `True` at A030; head `en=False` at A050 yet `True` at A060), so
single-frame `en` values must not be over-interpreted; the stable signal is the *sprite
identity* + `active`.

Conclusion: Dragun's persistent (authored) children ARE mirrored correctly by 0xAD; the
only unmirrored Dragun deltas are (a) a host-private particle "eye" effect with no sprite
entity and (b) runtime-spawned transient intro poofs that the key-based protocol cannot
express. Both are outside BossChildren scope; documented, not fabricated, NOT implemented.

## Issue 4 — Cursed statue red eyes (NOT closable as "no change warranted")

`BossStatues` DOES emit `boss children mapped` lines (id 2–5, count 4 each) and 0xB6
`STATUE EYE emit/rx/draw` logs fired on both ends (`A:29267+ enemy=5,2,3,4 sprites=2`;
`B:26758+ rx accepted=True` + draw). So statue eye **intro-glare ingress works** via 0xB6.

That does NOT establish that the **combat RED eye** render matches. The combat "eye
laser" is a separate host-private retained VFX (`BossStatuesCrosshairBehavior` →
`m_statuesController.GetComponent<VfxController>().PlayVfx(AttackVfx)`), outside 0xB6
and outside BossChildren. Because ingress is proven for the intro glare but the combat
red-eye render is a different object, this issue is NOT closed here; it is handed to the
coordinator as an open item (see below). No BossChildren change is warranted for it.

## Changes made (narrow, owned files only)

1. `src/EtgMultiplayerBossChildren.cs` — `HasMirroredBossChildren`: add
   `|| actor.GetComponent<BossDoorMimicIntroDoer>() != null`. No other clause touched.
   (MineGUID / MineFlayer branches were added by the coordinator; not modified here.)
2. `src/EtgMultiplayerBossChildren.cs` — new `FindHighPriestAmulet(AIActor)` helper and
   its use in `BossChildSources` (append resolved amulet to the priest source list) and
   `BossChildSourcePath` (return `$etgm-high-priest/amulet/`). The head identity is
   preserved verbatim; body/shadow/outline stay on their existing paths.

## Tests

- `tests/test_boss_child_coverage.ps1` — extraction-only read of
  `HasMirroredBossChildren`. Adds nothing to the extraction; the coordinator's MineGUID
  predicate is asserted at the admission-set level. Result: `PASS checks=12`, mutants
  caught = {TankTreader, BossStatue, HighPriest, BossDoorMimic, guid-c367f…, guid-566ec…}
  (`build/boss-child-coverage-20261007-181758-595`).
- `tests/BossStatueIdentityTests.cs` + `tests/test_boss_statue_identity.ps1` — extraction
  now also pulls `FindHighPriestAmulet`. Adds amulet identity + impostor-rejection cases.
  Result: `checks=21`, `13` MUTATION-CAUGHT
  (`build/boss-statue-identity-20261007-181802-780`).
- Adjacent suites (regression): `test_boss_children_wire` PASS 668;
  `test_boss_child_material` mutants rejected; `test_boss_children_retirement` pass;
  `test_boss_parts_wire` PASS 68; `test_statue_eye_wire` PASS 13; `test_room_darkness` pass.
  (`test_dragun_bridge` currently fails to COMPILE for an unrelated non-owned reason — see
  Remaining native QA #5; last green was `build/dragun-bridge-20261007-180433-116`.)
- **RESOLVED (was KNOWN BREAK)**: `tests/test_meduzi_crawl.ps1` and
  `tests/test_mine_flayer_countdown.ps1` extract
  `BossChildSources`/`BossChildSourcePath`/`BossChildPath` and compile them with the stub
  fixtures `tests/MeduziCrawlTests.cs` / `tests/MineFlayerCountdownTests.cs`. These
  fixtures now stub `FindHighPriestAmulet` alongside `FindMeduziCrawl` /
  `FindMineFlayerCountdown`, so both suites compile and pass again:
  `test_meduzi_crawl` `checks=25 failures=0` (`build/meduzi-crawl-20261007-181834-205`);
  `test_mine_flayer_countdown` `checks=26 failures=0`
  (`build/mine-flayer-countdown-20261007-181838-729`). Proven earlier isolated: a
  reconstructed pre-change `BossChildren.cs` (amulet helper and call sites removed)
  compiled green against both fixtures (`build/scratch-baseline/`). No further action
  needed from the coordinator here.

## Remaining native QA (NOT fixed; no PASS claimed)

1. Mimic: after admission, is the client `Eye Fire`/`vfx layer` frame actually correct?
   The mimic `ShadowObject` is excluded from the map by design, so the client shadow
   (`demonwall_shadow_001`) will still differ from host `boss_door_skull_shadow_*`.
   Needs a live paired capture.
2. HighPriest: does the mirrored amulet frame track host, and do `BossChildPath`-derived
   `left/right` style siblings stay collision-free? Needs live capture.
3. Dragun: 0xAD already mirrors the 29 authored children (verified). Remaining deltas are
   (a) host-private `DraGunThirdEyeController` particle "eyes" (no sprite entity; the
   `eyes animator` tk2d sprite stays `blankframe`) and (b) runtime-`Instantiate`d transient
   `IntroPoof*` intro sprites, which the hash-key protocol cannot express (no client-side
   counterpart key). Both need a NEW lane/spec if they are ever to be synced; the
   coordinator should decide whether that is in scope for a later candidate. No
   BossChildren change is warranted for these without such a spec.
4. Statue: distinguish 0xB6 intro-glare (works) from the combat red-eye retained VFX;
   decide whether the combat red-eye needs a new host-private-VFX lane.

5. **Cross-cutting harness break (NOT mine, needs owner)**: `tests/test_dragun_bridge.ps1`
   failed at compile on this round (`build/dragun-bridge-20261007-181919-157`) with
   `EnvironmentMethods.cs(128,21): error CS0103: 'environmentColumnRegressions'`. Root:
   `src/EtgMultiplayerEnvironment.cs` was edited at `18:09:11` (after the last green run
   `build/dragun-bridge-20261007-180433-116`) to add `private long
   environmentColumnRegressions;` (line 55), incremented inside `HandleEnvironmentState`
   (line 2534). The harness only extracts `private const (byte|int)` fields, so the new
   non-const field is undefined in the isolated compile. Fix belongs to the owner of
   `EtgMultiplayerEnvironment.cs`/that harness (e.g. capture the field in the extraction
   or make it a const). Not touched here (not my file).
