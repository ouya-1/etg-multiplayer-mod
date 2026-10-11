# R83 Wallmonger Investigation

No native acceptance or task closure. All 83 statuses remain unchanged.

## Current Evidence

Source: `decompiled/DemonWallDeathController.cs:27`.
The native death entry marks floor cells occupied, leaving two central columns,
and sets the reward pedestal location. Its coroutine explicitly sets
`persistsOnDeath = true`, calls `DeathAnimationComplete`, toggles every pixel
collider, reinitializes the body and registers overlapping ghost exceptions
before destroying AIActor, HealthHaver and BehaviorSpeculator components.
The remaining body is not by itself evidence of a cleanup bug.

`decompiled/PhysicsEngine.cs:2298` registers exceptions in both directions for
the bodies overlapping at that time. This does not prove the R83 player was
covered or that an exception remained valid during the failed route.
The recorded enabled post-death collider and collision callbacks still need
runtime attribution. No collider, occupancy flag or exception was changed.

`tests/RealPlayFullRun.cs:1793` checks enabled obstacle solid pixels and allows
limited escape through `FullRunObstacleAllows`; it does not query the native
ghost-exception list. That is a possible model mismatch, not yet a demonstrated
cause of the host failure. Do not bypass obstacles on that inference.

## Diagnostic Change

R83 client log had only:
`boss death show failed: Exception has been thrown by the target of an invocation.`

`src/EtgMultiplayerBossDeath.cs` now includes GUID, selected controller type,
body token and the complete exception chain/stack. Controller selection,
invocation, authority behavior and retirement paths are unchanged. The next
matching failure must be attributed from the actual inner exception; no
controller-specific fix is claimed.

`tests/test_boss_death_diagnostics.ps1` extracts the real log expression.
PASS: 9 checks, including a thrown inner exception with native-entry sentinel
and stack frame, missing controller and the old outer-message counterexample.
This does not execute Unity or the retirement path.

`build_and_run.ps1 -BuildOnly`: BUILD-OK NOT-DEPLOYED, warnings but no errors.
Candidate (includes earlier Gull shadow transfer):
`9E0D2B5529E17B79E32491EF269C7B67D4038C834D6022A509ADD525FDDE7564`.
Formal plugin remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
The audit review hash still refers to the older reviewed candidate. No new
freeze or live launch was performed; an incremental review is required first.

## Read-Only Ghost-Exception Navigation Candidate

Subsequent source verification at `decompiled/PhysicsEngine.cs:1592` confirms
that either body's native ghost exception selects the frame-specific collision
exception path. At line 1817 the engine removes ghost exceptions once no
collidable overlapping pair remains. Collision callbacks and zero intermediate
movement therefore do not alone establish that no ghost exception existed.

`tests/RealPlayFullRun.cs` now queries
`body.IsGhostCollisionException(playerBody)` and the reverse direction when
testing an observed obstacle. Only an existing exception for the actual player
allows planning through it. No native exception, collider, occupancy, transform,
door, ready flag or completion assertion is changed. Ending hazards are still
checked first. Native physics continues to govern all actual movement; if a
planned path outlives an exception, collision remains authoritative.

`tests/test_fullrun_ghost_obstacles.ps1`: PASS 11 focused checks and one old-logic
counterexample. Covers each direction, revoked exceptions, unrelated participant
and obstacle, missing player/body, disabled collider, ending hazard and no
exception-list mutation. Uses extracted actual cell and pixel-clearance methods,
not Unity physics. The existing navigation fixture's body stub gained the same
read-only query for compilation compatibility; its full legacy suite was not
rerun. No water regression was run.

This establishes a planner/native-rule mismatch, NOT the R83 failure's root
cause. R83 did not record the ghost pair at failure. The complete fixture has
not yet been recompiled after this edit and native traversal remains pending.
Product DLL identity above is unchanged by these test-only changes.
