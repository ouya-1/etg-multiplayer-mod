# R88 Throne Navigation Candidate

## Status

Fixture-only candidate after the terminal R88 walk failure. No product
source changed. No formal plugin was deployed and no new game was launched.
The original `build/real-play-20261008-054821-285` remains FAIL; the target
bosses on floors 2-5 were not covered. All 83 task statuses remain unchanged.

## Native Evidence

Read-only `tools/inspect_bullet_king_obstacles.py` records bundle hashes and
exact native objects in
`build/bullet-king-obstacles-20261008-062037-331/assets.json`.
It does not run Unity or view images.

- BulletKingThrone: GameObject `7045633016025150221` in
  `CAB-42ab63df5f6567654c12f066d52a9200`; MajorBreakable
  `8820497490819318691`, 50 HP, zero damage reduction, not explosion-only,
  destroyed on native break, `throne_burst` animation, no item reward.
- Its collider uses the authored `throne_landed_001` bagel frame. The
  extracted sprite collider vertices are not the complete native solid-pixel
  mask. Rounded R88 bounds still do not prove exact gap clearance.
- BulletKingWall_layer_003: GameObject `465898218751196140` in
  `CAB-c08bb01b886a371577487435434d15c0`. Native
  `BulletKingWallOpenDoer.OnBossKill` disables its middle colliders 4/5.
  The fixture does not call that method or change those colliders.

Native `MajorBreakable.ApplyDamage` owns HP and break behavior. This supports
trying ordinary gun input against the observed throne; it does not prove
that throne destruction resolves the R88 path failure.

## Candidate

`tests/RealPlayFullRun.cs` adds
`FireFullRunThroneObstacle(string phase, int enemies)`, called after
`CombatMoveTo` in `tests/RealPlayCombat.cs`.

The helper admits only host A during FullRun walking, with zero enemies,
a cleared boss room and an exhausted path. It requires a previously observed,
active, colliding `BulletKingThrone`, a live native MajorBreakable accepting
ordinary bullets, a finite target within six units in the same valid room,
and the existing barrel fire guard. Native loading, input override,
dodge/fall/ghost/death/downed state, input acceptance and gun/module checks
remain gates.

It aims the current gun, stops fixture movement and uses the existing
`CombatTrigger` with reload/cooldown checks. It never calls ApplyDamage,
Break, Destroy, door-opening, teleport or progression methods. HP, damage,
break animation and destruction remain native. The 0.1 collision margin,
asymmetric footprint, escape rules, 75-second timeout and native pathfinder
algorithm are unchanged.

## Verification

- `build/fullrun-navigation-20261008-063551-490`: 918 checks, 329 caught
  mutants, including 35 new throne admission/input mutants. All six
  input snapshots match current sources. The runner now requires each
  mutant to exit normally with code 1 and its expected failure. These are
  fail-fast cases, not 918 checks executed by every mutant.
- `build/real-play-20261008-062911-423`: existing unified runner
  COMPILE_ONLY, zero launches, 49 input hashes verified, five formal files
  unchanged, no save-audit changes/failures and no owned processes.
  Real game-assembly compilation passed. This is not native execution or
  proof of live-run isolation.
- Compile-only fixture:
  `51719A093BCB37BDDDDD5F58CB03A556A73C90F365031B23A9ACEC97FB672339`.
  Unchanged protocol113 product:
  `4820511B1CFF8C6D13EB35F5C24124B866A9CADB5CF9B36E0EE1DBD1C9305D86`.
- `build/bossrush-probe-20261008-063300-454`: 153 checks and 29 mutants.
  Independent re-execution confirmed normal exit 1 and the expected failure
  for all 29, recorded in `independent-mutation-audit.json`.

Preserved failed attempts: `fullrun-navigation-20261008-062529-313` exposed
an incorrectly initialized FullRunMode in the fixture;
`fullrun-navigation-20261008-063155-096` exposed the out-of-bounds case
also matching the fixture's wrong-room sentinel. The repaired fixture
tests those gates independently. Neither product guard nor assertion
was removed.

## Remaining Gate

Review and freeze the updated fixture and inputs before using the existing
unified runner again. A new runtime fixture hash must be recorded separately
from this compile-only receipt. Native shots, HP reduction, native break,
unforced passage and later-boss coverage are still unverified. Ordinary
gameplay, hidden routes, NPCs, statistics, performance, real networking and
the known smoke/trail bandwidth gaps remain part of the full objective.

## Pre-Freeze Review

The actual `CombatTick` call order, `CombatTrigger` edge handling and throne
helper were reviewed together. The helper changes the fixture's existing input
flags; native input consumption, actual shots and destruction remain runtime
questions. No native damage, collision or progression override was found.

All 262 product source hashes still match the protocol113 build above. The
navigation gate's six source/snapshot pairs and its separate generated
`NavigationMethods.cs` hash were verified. Compared with the R88 freeze, the
runtime fixture changes are confined to `RealPlayCombat.cs` and
`RealPlayFullRun.cs`; the other changed existing files are the navigation
fixture/runner and documentation. Added read-only asset/postrun audit tools and
reports do not enter the game plugin.

The existing compile-only fixture and matching Boss Rush gate are accepted as
offline prerequisites for a new diagnostic freeze, not native acceptance.
Use the existing freeze script and unified runner, retain full-unlock inputs
for both roles, and verify the new launch's separately compiled fixture hash.
