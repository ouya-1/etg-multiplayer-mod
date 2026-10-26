# #89 High Priest 原生双端窗口记录（2026-10-26）

票：Gitea #89；测试 ID `boss-presentation-highpriest-room`；工作树 `etgm-89-a1`，
分支 `feature/boss-highpriest-89-332`。

## 1. 基线

- base(main) = `f73b7cee`（#88 收口后的 merge）。
- 产品候选 `0ABD5368C97341363C50728FCFB7F8BB3591B512C550530E06ED6FEB1F10A916`
  （4,516,864 B，`build_and_run.ps1 -BuildOnly` 产出，**未正式部署**）。
  本次构建零 src 改动，字节与 main 的产品路径一致。
- 夹具离线门（本轮改动后）：`static-gate checks=48 failed=[] PASS`、
  `compile-gate PASS`（`self-check.py` 59 条 + `field-check.ps1` 31 条）。

## 2. 本票的结构性缺口

该票此前从未拿到过真实窗口读数，根因是**观察器采集了数据却从不发布判据 + 包装判据写死 PASS**：

| # | 缺陷 | 位置 |
| --- | --- | --- |
| 1 | 观察器采 head/amulet/Mergo/黑暗/死亡/副本，但只写进 `notes`，`observation.N1..N5` 恒为 `unobserved` | 观察器 |
| 2 | 包装 `presentation = observation.status -eq 'PASS'`，而只读观察器的契约就是永不写 PASS ⇒ 恒 false | run.ps1（与 #80/#88 同族） |
| 3 | pin 判据按两端同判 `pinUsed -ne $false`，客机结构性不 arm | run.ps1（与 #88 同族） |
| 4 | `fourLines` 不回退：`roomEntry` 那份是 `{"$ref":"1"}`，没有 `.room` 键 | run.ps1（与 #80/#88 同族） |
| 5 | 观察器退出条件要求「死亡 + 环境光复原」，而黑暗相位不保证到来 ⇒ 等到进程收尾，`Summarize` 一次没跑 | 观察器 |
| 6 | `postKillHoldSeconds` 未配置，默认 4 s，进程在观察器收尾前退出 | fixture.json（与 #88 第 4 处同族） |

## 3. 修法

1. **把 N1–N5 派生抽成纯 C# `HighPriestFields`**（签名里没有任何 Unity 类型）：观察器在窗口内
   用它发布字段，`compile-gate` 编出的同一份 DLL 由新的 `field-check.ps1` 反射驱动做正负控。
   同一段代码两条路径，避免「离线绿、实机空」。
2. 派生规则与既有 `self-check.py` 的 `extract()` 逐条对齐（N1 入场 / N2 战斗 / N3 转阶段 /
   N4 死亡 / N5 退场），缺输入一律 `unobserved(phase-absent:...)`，绝不写 0 冒充。
3. 包装改为字段判据 `Test-HighPriestFieldObserved`：N1..N5 全部必须是 `observed(` 行。
   本票 N3 **有**原生来源（`HighPriestMergoBehavior` 状态轨迹 + 房间黑暗边），
   因此不像 #88 那样允许 `phase-absent`。
4. pin 按角色：主机硬判据；客机只禁止自称 `host`。
5. `fourLines` 加 `{"$ref"}` 回退到回执级完整副本。
6. 观察器退出改为**本端可达**的相位：主机死亡后 150 帧上限（环境光先复原则更早），
   客机见过副本即退出；没等到的相位由 N5 如实写 `phase-absent`。
7. `fixture.json` 增 `postKillHoldSeconds: 20` 并由包装转发。

## 4. h1：首次真实窗口

目录 `build/hp-native-20261026-h1`（已清理，回执保留在 `build/_evidence89/`）。

传输层实际已通：两端 `HighPriestRoom01`（`006069b4-90b4-4079-92f2-624b27528a39`）、
boss GUID 正确、`floorAfter=4`、`problem=-`、`normalRoomsCleared=0`。
但包装判 `INCOMPLETE(native-transport-or-runner)`，原因是第 3、4 处（`$ref` 与 pin 判据）。

更关键的是 N1–N5 全为 `unobserved`：A 端日志有 402 条 `HPROW`、`death-edge frame=16216`，
却**没有任何 `SUMMARY`** —— 观察器被 4 秒的 post-kill hold 收尾杀掉，
`SummarizeHighPriestRoomObservation()` 一次都没执行。这正是第 5、6 处。

## 5. h2：启动失败（不作产品/夹具结论）

目录 `build/hp-native-20261026-h2`（已清理，回执在 `build/_evidence89/h2-*`）。

包装 `INCOMPLETE(compile-or-runner-error)`，`runnerError=Real play probe rejected:
STARTUP_NO_FRAME_HEARTBEAT B`：B 端进程在 Unity 输入初始化之后就没有帧心跳，
`B/frame-heartbeat.txt` 根本没有生成。这是**启动失败**，不是产品表现或夹具判据的结论，
按纪律不记入本票证据链。残留进程检查：`tasklist` 中 `EtG.exe` 计数为 0。

## 6. h3：主机全绿，客机被我的退出条件截断

目录 `build/hp-native-20261026-h3`（整窗已清理，回执与 SUMMARY 在 `build/_evidence89/h3-*`）。
`transportPassed=True`、`presentationPassed=False`、`status=INCOMPLETE(native-presentation-not-implemented)`。

第 5 处修复确认生效：两端都写出了 `SUMMARY`（h1 一次都没有）。A 端
`samples=9635 headFrames=8962/673 headSprites` 18 个、`amuletSprites` 数十个。

| 角色 | N1 | N2 | N3 | N4 | N5 |
| --- | --- | --- | --- | --- | --- |
| A 主机 | `head=present=1 sprites` 18 个 + `amulet=present=1` | `hiddenFrames=673 recloak=restored=1 rendererOff=0` | `mergoStates=Idle>OutAnim>Fading>Firing>Unfading>InAnim>Idle>…（两轮） transitions=12 darkEdges=4 darkOn=11980 darkOff=12901` | `isDeadSeen=1 deathFrame=17896` | `ambientBaseline=1.000 ambientMin=0.100 ambientRestored=12996 replica=seen=0` |
| B 客机 | `head=present=1 sprites=18 amulet=present=1 sprites=110 enabled=0/36` | `hiddenFrames=36 recloak=restored=0 rendererOff=36` | `mergoStates=Idle transitions=0 darkEdges=0` | `unobserved(phase-absent:death-not-reached)` | `ambientRestored=-1 replica=seen=1 samples=1` |

### 6.1 第 7 处：我把客机退出条件改得太早（自造缺陷）

B 端只采到 36 帧、`samples=1`、`mergoStates=Idle`、N4 落到 `death-not-reached`。
根因是我在第 5 处修法里把客机退出写成「见过副本即退出」，于是副本一出现观察器就收尾，
根本没跟到死亡。

顺带确认的事实：**High Priest 没有专属 death controller**——`decompiled/` 里 15 个
`HighPriest*` 文件不含任何 `*DeathController`，产品 `HasManualDeathShow` 的白名单也没有它。
所以客机的死亡通道是通用 0x11 移除 + 产品死亡回放，与票面矩阵 N4 的 `C/P` `E+D` 一致，
**不是产品缺口**。量具必须把这条通道如实写出来，而不是用 healthHaver 的 0 冒充「没死」。

修法：

- 客机改为跟到死亡：`HighPriestReplicaDeathCheck` 每 0.5 s 同时认「副本消失」与
  「本端 healthHaver 归零」两条证据，任一条成立即记 `client-death-edge`；
  之后再过同样的 150 帧上限收尾。
- N4 按角色分档：主机写 `isDeadSeen=1 deathFrame=N`；客机写
  `replicaDeath=seen=1 deathFrame=N channel=replica-removal(no-dedicated-death-controller)`。
- `field-check.ps1` 增至 33 条，新增客机移除路径的正控与「客机没死」的负控。

## 7. h6：最终窗口（绑定提交后的字节）

目录 `build/hp-native-20261026-h6`。`status=NATIVE_OBSERVED_REVIEW_REQUIRED`、
`transportPassed=True`、`presentationPassed=True`、`runnerError=None`、`precheckStatus=PASS`。
产品候选 `0ABD5368C97341363C50728FCFB7F8BB3591B512C550530E06ED6FEB1F10A916`（未部署），**零 src 改动**。

### 7.1 验收输入身份与两端实测

h6 的四个夹具输入与提交后的工作树**逐字节一致**（`go-precheck.fileSha` 全 OK）：
`fixture.json` / `route.json` / 观察器 / `issue-registration.md`。产品候选
`0ABD5368C97341363C50728FCFB7F8BB3591B512C550530E06ED6FEB1F10A916`（未部署）。
双进程 `disposed=True failures=[]`。

| 角色 | N1 | N2 | N3 | N4 | N5 |
| --- | --- | --- | --- | --- | --- |
| A 主机 | `head=present=1 sprites=` 22 个 id；`amulet=present=1 sprites=` 数十个 | `hiddenFrames=205 recloak=restored=1 rendererOff=0` | `mergoStates=Idle>OutAnim>Fading>Firing>Unfading>InAnim>Idle transitions=6 darkEdges=2 darkOn=8951 darkOff=9313` | `isDeadSeen=1 deathFrame=9793` | `ambientBaseline=1.000 ambientMin=0.100 ambientRestored=9339 replica=seen=0` |
| B 客机 | `head=present=1 sprites=18 amulet=present=1 sprites=110 enabled=0/2399` | `hiddenFrames=2399 recloak=restored=0 rendererOff=2399` | `mergoStates=Idle transitions=0 darkEdges=2 darkOn=6058 darkOff=6381` | `replicaDeath=seen=1 deathFrame=6840 channel=replica-removal(no-dedicated-death-controller)` | `ambientBaseline=1.000 ambientMin=0.100 ambientRestored=6410 replica=seen=1 samples=128 darkOn=6068 darkOff=6383` |

主机侧五项全部实测：入场 22 个 head sprite id、战斗期头部隐藏 205 帧后**确实恢复**
（`recloak=restored=1`）、Mergo 跑完整一轮 6 次转换、黑暗 2 条边、死亡帧、
环境光 1.000 → 0.100 → 复原本。客机同样五项全是实测行，没有一条 `unobserved`。

### 7.2 客机侧的产品缺口（本票确认，归 #318）

客机 head 全程 `enabled=0 sid=18 clip=- ron=0`（h6 2399 帧；h4 亦为 4168 帧），而主机同期轮换多个不同 sprite
（`gun_appear`/`gun_south`/`gun_southeast`…）与 10 个 clip。逐条排除后确认这是**产品缺口**：

- 读的对象是对的：同一窗口 `replica` 行给出 `headSid=18 amuletSid=110`，与 head 行一致；
  副本查找走产品 `enemyStates`，不是房敌人表（#88 第 5 处的教训已吸收）。
- 通道能力本身有限：0xAD 记录 72 B 只带 pathKey/collectionKey/spriteId/flags/material/变换/高度/RGBA
  （`src/EtgMultiplayerBossChildrenWire.cs:26-28`），**不含 clip 与动画器启用状态**。
  产品按身份镜像 head 与 amulet 两个精灵（`src/EtgMultiplayerBossChildren.cs:213-224`），
  但没有驱动副本上的 `AIAnimator`，于是客机只拿到一个冻结的 spriteId。
- 因此客机 N2 的 `hiddenFrames=2399 recloak=restored=0` 是**同一件事的推论**，不是第二个缺口。

本票据此把客机 head 动画通道记 `UNCOVERED(product-gap:high-priest-client-head-animator)`，
承接 **#318**（客机 Boss 剩余表现通道伞票）。这**不阻塞本票通过**，但阻塞「客机入场/战斗表现与
主机同源」这一格的关闭；票面矩阵 N1/N2 的附属对象列因此只能算主机侧达成。

客机 N3 `mergoStates=Idle transitions=0`：Mergo 是攻击行为状态机，客机副本不跑行为
（`HighPriestMergoBehavior` 在 `behaviorSpeculator.AttackBehaviors` 里），这与 #88 对
Treadnaught 的处理一致——N3 的**转阶段**判据由黑暗边（h6 两端各 2 条、h4 各 4 条，都实测到）成立，
Mergo 状态轨迹本身在客机是结构性不可得，已在下一节边界里写明。

### 7.3 性能：本轮读数被外部干扰，不作为产品结论

h6 的窗口成功率与**未被抢占**都不代表机器空闲：用户说明其在窗口期间使用电脑，
h5 更是直接因窗口被移出测试区（`WINDOW_OUTSIDE_TEST_CELL A`）作废。

**用户已说明：h4 窗口期间其本人正在使用这台电脑。** 因此本轮所有帧时读数都被同机负载
污染，包括两端死亡后 12 s 窗的高 p95 与 `ALLOC-SPIKE wallMs=305.9 / 268.5 / 220.5`
这类尖峰——它们反映的是**同机并发使用**，不是 boss 表现开销，也不是产品缺陷。

h5 还因窗口被移出测试区（`WINDOW_OUTSIDE_TEST_CELL A`）直接作废。
原样保留 h4 读数只作「本轮不可用」的记录，不写进任何性能结论：

| 窗 | 角色 | 帧数 | p50 | p95 | max | >50 ms |
| --- | --- | --- | --- | --- | --- | --- |
| 战斗 60–90 s | A 主机 | 3,473 | 5.32 ms | 12.76 ms | 97.38 ms | 3 |
| 战斗 60–90 s | B 客机 | 1,905 | 11.93 ms | 23.76 ms | 177.98 ms | 4 |
| 死亡后 12 s | A 主机 | 543 | 14.46 ms | 67.26 ms | 176.27 ms | 37 |
| 死亡后 12 s | B 客机 | 540 | 15.40 ms | 65.33 ms | 147.27 ms | 39 |

判定：**本票不给出性能验收结论**。若后续需要性能数据，应在没有同机并发使用的窗口重跑；
现阶段不把「未被污染的更快数字」拿来充数，也不把被污染的数字当成产品退化。
原始切片：`build/_perf89-h4.json`（脚本 `build/_perf89.ps1`，可再生）。

## 8. 验收边界

- 受控真实 prefab arena，只覆盖四层 `HighPriestRoom01` 的 elevator-direct 路线；
  不等于 Abbey/自然路线。
- 夹具血量上限 100、伤害与碰撞不取消 ⇒ **不能称为正常难度验收**。
- 性能：h4 窗口期间用户正在同机使用，读数被干扰 ⇒ **本票不给出性能验收结论**；
  需要的场合在没有同机并发使用的窗口重跑。本地帧时本来也不是 GPU、跨机或 Steam 终验。
- 客机 head 动画器未驱动（见 §7.2）⇒ 「客机入场/战斗表现与主机同源」这一格**未达成**，
  按 #318 追踪；本票不以主机读数替代客机侧。
- 客机 Mergo 攻击状态机结构性不可得（副本不跑 behavior），N3 的转阶段判据由两端黑暗边支撑。
- 票面矩阵里标 U 的格（灯光/屏幕/专属音效、转阶段特效）本票不判、不猜。

## 9. 本轮共 7 处缺陷

| # | 缺陷 | 归属 | 窗口 |
| --- | --- | --- | --- |
| 1 | 观察器采了数据却只写 `notes`，`N1..N5` 恒为 `unobserved` | 观察器 | 基线 |
| 2 | 包装 `presentation = observation.status -eq 'PASS'`，只读观察器永不写 PASS | run.ps1 | 基线 |
| 3 | pin 判据两端同判，客机结构性不 arm | run.ps1 | h1 |
| 4 | `fourLines` 不回退，`roomEntry` 那份是 `{"$ref":"1"}` | run.ps1 | h1 |
| 5 | 观察器退出等「环境光复原」，黑暗不保证到来 ⇒ `Summarize` 一次没跑 | 观察器 | h1 |
| 6 | `postKillHoldSeconds` 默认 4 s，进程在观察器收尾前退出 | fixture.json | h1 |
| 7 | 我把客机退出改成「见过副本即退」，只采 36 帧，把量具提前退出写成「产品没死」 | 观察器（自造） | h3 |

第 7 处是**我自己引入又自己修掉**的，如实记录：它一度让客机 N4 落到
`death-not-reached`，修法是跟到死亡边（副本消失或本端 healthHaver 归零）再过 150 帧上限。

## 10. 清理记录

- 本轮 `build/` 基线 **4,769,888 B**（构建后）。
- h1 清理：508,576,538 → 61,137,387 B（回收 447,439,151）。
- h2（启动失败）：66,414,843 → 16,228,207 B（回收 50,186,636）。
- h3 清理：整窗删除，回执与两端 SUMMARY 存 `build/_evidence89/h3-*`。
- 离线门工作目录与编译预检：795,063,749 → 772,716,282 B（回收 22,347,467）。
- 保留：`build/hp-native-20261026-h4/`（最终窗口完整证据）、`build/_evidence89/`
  （各轮回执与关键行）、`build/_perf89.ps1` + `build/_perf89-h4.json`、
  `build/EtgMultiplayerMod.dll`（本票候选身份）。
- 未删除：`.codegraph`、正式插件、游戏资源、存档、配置（本票未触碰）。
