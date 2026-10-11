# R89 Victory Input Ownership

## Failure And Boundary

R89 `build/real-play-20261008-065232-350` remains terminal FAIL.
`B/realplay.log:41219` reports `Combat requires native damage enabled`
with `settlementFinalized=True`, `victoryRequested=False` and
`overridden=True`. B accepted final settlement
`dee7a6d2b95f4eae9a7efd5d25a6cc61`, revision13755, freezeTick77796,
commitCut1445, membership2, integrity1. `A/realplay.log:39679` records
the native victory callback. B did not receive that local callback.
Per-peer elapsed times are not a common clock.

The product's accepted final settlement calls `FreezeLocalRunControls`,
which owns input and enables protection. The fixture instead required a
local native callback on every peer before releasing combat input. Its
next `CombatTick` therefore rejected the product-owned protection.

## Candidate

`tests/RealPlayBossRush.cs` changes only the fixture's victory ownership
and terminal predicates:

- Require Boss Rush's final stage, current product world5, active session,
  non-loading manager, exact primary player/current room, Dragun room
  marker and zero remaining combat enemies.
- Require a live health component and neither native death nor local
  downed state. Even a valid final victory receipt cannot bypass the
  existing survival assertion on any peer.
- Host A still requires its native victory callback. Pending settlement
  may own input, but cannot complete the route. Final defeat cannot own
  victory input even if a pending flag remains set.
- A configured client requires accepted final settlement with reason2.
  A local callback is neither fabricated nor required.
- Completion additionally requires the final victory result to be visible.
  The shared ownership predicate prevents terminal checks bypassing the
  current room, world or live-enemy guards.

The existing fight branch releases forced fire, aim, movement and holding
only at this boundary. `CombatTick`'s native-damage and downed assertions
are unchanged. No health, protection, settlement, callback, enemy, door or
floor state is written by these predicates. No product source was changed
for this fixture correction.

## Verification

Existing runner COMPILE_ONLY:
`build/real-play-20261008-080836-026`, launched0.
Fixture SHA256:
`2F5EEE38C60125A126F96E10851466DB7E137072C986FBA2A4EB73B39C9DE990`.
Product remains protocol113:
`4820511B1CFF8C6D13EB35F5C24124B866A9CADB5CF9B36E0EE1DBD1C9305D86`.
It predates the separate Bashellisk diagnostic source changes and is not
a new candidate build or freeze.

`tests/test_bossrush_probe.ps1 -ProbeRun build/real-play-20261008-080836-026 -Mutations`
passed in `build/bossrush-probe-20261008-080900-916`:
162 existing probe checks / 29 legacy fail-fast mutants, plus 69 victory
checks / 34 complete mutants. All new mutants exited1, completed all69
checks and produced their expected assertion failure. Nine original and
snapshot input pairs matched their hashes at independent audit.
The earlier 58-check /31-mutant runs passed but lacked the valid-receipt
plus dead/downed counterexamples. The final candidate adds that boundary
and retains all prior assertions. Manifest selection for the optional
`BeforeRealPlayProbe.dll` snapshot was also corrected.
`build/bossrush-manifest-20261008-080703-182` executes the actual manifest
loop with differently hashed current/old fixtures: the named snapshot
passes, and the old same-basename mapping fails. This is not execution
of the full optional historical reflection-arity counterexample.

The new fixture compiles the actual victory helpers, existing fight
branch and actual combat guard prologue. It covers B/C/D final receipts,
host pending/final provenance, input release, protection preservation,
valid final receipts with native death/local downing on all four roles and
wrong route/world/room/player/roster/enemies/reason/loading rejection.
It does not execute the full native combat loop or network receiver.
Mono.Cecil checks the compiled fixture's call sites, predicate state
writes and forbidden bypass calls. Neither is native Unity execution.

Adjacent `tests/test_fullrun_navigation.ps1` passed918 checks /329 mutants
in `build/fullrun-navigation-20261008-075751-791`. COMPILE_ONLY save audit
reports no changed, missing, added or metadata-changed entries and no
failures. All five formal file hashes match before/after and the current
files. The first ad hoc audit incorrectly read the after-record's absent
`Hash` property; checking its actual `before`/`after`/`unchanged` schema
and current hashes passed. Formal plugin hash remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
Unchanged files are not OS isolation proof.

## Still Open

No game was launched, old session resumed, formal plugin deployed or
native victory acceptance claimed. Verify this fixture with the remaining
concentrated repairs after source review and freeze through the existing
unified runner. R89 visual failures, ordinary/hidden progression, NPCs,
statistics, performance and real-network requirements remain open.
All83 tasks retain their prior status:16 closed,67 open.
