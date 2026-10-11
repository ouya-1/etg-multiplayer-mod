# Normal Full-Run Boss Egress

## Scope

The existing `tests/run_real_play_probe.ps1 -FullRun` normal-play route remains
the primary integration entry. Boss Rush, if added later, is only a supplementary
boss-presentation test. It cannot replace normal interactions, combat, room
transitions, hidden-floor access, or gameplay acceptance.

This change adds passage evidence to the existing five-floor route. It does not
fix or close LOG1004-04. In the paired Old King logs, an unseal call was observed
but actual door collision and departure were not established.

## Implementation

- `tests/RealPlayCombat.cs` no longer describes the native clear flag alone as
  proof that doors are passable. Full-run boss-to-exit traversal uses the new
  wrapper around the existing `WalkCombatRoom` path.
- `tests/RealPlayFullRun.cs` records departure from the cleared boss room and
  requires the living player's `CurrentRoom` and finite native rigidbody cell
  to agree in the adjacent target room. The native dungeon identity and network
  floor must remain unchanged; loading, downed, ghost, falling, or overridden
  input cannot satisfy arrival.
- The final Dragun route uses the same wrapper after the native bridge wait.
  The existing veil entry, chest navigation, real interaction, and direct
  multiplayer settlement requirements remain intact.
- `tests/RealPlayProbe.cs` observes pending passage from its existing
  `LateUpdate`. Observation is read-only, every two seconds, at most 40 samples
  per encounter and 16 doors/blockers per sample. It reports room seal policy,
  player body/input, main and subsidiary door states, and attached bodies.
  These snapshots are not a complete inventory of every child collider.
- Each peer writes `boss-egress.tsv` with source/target room identities, floor,
  body positions, status, and detail. A pending record becomes FAIL on normal
  probe failure finalization. Finalization also stops the observer before log
  shutdown. A process killed outside finalization can retain PENDING.
- `combat-result.json` includes `nativeBossEgressPassed`. A five-floor pass
  requires five distinct in-scope PASS records, not an empty or partial ledger.
  No observed Old King departure produces an explicit UNCOVERED log entry.

No warp, door/collider mutation, forced clear, damage suppression, or deadline
relaxation was introduced. The product DLL was not changed by this increment.

## Offline Evidence

| Check | Result | Evidence under `build/` |
| --- | --- | --- |
| Current navigation methods and lifecycle contracts | 371 checks, 113 mutations rejected | `fullrun-navigation-20261004-235115-871/` |
| Ending route regression before the observer-finalization edit | 52 checks, 13 mutations rejected | `fullrun-ending-20261004-234708-434/` |
| Native binding regression before the observer-finalization edit | 21 checks, 7 mutations rejected | `fullrun-bindings-20261004-234708-517/` |
| Current full-run compilation, no `-LaunchGame` | COMPILE-ONLY, NOT-LAUNCHED | `real-play-20261004-235115-978/` |

Navigation tests extract current methods from frozen source snapshots. Native
engine boundaries are stubs: the checks reject stale room/body disagreement,
new dungeon/floor, invalid body state, missing/duplicate coverage, falsely
passing pending records, and an observer left active after finalization.
They do not execute Unity movement or prove a real door is traversable.

Current SHA256 identities:

| Artifact | SHA256 |
| --- | --- |
| `tests/RealPlayFullRun.cs` | `94DE7E302C7709E98B56FA6CBFEB92EF370C6CF6CAD31088835A6A899F828454` |
| `tests/RealPlayCombat.cs` | `6AD2E32D452364662936D3927040C1BFC0DEDE33A88C7C88745A7F4F5C2AE40A` |
| `tests/RealPlayProbe.cs` | `644B6282675A0DE37EC4EBF9F3306EAD6867D1AC3A66B3D48148F26796DB50DC` |
| `tests/test_fullrun_navigation.ps1` | `C2317B15CE5A35B13A6EFF442DF086E695716C71836F2C32146CC7660571BD72` |
| `tests/FullRunNavigationTests.cs` | `5857969443CCDCE5C30F368E3ED94F9F90CD1A3C27136ABD7934F49F578CE12A` |
| `build/EtgMultiplayerMod.dll` | `621C26AA4E875C87E5C54893DF3F0B09F1946C04A0D808D02C32F5EA7E4FD366` |

## Remaining Acceptance

No game was launched for this increment. The ordinary five-floor route still
does not execute the fireplace/sewer/crest/abbey/Old King chain. Hidden routes,
NPC transactions, special enemies, and performance loads still need integration
and per-item results through the same entry, including multiple normal runs
where required. The new egress receipt is not a full-goal coverage report.

Before unified live testing, freeze the completed batch's sources, DLL, test
configuration, and host save. Both peers must actually traverse the relevant
native exit, and errors must be reviewed with the other batch scenarios.
Neither these offline results nor a future ordinary five-floor pass can close
unobserved hidden-floor or other GOAL requirements.
