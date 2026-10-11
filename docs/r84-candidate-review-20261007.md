# R84 Candidate Review

Candidate product:
`9E0D2B5529E17B79E32491EF269C7B67D4038C834D6022A509ADD525FDDE7564`.
This is an incremental source review, not native acceptance.

Compared every entry in
`build/bossrush-batch-20261007-111638-815/source-manifest.json` against current
files. None missing. Nine entries changed: product DLL, GOAL, test guide,
BossDeath, DeathFx, FullRunNavigationTests, GullOutroTests, RealPlayFullRun and
test_gull_outro. Enumeration of src/tests/tools/docs found five additions:
the two focused diagnostic/navigation tests and the Gull-shadow, R83-result,
and Wall-death documents. This review document was added afterward.

Reviewed all six changed code/test diffs:

- DeathFx transfers the exact existing actor shadow only when native
  TransferShadowToCorpse is set and the corpse has a sprite, before follower
  registration. No authority or resource-validation bypass.
- BossDeath logs the full exception, GUID, controller and token. Invocation
  and retirement are unchanged.
- FullRunCellAllowed reads either direction of an existing native ghost
  exception for the actual player. No collider or exception mutation.
  Native physics still controls movement and ending hazards remain checked.
- Navigation stub adds the native query; Gull tests now start with the
  shadow parented to the actor and test transfer before registration.
  The extracted-helper test includes missing/overbroad-transfer mutants.

Matched earlier evidence: Gull 227 checks/29 mutants/8 wiring checks at
`build/gull-outro-20261007-120125-969`; native corpse capture 106 checks/24 mutants
at `build/native-corpse-capture-20261007-120254-147`. Current focused reruns:
ghost obstacles 11 checks/one old-logic counterexample and death diagnostics
9 checks passed. The assembly-walk regression also completed successfully.
These are stand-ins/source tests, not native execution.

All 83 existing task rows and scenario assignments were reconsidered for this
delta. No closure or scenario-readiness change follows: shadow ownership affects
ordinary native corpses as well as Gull; diagnostics do not fix the underlying
death exception; ghost-aware planning has not established the R83 root cause.
Normal gameplay, hidden floors/Old King, NPCs, special enemies, statistics,
performance and real networks remain in scope. SAFE-01 stays stopped.

Next gate: complete unified fixture compilation, its process/formal/save audits,
then a fresh freeze and paired native evidence. Never reuse R83's old product
snapshot to describe this candidate. Formal plugin deployment is not authorized.

## Complete Fixture Gate

`build/real-play-20261007-122010-824`: COMPILE_ONLY, zero launches and zero
owned processes, no cleanup failures. Complete fixture hash:
`6E59B98EF212362FC6EFB856E0782E469A7C7982FDEE461810C14EEC105CB461`.
Used the existing runner with five-floor/two-role BossRush, seed 892748981,
Direct, bounded/source/single/glcore/room/product/window, 1800 seconds and the
explicit payment exception. Both save inputs are the full-unlock directory.
LaunchGame and UserAuthorizedLive were omitted.

Inspected result, process-finalization, formal-files-after, save-after-audit,
experience report and fullrun-coverage. All five formal files are unchanged;
save added/missing/changed/metadataChanged/failures are empty. This is not
storage isolation proof. Experience has no runtime samples and full coverage
is UNCOVERED, as expected for zero launches.

`build/bossrush-probe-20261007-122043-648`: 153 checks and 29 mutation checks
passed against this full fixture. Goal audit: 128 checks, 83 tasks, 16 closed.
Compilation is now complete; fresh freeze and native verification remain.
