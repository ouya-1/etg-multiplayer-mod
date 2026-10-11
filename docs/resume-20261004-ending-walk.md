# Ending Walk Continuation, 2026-10-04

## Scope

### Latest: native interaction gate, 17:08

- Live run `build/real-play-20261004-164357-368` reached the upper chest after
  the side detour, then failed `FULLRUN native clockhair`. The user confirmed
  arrival without chest interaction. This does not prove ending completion.
- `decompiled/PlayerController.cs:8296` selects a native interactable with
  maximum distance `1f`; `decompiled/Dungeonator/RoomHandler.cs:3807` uses a
  strict less-than comparison, including unassigned interactables.
  `decompiled/ArkController.cs:616` returns `-1f` (no distance override).
  The probe's previous `1.3f` stopping threshold could therefore release
  movement before the chest was selectable.
- `tests/RealPlayFullRun.cs` now stops its chest walk only when the current
  room's native `GetNearestInteractable` actually returns that Ark instance.
  The existing input pulse, native opening sequence, timeout and observer
  cleanup remain; no direct interaction/teleport/victory invocation was added.
- Regression checks cover distance 1.2, strict distance 1.0, an unregistered
  target at distance 0.9, arrival and cancellation/timeout cleanup.
  `build/fullrun-navigation-20261004-170802-742` passed the complete suite,
  including a mutation restoring the premature threshold.
- `build/real-play-20261004-170818-631` compiled the probe only
  (`COMPILE-ONLY NOT-LAUNCHED`). The native-selector reference comparison
  generated CS0252; reference identity is intentional. No new live acceptance
  exists for this repair, and no GOAL item is closed.

The preceding session passed the previously failing ending roll, then timed out
with `Full-run walk to final chest`. The user's annotated route goes around the
scenery toward the upper chest. Teleportation and directly invoking victory are
not acceptable substitutes.

The workspace is authoritative. `git status --short` failed because neither the
project nor its game-directory parent is a Git repository. The original session
transcript was read only and was not resumed or modified.

## Implemented

- `tests/RealPlayFullRun.cs`: `WalkFullRunEndingChest` captures the current player
  body and subscribes `ObserveFullRunObstacle` before selecting the chest route.
  Scene entry had released the previous combat observer. Observed solid scenery
  now invalidates the cached path and participates in the existing path filter.
- The observer is removed from that same captured body in `finally`, including
  cancellation and timeout. Existing native callbacks are preserved.
- Native `CombatTick`, interaction-distance checks, and the original deadline
  remain unchanged. No player position, physics, pit support, or victory state
  is rewritten by this repair.
- `tests/FullRunNavigationTests.cs` and `tests/test_fullrun_navigation.ps1` cover
  attachment before selection, obstacle learning, side-route availability,
  movement through the existing driver, normal completion, cancellation after
  a body change, and timeout cleanup.

## Verification

- `build/fullrun-navigation-20261004-153328-060/`: regression and mutation suite
  exited 0. Four added mutations detect missing attachment, leaked attachment,
  cleanup on the wrong body, and an ignored deadline.
- `build/real-play-20261004-153346-016/`: probe compilation exited 0;
  `COMPILE-ONLY NOT-LAUNCHED`.
- `build/real-play-20261004-153445-216/`: live run launched with `-LaunchGame
  -UserAuthorizedLive -PrimaryDisplay -FullRun -FloorCount 5 -RoleCount 2
  -PerfCounters -ScreenshotCapture window -TimeoutSeconds 1800`.
  Result: rejected, both peers timed out walking to the final chest after
  reaching the ending. A observed `E_Stairs` at 1078.30 seconds with bounds
  `(354.9, 248.4)->(373.9, 269.1)` but continued upward at `(364.5, 262.4)`.
  Window capture is not evidence of an unobscured desktop.

## Stair Polygon Correction

The observer repair alone was insufficient. The enclosing rectangle allowed
upward movement as decreasing penetration even though actual stair pixels
blocked that direction. `FullRunCellAllowed` now tests native `ContainsPixel`
within the candidate player's expanded footprint, preserving empty regions
inside polygon bounds. It does not change game physics.

The navigation fixture now reproduces a hollow stair bounding box and checks
that upward movement is rejected while both lateral approaches remain allowed.
The fixture is synthetic, not a captured stair pixel mask. New probe compilation
passed in `build/real-play-20261004-155734-988/` (not launched).
Actual side-route traversal with this correction remains unverified.

`build/fullrun-navigation-20261004-160731-374/` passed the regression and
mutation suite, including the new `stair-pixel-mask-ignored` mutation. Replacing
the native pixel query with a solid rectangle fails the lateral-passage check.
This does not prove the actual ending geometry is traversable.

## Live Retest 16:08

`build/real-play-20261004-160845-723/` exited 1 with
`FRAME_HEARTBEAT_STALLED A` in the foyer, before floor one. It used the same
primary-display, room-camera, native-backend, window-capture, five-floor
two-role configuration. This is not an ending traversal result.

The A dump was inspected offline using the installed CDB debugger; no debugger
was attached to a running game. `A/stall-analysis.txt:68` shows the main thread
waiting in `ntdll!NtWaitForSingleObject` through Unity.
`A/stall-analysis.txt:438` shows a different thread in
`d3d11!CResource<ID3D11Resource>::Map<0,4>` with AMD driver frames above it.
The debugger exited normally. Symbols timed out for one store, and the dump
has only registers, stacks and partial memory; this is not proof of causality.
External window capture therefore has not eliminated the observed stall class.

The finalization report records both GAME and both CAPTURE processes disposed
without failures. All five audited formal files have unchanged hashes. The
experience report contains no floor-ready timing/GC samples and zero enhanced
actions; it cannot satisfy performance or Steam acceptance. No items closed.

## Live Retest 16:29

`build/real-play-20261004-162930-881/` also exited 1 before floor one.
The runner reported `FRAME_HEARTBEAT_STALLED B`, but this is a different
observed failure from the preceding render wait:

- `B/player.log:132` records `Crash!!!`.
- `B/player.log:238` begins a native Mono stack with `mono_string_equal`,
  hash-table lookup and `mono_ldstr`. The managed portion passes through
  `System.Activator` and `InControl.InputManager:AddDeviceManager<object>`,
  `InControl.InputManager:SetupInternal`, and `InControlManager:OnEnable`.
- Offline CDB analysis in `B/stall-analysis.txt:76-83` places the main thread
  in `NtUserWaitMessage` / `DialogBox2` / `MessageBoxW` under Unity. It was
  waiting in a crash dialog when the heartbeat dump was taken.
- An earlier x86 XInput plugin load warning is adjacent evidence, not proof
  that it caused the crash. Do not conflate this with the earlier D3D11 Map
  wait. Input-device initialization and early test hooks need investigation.

The product used was the newly built candidate, SHA256
`CC4C47B5A56881499997C6B66365E7254DA6480E431AF38B7EBBB8867932FA53`.
Both GAME and CAPTURE pairs finalized without reported failures. All five
formal-file hashes remained unchanged. No actual ending traversal evidence
was produced; Spent and Four Pillars acceptance also remain open.

### Input Initialization Follow-up

- The same x86 XInput load warning appears at
  `build/real-play-20261004-153445-216/B/player.log:122`; that run reached
  the ending. The warning alone does not discriminate the crash.
- Native `decompiled/InControl/InputManager.cs:178-194` attempts native
  input, then XInput when enabled, and finally the Unity device manager.
  `decompiled/InControl/UnityInputDeviceManager.cs:31-35` constructs profiles,
  queries joysticks and attaches devices. The generic
  `AddDeviceManager<object>` crash frame does not identify the concrete
  manager, so attributing it specifically to XInput is unproven.
- No direct references to `InputManager`, `XInput`, `SetupInternal` or
  `UnityInputDeviceManager` were found in product source or the searched
  `Probe*.cs` / `RealPlay*.cs` tests (apart from unrelated dfInputManager
  comments). `tests/ProbePlatformIsolationPatcher.cs` rewrites its explicit
  Steam API allowlist in `Assembly-CSharp-firstpass.dll`, not an InControl
  target. This is a scoped source check, not proof against indirect effects.
- No input support was disabled and no native game files were replaced.
  Root cause remains unresolved.

These checks do not close any of the 67 open product acceptance items.

## Four Pillars Follow-Up

`build/user-feedback-20261004-115439/original.png` shows red eye effects on the
host's four statues and no corresponding effects on the client. This remains
failure evidence, not an accepted visual fix.

Native `decompiled/BossStatuesIntroDoer.cs:191` obtains each statue after its
ghost animation finishes. Lines 192 and 193 spawn `eyeVfx` at its two
`transformPoints` with `keepReferences: true`. The native pool is destroyed by
`OnBossCard` and `EndIntro`. This is a dynamically spawned effect, not simply a
body tint.

Current `src/EtgMultiplayerBossChildren.cs` follows the two explicit reparented
`landVfx` and `attackVfx` references, but caches its part map and does not follow
the room intro's dynamically spawned eye pool. The existing retained-pool
observation and render-only replay in `src/EtgMultiplayerBeholsterCharge.cs`
provides a pattern to inspect before implementing eye-effect replication.
No four-pillar product repair was made in this continuation yet. Any repair
must verify source identity, visibility, frames, position, destruction at the
boss card, and cleanup without starting client gameplay AI.
