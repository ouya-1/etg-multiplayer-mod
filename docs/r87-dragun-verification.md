# R87 Dragun — verification (NOT an implementation)

Worker `term_bb48b142-f9b8-4ec2-9d41-f41fced2c231`.
Task/dispatch: `task_62ac4ef2869b` / `ctx_a6078f26f501` (settled, succeeded).
Scope: Dragun (`465da2bb086a4a88a803f79fe3a27677`) under the shared BossChildren path.

This file exists because the round-3 follow-up asked for a Dragun implementation. Recon
**disproved the premise**: there is no bridgeable Dragun-only entity that the existing
0xAD channel does not already cover. So this file records the verified findings and the
honest limitations instead of a fabricated module. The consolidated audit, including the
same Dragun section, is `docs/r87-boss-parts-worker.md` (Issue 3 + Remaining native QA
#3); no source file was changed for Dragun.

## Evidence base

Authoritative live run `build/real-play-20261007-161135-942/` (A = host, B = client),
Dragun `id=0`, client replica name `EtgmEnemy_0`, floor 5 `DraGunRoom01`.
Frames `A|B/enemy-visuals/bossrush-frame-w5-r1-001..081(082).png.json`.
`sampledUtc` aligned within ±2 s (e.g. A `...-050` 16:32:23 vs B `...-050` 16:32:21).
Host `renderer.enabled` reads are sampled/transient and must not be over-interpreted;
the stable signals are sprite identity + `active`.

## Verified findings

1. Dragun IS admitted to 0xAD. Both A and B `player.log` contain, identically,
   `boss children mapped id=0 guid=465da2bb086a4a88a803f79fe3a27677 count=29 valid=True`;
   zero `boss children rejected map` lines on either end. The client count gate
   `bool valid = packet[6] == children.parts.Count` therefore **passes** (no host2/client4
   divergence for Dragun).
2. The host map is exactly the 29 authored children (A `...-050` full dump): actor body,
   `IntroDummy`, `TransitionDummy`, `DeathDummy`, `Heart`, `Neck/neck piece 1..4`,
   `Neck/head`, `Neck/head/eyes/eyes animator`, `Neck/head/tongue`, `Wings`,
   `LeftArm/{LeftShoulder,LeftArm(1..6),LeftHand}`,
   `RightArm/{RightShoulder,RightArm(1..6),RightHand}`.
3. The client mirror is real, not metadata. B `...-050` (57 rows) = 1 actor row + 28
   native-child rows (all `rendererEnabled=False`, hidden by `TickBossChildren`) + 28
   client-only `mirrored-boss-child` rows (`EtgmBossChild_0_<uintkey>`). Exactly one mirror
   is shown: `EtgmBossChild_0_1197081024 = dragun_transhit_003` (the `TransitionDummy`
   mirror), matching the host at that instant. The per-part `shown` bit tracks host
   `renderer.enabled && activeInHierarchy` across body / intro / transition / combat.

## Residual deltas that the current design cannot mirror (NOT implemented)

1. **"Eye effects differ"** — the host eye effect is the host-private
   `DraGunThirdEyeController.particleSystems` (`ParticleSystemRenderer`s) keyed off the
   active dummy/attach point. The host `eyes animator` **tk2d sprite** stays `blankframe`
   throughout, so **no sprite entity exists to carry the difference**. A sprite-key bridge
   cannot represent particles; a particle replay would need a new resource-identity
   protocol and is outside BossChildren scope.
2. **"Introduction effects differ"** — the native `DraGunIntroDoer` `SetActive`
   choreography is irrelevant to the sprite result (the map's `shown` bit already
   reproduces which persistent part draws). The genuinely unmirrored part is the
   runtime-`Instantiate`d one-shot `IntroPoof*` / `VFX_DraGun_IntroHandPoof*(Clone)`
   sprites: they are **host-only** objects with no client-side counterpart key, so the
   hash-key protocol cannot address them (the client cannot resolve an unknown key).

## Decision

No Dragun source change was warranted or made. Both residual deltas require a NEW
lane/spec (particle/transient-resource identity) and coordinator sign-off; they are
recorded in `docs/r87-boss-parts-worker.md` Remaining native QA #3. This is a documented
limitation, not a fix, and no native visual PASS is claimed.
