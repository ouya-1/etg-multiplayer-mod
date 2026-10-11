# R80 Meduzi egress: unresolved cause, stronger observations

## R79 Evidence

Run: `build/real-play-20261006-204734-046`, two-peer BossRush Direct.
At B 516.61 s the unconsumed-route and physical-start assertions passed.
The following combined assertion failed:

```csharp
!boss.IsSealed && CombatEnemies(boss).Count == 0 && boss.connectedRooms.Contains(route[0])
```

B has five earlier native egress PASS rows. A has those five plus a pending
`MeduziRoom01 -> Exit_Room_Basic` row; A had not finished this egress when B failed.
B's earlier zero-enemy observation at 501.27 s precedes the failure by 15.34 s.
The client had logged an authoritative Meduzi room clear, but no same-instant
sample identifies which assertion term later became false.

Each peer computes its own BFS route. Adjacency at route computation does not
prove adjacency at a later check. Neither stale resealing, surviving actors,
graph divergence, nor a fixture defect has been demonstrated. These remain
hypotheses, not an exhaustive list or a diagnosis.

## Candidate Change

`tests/RealPlayFullRun.cs` retains every native egress gate and all deadlines,
distances, and walking behavior. The predicate and first-failing-term label are
independently testable. The entry samples `CombatEnemies` once, uses that count
for both diagnostics and the gate, and records:

- source/target names, base positions and current dungeon room indices;
- dungeon-data object identity, world, seal, count, native adjacency and blocker;
- up to 32 selected combat actors: instance, GUID, position, room membership,
  active/enabled/gone/companion state and current/dead health.

The actor identity is local, not a cross-peer wire ID. A blocker identifies the
failed condition, not why it failed. For example, a sealed room alone would not
establish that a stale host packet caused it.

No product egress behavior, door state, actor state, or movement is changed.

## Offline Coverage

`tests/test_meduzi_egress.ps1` compiles the actual predicate and blocker methods
with `tests/MeduziEgressTests.cs`. Its source guards require the live call sites,
single population sample, bounded actor details, and unchanged native gates.
The worker baseline at `build/meduzi-egress-20261006-231657-481` passed 18 checks
and rejected six mutants. Coordinator diagnostic additions require a fresh run.

The resealed-room test is a synthetic negative case, not a reproduction of R79.
`nativeUnityExecution=false`; no live egress acceptance follows from these tests.

The broader `tests/test_fullrun_navigation.ps1` currently fails before its egress
guards because its route-driver string predates BossRush:

```text
Normal route driver contract missing: FullRunMode ? fullRunStage.departure == "ending" : floor == 5
```

This failure is preserved, not counted as a pass. Existing BossRush-specific
route tests cover the current route independently.

## Remaining Work

Freeze the reviewed candidate and compile the full fixture, then inspect paired
native-play evidence. If egress fails again, correlate the sampled condition with
actual room/actor lifecycle evidence before choosing a product or fixture fix.
