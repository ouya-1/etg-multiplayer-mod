# Weak-Network Revival Receipt

## Frozen Native Comparison

Batch: `build/floor-network-batch-20261006-141339-251/`.
All 1239 source/snapshot hashes still matched after the runs, before repair.
Both used product
`2B4410DBE8ED2F093884CF919820734CD953C4F9A93A674EC44CE9E630B69748`,
Mainline five floors, two roles, WaterFixture, seed/network seed 892748981,
the original authorized save backup, PrimaryDisplay, room camera and
glcore/single. New offline replay/test files were not loaded by either game.

- Round 63: `build/real-play-20261006-141359-008/`, Weak80, FAIL:
  `System.TimeoutException: Native recovery controls f3-client-postboss`.
  Two native floor transitions completed; the first three rescue rows passed.
  Third-floor authoritative commit was observed, but local recovery failed.
  Actual proxy totals: 416570 delivered, 8336 dropped, 4120 duplicates;
  pending 4 before disposal, 0 after, no proxy/cleanup failures.
- Round 64: `build/real-play-20261006-143759-586/`, Direct, PASS:
  five floors, four native transitions, all four rescue cases and final
  chest coop settlement. Fixture
  `B8B557F07AF5A66693479F7110A6206AC32255F01BEDD0E9FB7F44F6D3FC52A8`.
  Exit code 0; full83 coverage remains UNCOVERED/complete=false.

Both runs' four owned GAME/CAPTURE processes were disposed with no failures.
The five formal files, including the installed plugin
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`,
were unchanged. Authorized save/Analytics differences are retained in run
audits; these are not native isolation passes. No loading-root-cause or broad
network/performance acceptance follows from this two-player loopback sample.

## Exact Packet Evidence

`build/inspect-round63-coop-life.ps1` reads the raw binary ingress and matches
direction, length and SHA256 against actual delivery events. Its report is
`build/real-play-20261006-141359-008/coop-life-capture-analysis.json`.
Slot 1 identity: `00000000-0000-0000-0000-000000000002`;
epoch 259955906; wire `e0f67d40-5249-64cf-c36b-ef8fb6b4c2cc`.

| Input | Global Revision | Phase / Life Revision | Actual Forwarding Time (ms) |
| --- | --- | --- | --- |
| 402887 | 9311 | ReviveCommitted (4) / 10 | 1113784.712 |
| 402890 | 9312 | Recovering (5) / 11 | 1113784.660 |
| 403327 | 9319 | Alive (0) / 12 | later |

Both commit and recovery packets were forwarded: the newer recovery went
first. This is not a lost-commit claim or a direct client-admission trace.
Both records carry deaths=2, revivedDeaths=2, reviveFloor=3.
Commit payload SHA256:
`C9F9A06785FD1751E136AB40C107C552354BD1FFAE6F6CC6ADB4BB7B3B59FA5B`;
recovery:
`2E2FAACF68847797BE40F4986576BEF2F35D7E2E171C49A510027E7AB2B2BD1A`.

`build/round63-life-replay-20261006-144841-648/` extracts the actual
`HandleCoopLife` and `ApplyLocalCoopRevival` source into controlled native stubs.
Its six observations reproduce one restore for ordered packets, zero for the
observed reordering, zero for missing commit, and lost retry when native
restoration is initially blocked and a newer phase arrives. Duplicate commit
restores once. This characterizes the defect, not a fixed native pass.
The new regression against unmodified source also failed as expected:
`build/revival-receipts-20261006-150416-574/`,
`FAIL: phase 0 restores once`.

## Repair Candidate

`ApplyLocalCoopRevival` now accepts a durable commit receipt from
ReviveCommitted, Recovering or Alive. It still requires local downed state,
readiness, non-finalized settlement, exact participant identity, positive and
equal local/authoritative death ordinals, equal revived ordinal, matching
current floor and non-downed authority. Failed native restoration keeps the
local downed state for retry; success begins the existing local recovery
window once. Rescue radius, hold duration, damage and native recovery are
unchanged. Revival logs include the received phase, life revision and floor.

LOG1005-08 was reopened on this matching native counterexample. Prior passes
are preserved; unrelated accepted fixes, including Meduzi's ice movement,
remain closed. The subsequent frozen round 67 below completes this repair's
native acceptance.

## Candidate Verification

- `build/revival-receipts-20261006-150749-113/`: 45 assertions and 12
  mutants passed. Actual round-63 captured packets cover recovery-before-commit
  and Alive alone; synthetic cases cover all six phase orders, retry after a
  failed native restore, readiness, identity, floor, exact death ordinal,
  duplicate restore and stale/wrapped global revisions.
- `build/revival-snapshot-20261006-150749-178/`: 12 adjacent restoration
  ownership checks passed. Native restoration is stubbed in these offline
  suites; `nativeUnityExecution=false` remains explicit.
- Native-reference `build_and_run.ps1 -BuildOnly` completed with
  `BUILD-OK NOT-DEPLOYED`, retaining existing compiler warnings.
  Product SHA256:
  `F8B2399083C80E27BEDB8C9B3619127F2BFB0F93B4ADB60B2EBFF2B7444876DA`.
  Lifecycle source SHA256:
  `F5A2E5F7F0B264A6A409C2E033594076A7B299AA181B91A6AACB081D7CBC2800`.
- All 211 frozen product source/build inputs from the round-63/64 batch
  were verified. Only Lifecycle differs in current source; full diff review
  is recorded in `goal-audit-20261006.md`. The installed plugin remains
  `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

Rounds 65 and 66 launched the combined revival/door candidate, but stopped
at the old fireplace/barrel fixture before exercising the target regression.
The earlier Direct control predates the fix and does not validate it under
loss or reordering. The new Mainline fixture excludes both controlled water
and the natural fireplace detour; barrel acceptance stays closed.

## Round 67 Native Acceptance

`build/real-play-20261006-160107-875/` passed Mainline five worlds under
Weak80 using the combined repair product
`D4553611AC7230A3F7ED752446494C3A2E55A12110EE4E9B720A9C2BBF127575`
from `build/floor-network-batch-20261006-160041-211/`.
Actual delivery included 10726 drops and 5283 duplicates.

Both `A/coop-rescue.tsv` and `B/coop-rescue.tsv` contain four PASS rows.
In `f3-client-postboss`, target slot 1 at death ordinal 2 stayed down through
the native Tank boss clear, then both peers observed committed=True and
recovered=True. Both `boss-egress.tsv` files prove actual passage from
TankTreaderRoom to Exit_Room_Basic after recovery. The two in-combat rescues
also recorded subsequent hits by the restored player against a living boss.
The final native chest and coop settlement completed.

Together with the captured failing ordering and source-extracted regressions,
this is matching native evidence to close LOG1005-08. It does not assert
that this successful run delivered the identical round-63 packet ordering,
or that four-player/reconnect recovery is fully verified.
Full run identity, experience, save/formal-file audits and separate loading
acceptance are in [round-67 evidence](floor-loading-closure-20261006.md).
