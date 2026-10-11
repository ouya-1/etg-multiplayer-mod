# R81 Companion Admission

Candidate implemented; native regression pending. No GOAL entry is closed here.
Protocol 108 adds silent retirement flag 0x04 on the existing enemy removal message.
The native companion stream (0x9E/0x9F), recovery formats and R78 activation contract
are unchanged. No formal plugin deployment.

## Matched Defect

R80 `build/real-play-20261007-004023-376`:

- `A/realplay.log:19181`: entity 9, GUID `fe51c83b41ce4a46b42f54ab5f31e6d0`,
  native `Pig(Clone)`, health 19500, `companion=True`.
- `B/realplay.log:17719`: same entity/GUID/position, `EtgmEnemy_9`,
  `companion=False`. Meduzi exit is unsealed and connected but has one combat
  enemy, so the unchanged strict gate fails `combat-enemies-remain`.

Native `CompanionItem.CreateCompanion(PlayerController)`,
`ActiveSummonItem.CreateCompanion(PlayerController)`,
`CompanionSynergyProcessor.CreateCompanion(PlayerController)` and
`MulticompanionItem.CreateNewCompanion(PlayerController)` call
`Object.Instantiate<GameObject>(GameObject, Vector3, Quaternion)` before
`CompanionController.Initialize`. The IL contains respectively 1/2/1/1 calls.
Consequently an OnEnable observer cannot assume initialized companion ownership
already exists. The old enemy admission guard also had no later conversion check.
The R80 evidence proves wrong affiliation across peers, not the exact initial
component contents of the prefab.

## Product Changes

- `src/EtgMultiplayerCompanionAdmission.cs` replaces only those exact native
  Instantiate call sites with a same-signature wrapper. Native Instantiate still
  executes once. Product OnEnable admissions are deferred synchronously until the
  returned GameObject is known; only that exact object is suppressed. Unrelated
  nested actors still pass through normal admission.
- Thread-static scopes restore their predecessor in `finally`. Current plugin,
  session, role floor and reset generation guard callback flushing. Native
  exceptions survive observer and logging errors. No depth-reset workaround,
  GUID exception, blanket actor suppression or native gameplay replay.
- `src/EtgMultiplayerMod.cs` checks deferred admission and actual owner/controller/
  player-list affiliation before client exile. Snapshot retirement checks run
  before null/dead branches, so conversion followed immediately by death cannot
  be counted as a kill or generate a death descriptor/corpse.
- `src/EtgMultiplayerWorld.cs` directed definition requests also check conversion.
  Shared `BuildEnemyRemovalPacket` emits exactly flag 4 for retired companion
  enemy IDs, never ORs it with death flags. A bounded exact per-floor
  `TombstoneLedger` preserves this semantics after actor removal and timestamp
  expiry. World reset clears the ledger and advances admission generation.
- The actual client removal handler buries the old ID and clears pending rebuild
  queues, then removes only the enemy replica and its owned presentation. It does
  not call death animation, corpse grace, native death, reward or kill accounting.
  Duplicate removal increments the retirement counter only once. The separate
  native companion and its gameplay remain intact.
- Removal validation accepts exact `8 + 3 * count` bytes with flags 0..3 or 4.
  Protocol 107 peers are rejected by the existing version gate rather than
  interpreting flag 4 as an ordinary death.

## Offline Evidence

All results below have `nativeUnityExecution=false`.

| Evidence | Result |
| --- | --- |
| `build/companion-admission-20261007-012513-360/result.json` | 310 checks, 22 compiled/completed expected-failure mutants, 6 wiring checks |
| `build/companion-admission-native-il-20261007-012614-887/result.json` | 23 checks against native and intermediate product assemblies |

`tests/test_companion_admission.ps1` compiles unchanged product admission and
tombstone sources plus extracted actual sender, directed request and receiver
methods with engine stubs. It drives host/client creation, nested actors,
exceptions, floor/reset guards, late conversion including already-dead actors,
repair before/after sweep, duplicate removal, ordinary enemies and every flags
byte. The snapshot branch ordering and installer are additional source wiring
checks. These do not execute the full Unity snapshot loop.

`tests/test_companion_admission_native_il.ps1` checks exact native signatures,
generic overloads, call counts, initialization ordering, contract mutations and
compiled product finally/admission/retirement wiring. Final candidate assembly
checks must be repeated after the versioned combined build.

The earlier worker's 35-check truth-table suite did not exercise actual hooks or
sender/receiver paths and was superseded, not accepted. Its historical result
directory is unchanged.

## Remaining Gates

Freeze the reviewed combined candidate and use the authorized native runner.
Require absent duplicate enemy registration, preserved real companion gameplay,
strict Meduzi egress on both peers, and no silent-retirement death effects.
This does not close broader companion, four-player, fault/reconnect or visual
requirements. Gull corpse provenance and render-camera diagnostics are separate
R81 changes and still need paired native evidence.
