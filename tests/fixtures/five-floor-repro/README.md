# five-floor-repro fixtures（#245 lane-245-b1）

本目录是 `tests/test_floor_progression_repro_criteria.ps1`（离线 harness，G1-G3）与
`tests/FiveFloorReproEvidence.ps1`（R2/R3 判据读取器）的自包含输入。harness 运行时把这里
的片段复制到 `-Out` 下的合成 native 目录再读取；**运行时不读 build/ 或其他 run 目录**。

## 来源与标注

标注三种，逐文件列在下面：

- **VERBATIM**：保留 run 原始日志的逐字片段（只做行筛选，不改字段、不改时间戳）。
- **RECONSTRUCTED**：原始 run 目录里没有逐字保留 native `result.json`；按该 run 的
  wrapper 证据重建最小字段（见每行说明），不是原始文件。
- **SYNTHETIC-UNVERIFIED-DOC**：按 #245 K 文档语义 + 当前代码行格式合成的输入，原始日志已删，
  **不是**新读数、不构成产品结论。

| 文件 | 来源（主树） | 内容 | 标注 |
| --- | --- | --- | --- |
| success-238/A/realplay.log.txt | build/238-floors5-q1-20261020-0052/evidence/A-realplay.log:831,3674,3683,3722,3859,4015,4159,4286,4441,4551,4602,4973,4975,5014,5020,5051 | floor2 的一条 COMBAT-WALK-WARP（目标腿外）、PROGRESSION-ENTER/FLOOR floor=4、COMBAT-ROOM step1-9（step3 Wizards、step4 Connector）、boss-egress ENTRY/PASS、PROGRESSION-DEPART floor=4、PROGRESSION PASS floors=5 departures=4 | VERBATIM |
| success-238/B/realplay.log.txt | 同 run evidence/B-realplay.log:3791,3794,3832,3977,4116,4250,4381,4531,4640,4695,4993,5028,5037,5071 | B 端同型 floor4 序列与 PASS/DEPART | VERBATIM |
| success-238/A/player.log.txt | 同 run logs/A-player.log:44391,44474 | `DUNGEON-LAYOUT CAPTURE floor=4 seed=892780657 rooms=25 sha=EDA614B8…`、`FLOOR-FINGERPRINT end=host floor=4 … layout=95FF9A49` | VERBATIM |
| success-238/B/player.log.txt | 同 run logs/B-player.log:20462,20860 | client 的残留行（index=4 loading=0 rooms=27 layout=5EC59177）与 settled 行（index=5 loading=1 rooms=25 layout=95FF9A49） | VERBATIM |
| success-238/{A,B}/floor-progression.tsv | 同 run evidence/{A,B}-floor-progression.tsv | 5 层逐行 passed=True，floor4 fingerprint=95FF9A49 | VERBATIM |
| success-238/result.json | 同 run case-result.json:status=NATIVE_OBSERVED_REVIEW_REQUIRED, gameLaunched=true, floors=5, seconds=180；run seed 取 wrapper 默认（wrapper 不传 -Seed） | 最小 native result（status PASS/launched 2/floorProgression/progressionFloors 5/seed 892748981）。原生 `status=PASS` 由 wrapper 的 PASS 门隐含（否则 wrapper 会失败），原始 result.json 未随 run 保留 | RECONSTRUCTED |
| success-253/A/realplay.log.txt | build/lane-253-a1/native-R0-20261021-153400/native/A/realplay.log:3732,3741,3780,3882,4047,4209,4324,4425,4530,4581,4976,5012,5018,5050 | 同型 floor4 序列；`sha=E01859DC…`（与 238 不同） | VERBATIM |
| success-253/B/realplay.log.txt | 同 run B/realplay.log:3934,3937,3976,4083,4241,4411,4503,4607,4713,4768,5079,5112,5120,5156 | B 端同型 | VERBATIM |
| success-253/A/player.log.txt | 同 run A/player.log:46007,46092 | layout sha=E01859DC…、fingerprint host=95FF9A49 | VERBATIM |
| success-253/B/player.log.txt | 同 run B/player.log:21400,21814 | client 残留行（rooms=27 layout=5EC59177）与 settled 行（rooms=25 layout=95FF9A49） | VERBATIM |
| success-253/{A,B}/floor-progression.tsv | 同 run {A,B}/floor-progression.tsv | 5 层 passed=True，floor4 fingerprint=95FF9A49 | VERBATIM |
| success-253/result.json | 同 run 的 wrapper/PASS 证据，字段口径同 success-238 | 同上最小字段 | RECONSTRUCTED |
| failure-kdoc/A/realplay.log.txt | docs/current/GOAL_TICKET_ROUND_20261019K-background-input-guard.md:56-58 语义 + 当前代码行格式 | floor4 step3/4（Wizards→Connector）、一条 COMBAT-WALK-STALL（stop=(168.5, 112.1) next=(168.5, 111.5)）、COMBAT-WALK-FAILED（room=Wizards 出发房 / target=Connector 目标房）、PROGRESSION-FAIL floor=4；**行内时间戳为合成占位**（730.00 → 805.00 = 75.0 s 窗口） | SYNTHETIC-UNVERIFIED-DOC |
| failure-kdoc/A/floor-progression.json | #245 lane-245-a1 失败字段语义（status/kind/phase/room/target/deadline） | 合成 receipt；`failureElapsedMs=91234` 故意取整条 approach 腿时长，用来证明 75 s 窗口不能用它 | SYNTHETIC-UNVERIFIED-DOC |
| failure-kdoc/runner.log.txt | build/flowrun-20261019-1010-wrapper.log:28-30（只保留 PROBE_FAILED 行与两行栈） | 异常文本 `Combat native room walk Connector_SpookyCatacomb_002` 的来源 | VERBATIM（异常行）；与 K 行组合后整体视为 SYNTHETIC-UNVERIFIED-DOC |

> 文件名统一带 `.txt` 后缀（`.log` 被 .gitignore 的 `*.log` 规则忽略）；读取器优先用
> `realplay.log`/`player.log`，缺失时回退到 `*.log.txt`，因此真实 run 目录不受影响。

## 脱敏

所有片段只保留判据需要的行；没有本地账号名、PID、机器路径、存档内容。验证：harness 的
static 段（G3）会扫描本目录，出现 `G:\`、`C:\`、`Users\\` 等本地路径即失败。

## 判据口径（与 FiveFloorReproEvidence.ps1 一致）

- 场景等值键（R2）：run seed=892748981、floor4 seed=892780657、rooms=25、settled
  FLOOR-FINGERPRINT（rooms=25 且 loading=1 的**最后一行**，每端）=95FF9A49、A/B 一致、
  route 含相邻 Wizards→Connector、egress=Exit_Room_Basic。
- `DUNGEON-LAYOUT sha` 只记录不比较（含 LoopGuid 等运行期字段；238/253 sha 不同而
  seed/rooms/fingerprint 相同）。
- 失败签名（R3.2）：floor=4、COMBAT-WALK-FAILED reason=room-deadline、room=出发房(Wizards)、
  target=目标房(Connector)、kind=walk-room-deadline、phase=boss-approach、deadline=75、
  异常文本含 Connector，且 75 s 窗口 = 最后一条 floor4 COMBAT-ROOM Connector 行秒数 →
  COMBAT-WALK-FAILED 行秒数 ∈ [70, 80]。receipt.failureElapsedMs 只作参考读数。
- 反假通过（R3.3）：目标腿内 COMBAT-WALK-WARP、任何 COMBAT-ROUTE-NOSKIP/EXHAUSTED、
  到达 floor4 但 route 缺 Connector → BYPASSED，不判 PASS、不判 FAIL_SIGNATURE。
- 负控由 harness 在运行时复制并变异生成（改 seed/rooms/fingerprint、删 Connector 行、
  颠倒顺序、只留残留 fingerprint 行、插入目标腿 warp、插入 route-noskip、改失败行秒数与
  room/target 对调、删失败行、删日志、runner timeout 标记），不额外保存 negative 文件。

## 不可宣称

这些 fixture 是**离线回放输入**，不证明五层实机通过，也不证明 #245 修复有效；native 结论
需要按 plan §6 的 PREREG 窗口单独执行（productPass=false）。
