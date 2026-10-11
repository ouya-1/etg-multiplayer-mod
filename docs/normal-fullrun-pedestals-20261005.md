# Ordinary FullRun Item Pedestals

Status: integrated candidate workflow, not live acceptance. This change extends
`tests/RealPlayFullRun.cs` and the existing `tests/run_real_play_probe.ps1`
Mainline/Abbey entry point. No separate live runner, product change, deployment
or game launch was made in this increment.

## Observation And Claim Workflow

After the first boss clear in each world, the host records its logical pedestal
definitions after a three-second stable window, bounded by twenty seconds.
Each peer validates unique definitions and its own participant's rewards.

For each expected reward the probe waits for the native pedestal, the correct
item display sprite, enabled rendering and body, and matching room/owner/item/
variant/position. It observes three seconds of unclaimed persistence and records
a pre-claim screenshot. Missing known rewards cannot become an uncovered pass.

The player walks to a native interaction position and uses the existing bound
Interact input. The probe requires the authoritative winner and completed
acquisition receipt, plus the exact acquired object in the native inventory.
An inserted reward must add exactly one new instance; the existing native
duplicate-active consumption case must add none. Winner 255 is removal, not an
award. It then checks three seconds of stable inventory, retired display and
deregistered interaction while the empty base remains, and captures a second
screenshot. Observation checks retain the same living native room and world.

Per-peer `pedestal-route.tsv` records PASS/FAIL/UNCOVERED; interrupted PENDING
rows become FAIL. `combat-result.json` includes `pedestalCoverageComplete`.
A naturally absent pedestal is UNCOVERED, not full coverage. The ordinary run
may continue with incomplete coverage, but any known failed pedestal fails its
combat result. This is not the full per-GOAL coverage report.

## Counterexample

Pickup network IDs reset on world cleanup. An initial aggregate check keyed only
by network ID rejected valid rewards in different worlds. The actual extracted
method failed:

`FAIL: network ids may repeat in a different world`

Evidence: `build/fullrun-pedestals-20261005-042105-179/baseline.log`.
The corrected ledger keys by world and network ID, while still rejecting
duplicate evidence within the same world.

## Offline Evidence

- `build/fullrun-pedestals-20261005-042349-373`: 47 actual-method checks and
  15 targeted mutations rejected, `nativeUnityExecution=false`.
- Four frozen source inputs and the generated extraction were rehashed against
  their manifest; the four original files matched the snapshots.
- These tests execute manifest, display, receipt, inventory and finalization
  predicates against native boundary stubs. Coroutine wiring, same-world
  observation calls and the prohibition on direct grants/warps are source
  contracts. The live coroutine and native input are not executed by this suite.
- `build/fullrun-navigation-20261005-042729-053`: 445 checks,
  135 mutations rejected on the final source snapshot.
- `build/fullrun-ending-20261005-042729-095`: 52 checks, 13 mutations rejected.
- `build/fullrun-bindings-20261005-042729-283`: 21 checks, 7 mutations rejected.
- Abbey: `build/real-play-20261005-042349-419/result.json`, COMPILE_ONLY,
  launched=0, expectedWorldCount=7.
- Mainline: `build/real-play-20261005-042619-638/result.json`, COMPILE_ONLY,
  launched=0, expectedWorldCount=5.

| Current Input | SHA256 |
| --- | --- |
| tests/RealPlayFullRun.cs | 39D574E8F5D2AFBD2B832C9CE22C02C5A39B906A46F0600E4BFAE2480991A3F4 |
| tests/RealPlayCombat.cs | D4496BA04B34C962341DDCC01F04DFE474304995977A11DC123D29BCABAD24E1 |
| tests/FullRunPedestalTests.cs | CC0DA19F0233307CBE17E50FA9042910C0151A5BC04983A2D32601F557B772EA |
| tests/test_fullrun_pedestals.ps1 | 3690E8E1A52DAF811AFA24DB93DCF341742F8F9B486B3BB812B1FA03105BC00B |

The unchanged p100 product DLL is
`0C924EED634D8E9A13CF7223D7C5FBF20053168A4F6C6EEEFFB0EBFE38F354CD`.
Both compile receipts retain formal installed DLL hash
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

## Remaining Acceptance

There are no new gameplay screenshots or native acquisition results here.
The frozen live batch must still verify actual client rendering, natural boss
rewards, persistence, native walking/input, grants and inventory effects on
every peer. Recorded screenshots require visual inspection, not just existence.
The three-second observation is not long-term persistence or reconnect proof.
Meduzi shatter/revival effects, simultaneous claims, sharing, late join,
reconnection and loading require their corresponding coverage as well.
LOG1005-04 and all other GOAL tasks remain open.

## Round 43 Route Invalidation (2026-10-06)

Run `build/real-play-20261006-043101-623/` ended FAIL on client B:
`System.TimeoutException: FULLRUN interaction walk pedestal net=3`.
The stack enters `WalkFullRunInteraction.MoveNext` and `Start.MoveNext`.
The shared reward was accepted and publicly displayed, but the recipient had
not pressed the native claim input. This is not evidence of a rejected claim.

In B/realplay.log, line 1394 initially admits a complete native path to
(142.2,175.1). Lines 1397-1398 record two pedestal collider bounds;
lines 1400-1401 then report an empty, incomplete path. The bot remains near
(140.4,175.5), with another pedestal selected as nearest. Endpoint admission
alone remains true, so the old interaction loop never reselected a route.

The fixture now reselects from its existing native candidates after a path is
exhausted, temporary avoidance has ended, and the final direct leg is blocked.
Remaining paths and active avoidance are preserved. Candidate selection and
walking share the original absolute 45-second deadline. No teleport, collider
change, forced pickup, receipt change, pit roll, or deadline extension was added.

Evidence:
- Before the fix, `build/fullrun-navigation-20261006-045008-735/result.log`
  fails `FAIL lost interaction path reselects despite admissible endpoint`.
- `build/fullrun-navigation-20261006-045907-085/summary.json` passes 720 checks
  and 232 mutations, including six new route-invalidation mutations.
- `build/fullrun-pedestals-20261006-045724-193/summary.json` passes 66 checks
  and 24 mutations.
- `build/real-play-20261006-045907-163/` is COMPILE_ONLY, launched=0.
  Fixture SHA256 is
  `BB55E304138E5CC1A2B3C1CC04CDA12D78538AC3F8B0378277A35C5E339B08BA`.
  Product SHA256 remains
  `9E2CE59F7ACAF4F7CA03FB7E9EF7C051577393A61736CE4540157E41A2BC73EC`.
  Owned processes are empty; finalization and read-only save audit have no
  failures. The formal plugin was not deployed.

Tests extract the actual interaction iterator under a test-only method alias;
engine path results, input and coroutine boundaries remain substituted.
An initial new test supplied a complete-path flag without waypoint positions;
its failure is retained in `build/fullrun-navigation-20261006-045724-133/`.
The test boundary was corrected to supply an actual waypoint, without changing
the runtime gate. No live run has verified this candidate yet.

The previously closed LOG1005-09 describes proven two-way native sharing.
Round 43 exposes a fixture navigation failure before recipient input, not a
demonstrated regression in that transaction. Its historical closure is retained;
broader layout and reward-lifecycle acceptance remains open.

## Round 49 Native-Ready Arrival (2026-10-06)

Run `build/real-play-20261006-073900-818/` ended FAIL on client B:
`System.TimeoutException: FULLRUN interaction route`, from
`ReselectFullRunInteractionGoal.MoveNext`, before native claim input.
At B417.90, net3 was already the native nearest target at distance 0.125.
The selected standpoint was still 0.792564 away. The old walk loop required
both native readiness and proximity within 0.3 of this arbitrary standpoint,
so it continued moving. After observing two pedestal colliders it lost its
path and exhausted the original deadline. The later path disconnection's
exact geometric cause is not established.

The fixture now gives selection and walking an optional
`bool requireStandpoint = true`; only pedestal acquisition passes `false`.
For that caller, actual `FullRunInteractionReady` accepts the current position
and stops fixture movement. Expected world, room and physical room, living and
controllable player, finite native distance in [0,1), and exact nearest target
remain required. Directional barrel and fireplace interactions retain precise
standpoints. Lost-path reselection forwards the mode and shares the original
45-second deadline. Native input, authoritative receipt, exact inventory
instance delta and empty-pedestal retirement checks are unchanged.
No product code, collider, pickup distance, damage or timeout was changed.

Evidence before the next live batch:
- `build/fullrun-navigation-20261006-075453-375/summary.json`: 801 checks,
  262 mutations PASS; 23 new checks and six new mutations cover native-ready
  arrival, invalid player/target states, default precision, mode forwarding
  and the existing deadline. Engine boundaries remain substituted.
- `build/fullrun-pedestals-20261006-075556-768/summary.json`: 66 checks,
  24 mutations PASS, with the two caller contracts updated.
- `build/real-play-20261006-075453-432/result.json`: COMPILE_ONLY, launched=0;
  fixture `3F9DB782B02871BDC1031AAF8A2B9E6E23AB2445D0124060B0AEA8F1302FCFEB`.
  Product remains
  `BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`,
  formal installed plugin remains
  `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
- The first navigation attempt in
  `build/fullrun-navigation-20261006-075346-743/` passed its 801-check baseline
  but expected the wrong failure message for the default-precision mutation.
  An earlier existing assertion correctly rejected that mutation. Only the
  expected message was corrected; the failed artifact is retained.
- The first adjacent pedestal run rejected its old call-string contract,
  before running tests. Updating the two strings did not weaken receipt or
  inventory checks.

This candidate has not yet run in Unity. Round 49 is not proof of a rejected
claim or a regression in the historically closed two-way sharing task.

## Round 51: Wrong Nearest Target And Disconnected Route

`build/real-play-20261006-082452-431/` ended FAIL with
`PROBE_FAILED B: FAIL combat progression incomplete; FAIL System.TimeoutException: FULLRUN interaction route`,
at `ReselectFullRunInteractionGoal` (`d__11d`) and `Start` (`d__a`).
The original process session45473 exited 1; no replacement was launched.

Unlike round49, B293.05 had native distance .0625 to target net1/item208
(`RewardPedestal#-211032`), but the nearest interactable was net2/item402
(`#-209634`). The native-ready shortcut correctly did not accept this state.
The selected goal was approximately (142.2,175.1). At B293.06 the fixture
observed collider bounds (138.8,174.6)->(140.3,175.8) and
(140.2,175.1)->(141.8,176.3), with player offsets (-.4,-.6)->(.4,-.4).
At B293.55 the player was approximately (140.4,175.5), path count zero,
complete false; subsequent native collisions reported overlap and zero motion.
No claim input or authoritative rejection was observed.

An earlier observation on the other pedestal had different bounds. These logs
did not identify the individual collider, so they do not prove that one
collider moved. The initial terrain TSV contains ordinary unoccupied FLOOR in
this area, but is not a live failure-time terrain snapshot. Coarse-grid
admission and pixel-level escape remain hypotheses, not an established cause.

Round51 product:
`BCFA957E9E0EFEEB03A802EA94FAA7689CB375E7468EA11CEC53047D00BCE8E7`;
fixture:
`F5D9067D98A673202A2090A6C5CA4CBE59F7B64BAF703D348970677C3EF8EC57`.
All four owned GAME/CAPTURE processes were disposed without cleanup failures;
all five formal files were unchanged. The read-only save audit had no read
error, but changed=0, missing=8, added=4, metadataChanged=3 and retained
`FORMAL_SAVE_MISSING`, `SAVE_FILE_SET_CHANGED`,
`FORMAL_SAVE_METADATA_CHANGED`. This is not an isolation PASS.

## Round 52 Candidate: Bounded Read-Only Route Snapshot

`ObserveFullRunInteractionRoute` records the first failed candidate pass of
each reselection, not every retry. `FULLRUN ROUTE-DIAG` includes exact player
coordinates, the path start and actual admitted/failed-path counts.
`FULLRUN ROUTE-GRID` compares native 1x1 admission with/without occupied cells
against the fixture filter and actual validator on a bounded 5x5 grid.
`FULLRUN ROUTE-OBSTACLE` identifies at most 16 nearby cached colliders by
native body ID, collider index, layer, bounds, player footprint and state.

The snapshot does not search paths, change native geometry, move the player,
alter admission, extend the original 45-second deadline or bypass the exact
nearest-target check. Diagnostic exceptions are contained. A first failed
pass is not necessarily the final failure state. This is instrumentation,
not a claimed pathfinding repair.

Native compilation: `build/real-play-20261006-083850-949/result.json`,
COMPILE_ONLY, launched=0, fixture
`2799DDD79BB2B7DEDD386E25EEB02ECE9E079C88ABF4BC7FF66CE47D3730E00F`.
Product and installed plugin are unchanged.
Navigation regression:
`build/fullrun-navigation-20261006-083850-667/summary.json`, 833 checks and
276 mutations PASS, nativeUnityExecution=false. Nine new checks and four
new mutations exercise current-world admission, bounded snapshots, separate
native/fixture gates, collider identity, unchanged state, logging failures,
once-per-reselection behavior and the original deadline.
Adjacent pedestal regression:
`build/fullrun-pedestals-20261006-084001-207/summary.json`, 66 checks and
24 mutations PASS. Native execution remains pending.

## 第52轮实机：第一层领取与分享通过

`build/real-play-20261006-084257-677/`最终FAIL，原因是天然壁炉前置
未满足，不是奖励领取失败。双方`pedestal-route.tsv`第一世界PASS：
A获得net4／item196，B获得net3／item208；原生展示、输入领取、
权威收据、展示退役和3秒库存稳定均通过。双方`coop-sharing.tsv`
的host-to-client、client-to-host均PASS，含发送方库存未变。
第2～7世界未到达，保持UNCOVERED。

B292.41在(140.1,175.5)距目标0.125，但最近对象仍是另一个台座，
没有把距离近当成可领取；后续通过原生移动与输入完成。
本轮没有`ROUTE-DIAG`快照，不能补出第51轮路径失败的具体过滤原因，
也不能声称所有拥挤领奖台布局均已修复。已关闭的LOG1005-09保留；
完整台座、物品与多布局范围仍开放。

fixture为`092C3ECF5D2045F61AF460A3712546DF35DA4EBF9A0687E098E70A9EC7BFBB69`。
产品未变，四所属进程成功收尾，五正式文件未变；
存档只读审计changed=0、missing=4、added=8、metadataChanged=3，
三项原始失败标志仍保留。完整体验／存档边界见天然壁炉第52轮补记，
不因本局第一层奖励成功而关闭整个83项目标。

## 第54轮：当前原生就绪点领取实证

`build/real-play-20261006-092030-954/`双端第一世界台座PASS：
A net4/item124、B net3/item208，含原生输入、收据、展示退役及3秒库存稳定。
双端两方向分享shared/claimed/retired/senderUnchanged均True/PASS。
B日志1856行272.65秒和A2324行316.02秒记录
`FULLRUN interaction route uses current native-ready position`，
实际点分别(140.5,175.1)、(139.1,174.5)，证明原生就绪快捷分支本轮被执行；
不是只因离预选目标近而跳过最近对象检查。

本轮没有ROUTE-DIAG，不解释第51轮寻路失败，也不证明全部布局。
原桶先被合法主机敌弹击碎，外层因Abbey天然入口前置失败；
世界2～7保持UNCOVERED。四进程及正式文件核验、构建身份和体验边界
见天然壁炉第54轮补记。LOG1005-09原关闭状态保留，未新增完整目标关闭项。
