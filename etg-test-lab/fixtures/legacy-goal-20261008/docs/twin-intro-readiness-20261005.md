# Twin Intro Readiness Candidate

LOG1005-01 remains open. This change addresses two extracted-method
counterexamples, not a proven root cause of the uploaded standstill.
No game was launched or formal plugin deployed.

## Native Boundary And Repair

`BulletBrosIntroDoer.Update` owns initialization of both animators and both
shadows, then sets private `m_initialized=true`. Its `StartIntro` consumes the
sibling animator. `GenericIntroDoer.FrameDelayedTriggerSequence` can lock player
input before calling the specific intro callback.

The assembly selector previously could return the sibling's generic intro
before inspecting the twin-specific component later in the room list.
It now prepares the existing native visibility dependencies for every active
boss candidate, accumulates twin readiness across the group, then performs the
existing intro selection only when ready.

The new field access is read-only. It does not call the native initialization
method, write its fields, force an intro, move a player, or change door policy.
An unavailable field, disabled/inactive twin component, or unfinished native
initialization leaves selection pending.

The first candidate put readiness before visibility preparation. An additional
counterexample caught that ordering risk; the final two-pass implementation
prepares both actors before it returns pending. The fixture simulates visibility
activation and shadow creation, not Unity scheduling.

## Counterexamples And Verification

- `build/boss-intro-selection-20261005-034055-248`: original selector failed
  `FAIL twins cannot select sibling before native initialization`.
- `build/boss-intro-selection-20261005-034756-505`: intermediate candidate failed
  `FAIL unready twins still prepare both native visibility dependencies`.
- `build/boss-intro-selection-20261005-034822-745`: 78 checks and 23 mutations
  passed, including both ordering counterexamples. Six frozen current inputs
  and the generated extraction matched their manifest hashes.
- `build/boss-intro-native-il-20261005-035510-388`: 13 actual-DLL structural
  checks, including two removed-instruction mutations. Five frozen inputs
  matched their manifest and current files.
- `build/boss-assembly-doors-20261005-035048-212`: 71 checks, 16 mutations.
- `build/boss-bars-20261005-035048-459`: 41 checks, 10 mutations.
- Product `build_and_run.ps1 -BuildOnly`: BUILD-OK NOT-DEPLOYED.
- Existing ordinary Abbey runner:
  `build/real-play-20261005-035510-637/result.json`,
  `COMPILE_ONLY`, `launched=0`, `expectedWorldCount=7`.

The first IL check assumed a `ShadowObject` property and failed at
`build/boss-intro-native-il-20261005-035154-034`. The recorded native IL instead
uses `ldfld GameActor::ShadowObject`; the checker was corrected to that field.
This was a checker error, not a product failure.

IL checks validate instruction structure, not every branch or complete engine
execution. All verification here has `nativeUnityExecution=false`.

## Current Identity

| Input | SHA256 |
| --- | --- |
| src/EtgMultiplayerBossAssembly.cs | 0874505DEFED3A31F5B05EE5D4FD5BE3AEBAAAA000408E88B71818AE4FCEB2E6 |
| tests/BossIntroSelectionTests.cs | 30778F84118C091B07A034387DBA05B2D60EF6ABCC076E12DA1F79A0EA37F71F |
| tests/test_boss_intro_selection.ps1 | D6E555D0194A404F2C3AF51E2EF34E4487316788B84E9BAEFA5B92B6D0F40BF8 |
| tests/BossIntroNativeIlTests.cs | CFD5D6161A82A3752A69E9286EE18AB0B2FF79F51DF7AE6E42CF2B52483351F3 |
| tests/test_boss_intro_native_il.ps1 | A872A480A90AA964E123E79AC99BD49FBAD8CC7CF5CAEC2998574675A8979FB3 |
| build/EtgMultiplayerMod.dll (p100) | 0C924EED634D8E9A13CF7223D7C5FBF20053168A4F6C6EEEFFB0EBFE38F354CD |

The compile receipt retains the formal installed hash
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

## Remaining Acceptance

The uploaded H4440/C8580 logs do not identify the exact blocked assembly phase,
acknowledgment mask or twin initialization state. Their runtime DLL identity is
not established by this source snapshot. Readiness waiting also does not repair
a native initialization that never completes.

The frozen batch still needs ordinary-route evidence on both peers: visibility,
boarding, native twin intro, portrait/camera/input restoration, both damage
orders, native enrage healing and post-combat passage. Other bosses must retain
their existing behavior. Boss Rush visual checks cannot replace this normal-play
acceptance. No task is closed by these offline results.
