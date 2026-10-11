# Meduzi Rotating-Shot Muzzle Candidate

## Native Failure And Resource

The user observed rotating-shot muzzle flashes around Meduzi on the host,
but not on the client, during R87. This is separate from the previously
accepted underground presentation and rewards.

`SpinAttackBehavior` uses the default bullet's `MuzzleFlashEffects` pool and
calls `SpawnAtLocalPosition` at a host-selected position. It does not request
`keepReferences`, so polling `VFXPool.ForEach` is not a capture path for this
effect. `VFXComplex.InternalSpawnAtLocation` adjusts sprite height, rotation,
parenting and scale after `SpawnManager.SpawnVFX` returns.

Read-only UnityPy inspection through `tools/inspect_meduzi_muzzle_assets.py`
identified Meduzi's authored object as path ID `6659685113477447687` in
`CAB-42ab63df5f6567654c12f066d52a9200`. The three bullet-bank entries reference
`VFX_Magnum_Flare_NoLight`, path ID `-5937617717177976043`, in that asset.
The resource has one root tk2dSprite with renderer, animator and
SpriteAnimatorKiller; it has no child object or particle renderer.

## Implementation

`EtgMultiplayerMeduziMuzzle.cs` observes the exact Meduzi actor, default
bullet pool, authored prefab and native runtime instance. A scoped prefix
and finalizer around `VFXPool.SpawnAtLocalPosition`, plus the existing
four-argument `SpawnManager.SpawnVFX` observation point, capture the sprite
after the native call has finalized its presentation. Nested scopes and
native exceptions restore the preceding scope; the native exception is
not suppressed.

The existing charge sprite channel carries kind `MeduziMuzzle = 3`.
Owner and sprite limits remain 32 and 16. The client resolves the exact
authored resource and creates a pure sprite view, preserving native tilt.
It does not instantiate the combat prefab, execute animation events,
retain native pool objects, or choose random muzzle positions.

The new kind changes the accepted protocol contract despite leaving the
record layout unchanged. The next batch needs a protocol revision and a
fresh review/build/freeze. The frozen R87 protocol112 DLL does not contain
this candidate.

## Evidence And Limits

- `build/beholster-charge-20261007-222537-790`: 247 checks, 33 compiled
  mutants, ten integration guards and shipped-game/Unity API compilation.
  Tests exercise actual capture, codec, replay and pure view, including
  finalized pose/frame, nested exceptions, wrong owners/pools/prefabs,
  pooled reuse, disappearance, capacity, reset and actor replacement.
- `build/enemy-laser-sights-20261007-222537-800`: 194 wire and 72 runtime
  checks, nine integration guards and 17 compiled mutants.
- `build/statue-eye-wire-20261007-222538-327`: 13 adjacent checks.

These are offline tests and reference-assembly compilation, not native
Unity rendering. Same-entity, near-time host/client rotating-shot sequences
must still establish the muzzle positions, frame progression, appearance
and disappearance. No native acceptance, deployment or goal closure is
claimed.
