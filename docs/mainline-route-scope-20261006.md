# Mainline Route Scope

## User Direction

Water/barrel/extinguishing acceptance remains closed. Do not run dedicated
retests or resume remaining water scenarios from the previous freeze.
Abbey native entrance prerequisites remain required, without reopening barrel
acceptance. Loading, scene boundaries and weak networking are the next focus.

## Changes

- `RunCombatFloor` no longer calls the controlled water fixture at all.
- Natural fireplace routing is called only for FullRun Abbey world one.
  The iterator also rejects non-Abbey routes.
- Mainline skips fireplace finalization, so it does not manufacture missing
  fireplace evidence or let that branch block combat completion.
- The unified launcher rejects the retired `-WaterFixture` switch before
  creating a run or launching processes and no longer emits its game argument.
- Current machine entries and manual omit the switch. The replacement batch
  config has only Mainline Weak80/Direct, using the existing native runner.
  Historical snapshots and all 83 task IDs remain unchanged.

## Offline Evidence

- `build/fullrun-route-scope-20261006-155922-017/`: 64 compiled checks of
  the actual call, entry and finalizer predicates. FullRun/non-FullRun,
  Mainline/Abbey and worlds 1/2/5/7 are exercised without any water operation.
  Caller scanning rejects a controlled fixture call and the actual launcher
  rejects the retired switch. This is source-scope validation, not Unity.
- `tests/test_goal_audit.ps1`: 119 checks PASS, 83 tasks, 12 closed.
- `build/real-play-20261006-155922-188/`: full native-reference fixture compile
  PASS, `COMPILE_ONLY`, `launched=0`, coverage `UNCOVERED`.
  Product `D4553611AC7230A3F7ED752446494C3A2E55A12110EE4E9B720A9C2BBF127575`;
  fixture `0B095E1A67649ABE425BFE31917FD1FE4845BA6E89AF3E0EB5D907E20EAED303`.
  Installed plugin remains
  `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

No new product changes are part of this fixture adjustment. The existing
revival/door offline counterexamples and mutation evidence still apply to the
same candidate; their native acceptance remains pending.
