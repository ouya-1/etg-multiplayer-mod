# Gull Corpse Shadow Candidate

R83 client logged `GULL OUTRO failed: System.InvalidOperationException: Gull resource rejected enemy=0 part=1`.
Part 1 is the shadow. The rejection message alone does not distinguish absent
template from mismatched collection or sprite definition.

Native `decompiled/AIActor.cs:3154` transfers the existing `ShadowObject` to the
corpse when `TransferShadowToCorpse` is set. Client `BuildNativeCorpse` omitted
this operation. The old Gull fixture pre-attached a shadow to the corpse and
therefore did not cover the native ownership transition.

`src/EtgMultiplayerDeathFx.cs` now transfers that exact object, gated by the
native flag, a valid actor/corpse and a corpse sprite, before follower/Gull
registration. No prefab clone, native AI, death trigger or authority operation
is added. Resource validation and stream lifetime limits remain unchanged.

## Evidence

- `build/gull-outro-20261007-120125-969/result.json`: 227 checks, 29 rejected
  mutations, existing eight runtime wiring checks. Actual product helper is
  extracted and compiled with the full Gull renderer and codec.
- The missing-transfer mutant fails both ownership and transferred-shadow
  resource-validation/100-crow drawing checks. The unmarked-transfer mutant
  fails preservation of an actor whose native transfer flag is false.
- `build/native-corpse-capture-20261007-120254-147/result.json`: adjacent
  ownership/capture suite passes 106 checks and 24 mutations.
- `build_and_run.ps1 -BuildOnly`: BUILD-OK NOT-DEPLOYED.
- Candidate DLL SHA256:
  `5B13F7E78E851627C858B589EA7882779AA95E562F7025F7B61F4056EDF2F4A7`.
- Formal plugin remains
  `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

## Limits

Engine stand-ins are not Unity execution. Their parent field does not maintain
the child collection, so the test explicitly mirrors child enumeration only
after verifying that the product changed the parent. Native hierarchy lifetime,
serialized Gull flag/resources and paired rendered outcome still need a new
frozen run. The R83 rejection is consistent with this omission, not yet proved
fully explained by it. No visual task is closed.

The audit's reviewed product hash intentionally remains the previous reviewed
candidate until the next incremental source review. Do not launch from the old
R83 freeze using this rebuilt DLL. Wallmonger reward-route failure and all other
open GOAL requirements remain in scope; 16 closed and 67 open are unchanged.
