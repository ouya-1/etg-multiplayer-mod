# Room Death Body Receipts

## Status

Implemented and offline verified; native regression pending. This is not full
GOAL acceptance, a new frozen live batch, or formal deployment.

The existing R64 review in `build/omp-stats-current-review/report.md` found 187
unique native death keys and 190 room-death lines. Three late unobserved lines
had empty participant identities. The native trigger that recreated their
EnemyState remains unproven.

R82 `build/real-play-20261007-021532-132/result.json` is FAIL:
`Combat native room walk MineFlayerRoom01`. Its 17 deaths do not exercise the
R64 duplicate path. Do not substitute the older R82 compile-only result for
this live outcome.

## Change And Evidence

- A real-source counterexample recreates EnemyState for the same native body
  after its first death receipt. Before the fix it fails with
  `FAIL rebuilt enemy state cannot duplicate the same native body room death`.
  Evidence: `build/room-damage-accounting-20261007-104934-654/baseline-output.txt`.
- `RecordEnemyRoomDeath` now retains body receipts independently of EnemyState.
  The key includes native instance ID and exact managed object identity.
  Receipts clear on a floor change and stats reset. Existing host, session,
  settlement, floor, native-death and participant guards remain in place.
- Tests cover rebuilt state, different body reusing an instance ID, old-floor
  rejection, and floor rollover. The extraction fixture now requires the actual
  protocol revision 109 instead of stale revision 104; no wire layout changed.
- `tests/test_room_damage_accounting.ps1`: PASS 339 checks and 43 detected
  mutations. Evidence: `build/room-damage-accounting-20261007-105154-293/result.json`.
  An intermediate mutation run stopped because the new old-floor assertion
  caught the existing mutant earlier; the expected assertion name was updated.
- `build_and_run.ps1 -BuildOnly`: BUILD-OK NOT-DEPLOYED, compiler warnings.
  Candidate SHA256:
  `B9A482D7524182E756FBE7B72DEAFCAAD2CA061525ECC712F9ECE580660D9F3B`.
- Formal plugin remains:
  `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

## Remaining Verification

No game was launched and no images were viewed for this change. Verify native
room-death receipts and both scoreboard surfaces through ordinary play, including
floor transition and native object lifecycle. Offline object stubs do not prove
Unity pooling or native resurrection semantics. Continue R82 navigation and
visual fixes, then freeze the combined candidate using the existing unified
runner. Full GOAL scope and all task statuses remain unchanged.
