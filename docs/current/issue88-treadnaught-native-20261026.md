# #88 Treadnaught 原生双端窗口记录（2026-10-26）

票：Gitea #88；测试 ID `boss-presentation-treadnaught-room`；工作树 `etgm-88-a4`，
分支 `feature/boss-treadnaught-88-332`。本文只记录真实原生窗口与其暴露的量具缺陷，
产品缺口仍按 [PREREG](issue88-treadnaught-prereg.md) §6/§11 归 #317 / #318。

## 1. 基线

- base(main) = `ab8913b9`（#80 收口后的 merge）。
- 夹具离线门（本轮改动后）：`STATIC-GATE checked=60 failed=[] PASS`、
  `compile-gate status=PASS self-check checked=41 failed=[]`。
- 产品候选 `FBF2103C463694AB71467528A3E503B1F079FD5EE8EE07255BCF085CD25AD9D3`
  （4,516,864 B，`build_and_run.ps1 -BuildOnly` 产出，**未正式部署**；
  `-BuildOnly` 非字节可复现，身份以实际加载的 `inputs/EtgMultiplayerMod.dll` 为准）。
- 本轮**零 src 改动**：两轮窗口暴露的问题全部落在夹具/包装/gate 侧。

## 2. t1：首次真实 `TankTreaderRoom` 双端窗口

目录 `build/treadnaught-native-20261026-t1`（A PID 38148 / B 22832），
候选同上。传输层第一次真正走通：

- 电梯 2→3 步**成功**（`INVALID(fixture:elevator-unavailable)` 四窗复现的那一步在本窗通过；
  这条与 #92 的阻塞记录相冲突，见 §5）。
- 两端都绑到真实 boss：`guid=fa76c8cfdf1c4a88b55173666b4bc7fb name=TankTreader(Clone)`，
  房间 `TankTreaderRoom`（`161afe90-79c4-45ed-8bcd-b7bb6ed22879`），`dungeonSha 9A5B77BF`，
  `fourLines` 四项两端全 true，`problem=-`，`normalRoomsCleared=0`。
- 舱盖第一次被真实驱动：两端 `hatchOpen=1 poppedHatch=1 popFrame=12021`
  （此前各窗恒为 `UNCOVERED(fixture:pop-hatch-not-driven)`）。
- 两端房间清理完成，`roomCleared=1 deathChain=1`。

t1 自身的 verdict 是 `INCOMPLETE(native-transport-or-runner)`，但原因只有一个包装缺陷：
`pinAuthority` 按角色判定写错（客机结构性 `client(n/a)` 被当成不匹配）。该缺陷已修，
并用 t1 的原始回执重放验证：`role=A bad=False pinUsed=True pinAuthority=host`、
`role=B bad=False pinUsed=False pinAuthority=client(n/a)`，两端 `fourRoom=True`。

### 2.1 t1 暴露的三处量具缺陷（都不是产品缺陷）

| # | 现象 | 根因 | 归属 |
| --- | --- | --- | --- |
| 1 | A `deathSeen=0 deathFrame=-1` | 共享夹具 `BossFixtureFindBoss` 只返回 `healthHaver.IsAlive` 的 actor（`tests/RealPlayBossPresentationFixture.cs:1084`）。`TankTreaderDeathController` 走 `ManualDeathHandling`，血量 0 之后主体仍在场跑完整个爆炸/碎屑序列（`decompiled/TankTreaderDeathController.cs:60-131`），但量具在血量归零的同一采样就换成 null，`BuildFrame` 里读 `IsDead` 的那段永远不执行 | 夹具 |
| 2 | A `deathShow=unobserved(field-missing:death-shows)` | `bossDeathShows` 只由客机回放路径累加（`src/EtgMultiplayerBossDeath.cs:140`）；`Treadnaught88FillProductTables` 开头 `if (role == "A") return;`，主机因此既读不到也本就没有这个计数器 | 夹具 |
| 3 | A `spawns=25/4/0 launcherCalls=0`（B 是 25/6/10） | 原生 show 是 25×0.3 s 爆炸 + 6×0.3 s 大爆炸，之后才 `debrisLauncher.Launch()`，约 8.7 s；A 侧 `postKillHoldSeconds` 用默认 4 s，进程在演出中途退出 | 夹具配置 |

同一批证据说明**产品侧没有问题**：B 端同一窗口正确回放出整段原生 show
（`boss death show started via TankTreaderDeathController.OnBossDeath`、
`spawns=25/6/10`、`deathShows=0→1`），A 端的 25 次爆炸 + 4 次大爆炸也是原生路径真实产出。

### 2.2 t1 的修法

- `RealPlayBossPresentationTreadnaught.cs` 新增 `Treadnaught88FindBoss(RoomHandler)`：
  先按共享夹具取活体，取不到时在房间活体列表里按目标 GUID 重新绑定，最后才退回上一次的引用
  （Unity 空引用即真的被销毁）。主机侧不再把「刚死、演出中」当「已消失」。
- N4 按角色分档：客机缺产品计数器才写 `unobserved(field-missing:death-shows)`，
  主机写 `deathShow=not-applicable(host-role)`；客机读到 0 时行里写明
  `deathSeen=0(healthhaver;client-path-is-replica-removal)`，用一个裸 0 冒充「没死」不再可能。
- `fixture.json` 增 `postKillHoldSeconds: 20`（默认 4 s 盖不住 8.7 s 的原生 show）。
- `static-gate.ps1` 新增 6 条（含 2 条负控）钉住上述三处，`self-check.ps1` 新增 6 条角色分档正负控。

## 3. t2：修完三处后重跑

目录 `build/treadnaught-native-20261026-t2`。同一候选、同一路线、同一 pin。

- 包装终态 `NATIVE_OBSERVED_REVIEW_REQUIRED`，`transportPassed=True`、`presentationPassed=True`。
- 三处 t1 缺陷全部翻绿，A 端死亡全部实测到：

  | 角色 | N4 |
  | --- | --- |
  | A 主机 | `spawns=25/6/10 launcherCalls=1 deathSeen=1 deathFrame=13258 deathShow=not-applicable(host-role)` |
  | B 客机 | `spawns=25/6/10 deathSeen=0(healthhaver;client-path-is-replica-removal) deathShow=1` |

  A 端 25 次爆炸 / 6 次大爆炸 / 10 块碎屑与 1 次 `debrisLauncher.Launch()` 全部实测，
  与 `decompiled/TankTreaderDeathController.cs:60-131` 的配置完全一致。
- N1 两端都有真实分档：A `introPhase=0..5 introRunning=103 introFinished=1`；
  B `entranceChannel=generic(#317)+children(0xAD) witnessed:intro-clip-sprites=2 phases=0,6,31`。
- N2 两端炮塔/guy/hatch/排气全部实测（B 的 `hatchOpen=0` 是客机侧的既知产品缺口，
  按 PREREG §11 归 #318，不当作通过）。

### 3.1 t2 暴露的第四处量具缺陷

B 端 N5 报 `replica=seen=1 retired=0`，而同一窗口产品自己写着：

```
enemy removal arrival #15 ids=37,68,69
boss death show started via TankTreaderDeathController.OnBossDeath
client replica boss gone frame=10183
BOSS-LOOP ... extant=0
```

两条读数不可能同时成立。根因是两个 finder 的语义被混成一条：

- `BossFixtureFindReplicaBoss()` 只在产品 `enemyStates` 里按 GUID 找，移除后必须返回 null；
- 观察器随后 `if (actor == null && role != "A") actor = BossFixtureFindBoss(room);` 退回**房敌人表**，
  拿到的可能是一个和副本无关的原生单位；旧代码在这一支里无条件
  `treadnaught88ReplicaSeen = true; treadnaught88ReplicaRetired = false;`。

即：**「客机还在画这个 boss」与「客机把房里的某个原生单位当成了它」在读数上同形**。
这与 #80 的影子缺陷同族（读数取错对象），因此按同一方式修：把「绑的是谁」变成一等读数。

第 4 处：

- 新增 `Treadnaught88ProductEnemyId(AIActor)` 与 `Treadnaught88HasReplicaComponent(AIActor)`，
  绑定来源分三档 `table` / `replica-object` / `native`，并连同 id 写进 N4/N5
  （`bind=<source>(id=<n>)`）与 `Summary`；
- `replicaSeen` 只在 `table` 或 `replica-object` 时置位，`native` 不再冒充副本；
- 包装的 presentation 判据新增：N5 出现 `replica=seen=1` 时，来源必须是 `table(` 或 `replica-object(`，
  否则整个窗口判红——这条让「副本已移除」不可能再被一个裸 `seen=1` 掩盖；
- 离线：`self-check` 新增 4 条（正负控覆盖 `bind=table(id=37)` / `bind=native(id=-1)` /
  native 不得写 `replica=seen=1` / table 必须写），`static-gate` 新增 4 条（含 2 条负控）。

## 4. t3：新判据第一次生效

目录 `build/treadnaught-native-20261026-t3`。

- 包装终态 `INCOMPLETE(native-presentation-not-implemented)`，`transportPassed=True`、
  `presentationPassed=False` —— **这是新判据按设计判红**，不是回归：
  B 端 N5 `bind=native(id=-1) ... replica=seen=1 retired=0`，来源不是产品登记表，
  因此 presentation 拒绝通过。
- A 端死亡仍是全绿：`spawns=25/6/10 launcherCalls=1`、`deathSeen=1`。
- 新 `bind` 读数已能对上产品对象：B 端 70 帧 `bind=table(id=37)`、26 帧 `bind=native(id=-1)`
  （`native` 的第一条是客机第 1 帧，副本表尚未建立，属正常早帧；其余集中在移除之后）。

### 4.1 t3 暴露的第五处量具缺陷

判红的方向对，但**理由还不够**：同一窗口 B 端最后一次采样是
`bind=native(id=-1) ... replica=seen=1 retired=0`，而产品日志写着
`client replica boss gone`、`BOSS-LOOP ... extant=0`。也就是说 `retired` 仍然撒谎。

根因：`treadnaught88ReplicaRetired` 只在一个 actor 都找不到的分支里置位，而
「退回房敌人表」这一级回退让 actor 永远不为 null，于是「副本已被产品回收、房里另有同名单位」
永远走不到那个分支。

第 5 处：

- 删除客机侧的房敌人表回退（`BossFixtureFindBoss(room)` 不再冒充副本）。副本查不到就是
  「副本已被回收」这个事实本身；
- 绑定一旦不再是副本（`table` / `replica-object` 之外）且此前见过副本，立刻置
  `replicaRetired = true`；
- `bind` 行补上对象自身身份 `guid=` / `name=` / `instance=`，让这条读数能与产品自己的
  `BOSS-ANIM id=` / `name=TankTreader(Clone)` 逐项对上，而不是只能相信一个来源标签；
- 离线：`self-check` 增至 47 条（含「失去副本绑定必须报 retired=1」的正控与
  「模型不替观察器补事实」的负控），`static-gate` 增至 69 条（含 3 条负控）。

## 5. t4：第 5 处生效，另暴露第 6、7 处

目录 `build/treadnaught-native-20261026-t4`。包装 `INCOMPLETE(native-presentation-not-implemented)`，
`transportPassed=True`、`presentationPassed=False`。

第 5 处已按预期生效 —— 客机 N5 变成诚实的
`bind=none(...) replica=seen=1 retired=1`，不再声称副本还在。A 端死亡仍全绿
（`launcherCalls=1 deathSeen=1 deathFrame=13176`）。

### 5.1 第 6 处：spawn 归属只按 prefab 引用不够

A 端 `spawns=25/8/10`，而死亡控制器的配置是 `25/6/10`。多出来的 2 次大爆炸说明
「prefab 引用 ∈ 控制器自己的列表」并不能证明这次生成属于死亡演出——同一批 prefab
可能被别的系统生成。原生三段的生成点全部落在
`specRigidbody.HitboxPixelCollider` 的矩形内（`decompiled/TankTreaderDeathController.cs:60-123`
的 `collider.UnitBottomLeft/UnitTopRight`），所以归属必须按**位置**判：

- 新 `Treadnaught88InsideDeathRect(Vector3)` 用 boss 自己的命中矩形判归属（留半格边界余量，
  因为原生 `RandomVector2(min,max,(1,1))` 上限不包含）；
- 四个 Harmony 观测点改为接收 `position`（`SpawnVFX` 3/4 参、`SpawnDebris` 的名字与原生
  签名逐字一致，Harmony 按名注入；参数名不符会静默拿到 `default(Vector3)`，
  那样所有生成都会被判在矩形内，等于没做）；
- 矩形外但 prefab 命中的生成计入 `excludedOutsideBossRect=` 并**写进 N4**，
  不做静默丢弃。

### 5.2 第 7 处：副本回收后读不到客机死亡计数器

B 端整窗 95 次 `deathShows=0`，而产品自己写着 `boss death show started via
TankTreaderDeathController.OnBossDeath`。根因是 `Treadnaught88BuildFrame` 里
`if (actor == null) return frame;` 位于 `Treadnaught88FillProductTables(frame)` **之前**：
副本一被回收，客机就再也不读产品表，而 `bossDeathShows` 挂在常驻插件上、
本来在副本消失之后仍然可读。

修法：`actor == null` 时先读产品表再返回。这条同时解释了 t2 的 `deathShow=1`（那时副本
还没被回收）与 t4 的 `deathShow=0` 为什么不同——不是产品行为变了，是量具在副本消失后
不再采样。

离线：`self-check` 增至 49 条（新增排除计数可见性正负控），`static-gate` 增至 74 条
（新增 4 条几何归属 + 1 条产品表读取，含 2 条负控）。

## 6. t5：第 6、7 处修复生效

目录 `build/treadnaught-native-20261026-t5`。

- **第 6 处确认生效**：A 端 `spawns=25/6/10 excludedOutsideBossRect=1` —— 与控制器配置
  完全吻合，多出的那次生成被几何判据排除并**写进读数**。B 端 `spawns=25/6/10
  excludedOutsideBossRect=0`。
- **第 7 处确认生效**：B 端 `deathShow=1`（71 次 0 之后翻成 1，正是 `boss death show started`
  之后），不再整窗 `deathShows=0`。
- 第 5 处保持：B 端 `bind=none(...) replica=seen=1 retired=1`。
- `excludedOutsideBossRect` 在死亡前的战斗段就已经出现 1 次，独立佐证了 t4 多出的那 2 次
  大爆炸确实来自死亡演出之外的生成，而不是原生多打了几发。

### 6.1 包装判据本身的第六处缺陷（我自己引入的）

t5 的包装仍判 `presentationPassed=False`，但四行实测全对。原因是我在 t3 加的那条
「`replica=seen=1` 时来源必须是 `table(`/`replica-object(`」判据写反了语义：

`replica=seen=1 retired=1` 是**正确终态**（这一轮确实见过产品副本，且副本已被回收），
而副本被回收之后当前绑定当然不再指向副本。按「最后一个采样还必须绑着副本」判，等于要求
**副本永远不被回收**。

改成自洽判据：

| 组合 | 判定 |
| --- | --- |
| `seen=1 retired=0` 且绑定就是副本 | 通过（副本仍在） |
| `seen=1 retired=0` 且绑定不是副本 | 拒绝（副本要么还在、要么已走，不能两头都不认） |
| `seen=1 retired=1` 且绑定不是副本 | 通过（已回收，且没再冒充） |
| `retired=1` 但 `seen=0` | 拒绝（没见过的副本不能被「退役」） |
| `retired=1` 但绑定仍是副本 | 拒绝（自相矛盾） |

主机行结构性 `host-role` 不适用。`static-gate` 改为钉住这条自洽规则
（`checked=75 failed=[] PASS`）。

## 7. t6：最终窗口

目录 `build/treadnaught-native-20261026-t6`，`status=NATIVE_OBSERVED_REVIEW_REQUIRED`、
`transportPassed=True`、`presentationPassed=True`、`runnerError=None`、
`precheckStatus=PASS`、`result.status=PASS`、`freshClient=True freshHost=False`、
双进程 `disposed=True failures=[]`。

### 7.1 验收输入身份（与当前工作树逐字节一致）

| 项 | 值 |
| --- | --- |
| 产品候选 DLL | `FBF2103C463694AB71467528A3E503B1F079FD5EE8EE07255BCF085CD25AD9D3`（4,516,864 B，未部署） |
| `fixture.json` | `E086A0F5618B661973BB915ED0037E0E236A269C5E5F7660DDDB51DD063817D6` / 1,271 B |
| `run.ps1` | `F6BF997F0AA34BD7013F63C06022B2CF2D01C201CD913ACD6ACAE7BECE4FC144` |
| 观察器 | `A1D76BD9EAEDDF9687E2B9AAE801DCFC2597D9CF9A16768583F5E0D60AD3D75B` / 63,321 B |
| `static-gate.ps1` | `F2EA75C4075C5586EDFBAA92DC0832BC33ECFFD893A139CD942895356B22EAE9` |
| `self-check.ps1` | `B623791C779A1D94D26D9F25019C0D3E5BE444322A0A56E1034992E6B25C640A` |
| 编译桩 | `77433819AC38598DE886D2694CAEE419ABAEF52E8B63980D2B2B2C0F094D47F6` |
| 安装校验 | `installedHash 54EB31AA07A9F13DE8548F760EB3030B7102EDA30B3FD6792D80451566930341` |

### 7.2 两端实测（t6）

| 角色 | N1 | N2 | N4 | N5 |
| --- | --- | --- | --- | --- |
| A 主机 | `introPhase=0..5 introRunning=119 introFinished=1` | `turrets=4 aimAtPlayer=1430 aimAway=1454 override=1450 enabled=2056 angle=-179.7..179.4`；guy 共 8 个 clip（`guy_intro` → `guy_in_gun` → 6 个 `guy_fire_*` → `guy_out`，`fire=1`）；hatch `hatch_intro/hatch_closed/hatch_open`、`open=1 poppedHatch=1 popFrame=14264` | `spawns=25/6/10 launcherCalls=1 excludedOutsideBossRect=1 deathSeen=1 deathFrame=16983 deathShow=not-applicable(host-role)` | `bossSeen=1 actorDestroyed=1 roomCleared=1 deathChain=1 replica=not-applicable(host-role)` |
| B 客机 | `clientIntro=seen=1 frames=2 phases=0,4,31,6 entranceChannel=generic(#317)+children(0xAD) witnessed:intro-clip-sprites=2` | `turrets=4 aimAtPlayer=2520 exhaust=systems=2 on=1260 particles=24` | `spawns=25/6/10 launcherCalls=1 excludedOutsideBossRect=0 deathSeen=0(healthhaver;client-path-is-replica-removal) deathShow=1` | `bind=none(...) replica=seen=1 retired=1 roomCleared=1 deathChain=1` |

N3 两端均为 `unobserved(phase-absent:no-independent-transition-confirmed)` —— 票面矩阵本项为 U，
相位确实不存在，不是「没实现当没发生」。

关键对照：A 端舱盖在本窗被真实驱动（`popFrame=14264`），这是继 t1 之后第二次实测到
`m_hasPoppedHatch` 闩；A 端 `spawns` 与控制器配置 `25/6/10` **逐项相等**，且界外生成被排除并写明
（`excludedOutsideBossRect=1`）；B 端 `deathShow=1`（产品回放路径）、
`retired=1`（副本已被回收）都如实落账。

### 7.3 性能（按本端真实事件锚点切片，不是按序号）

锚点：主机 = 原生 `boss health zero` 帧；客机 = 产品 `client replica boss removal` 帧。
窗口 = 锚点起 12 秒（覆盖 25×0.3 s + 6×0.3 s 的整段 show 与碎屑），排除 loading 帧。

| 角色 | 锚点帧 | 帧数 | p50 | p95 | p99 | max | >50ms | >100ms |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A 主机 | 16982 | 1,598 | 6.72 ms | 12.90 ms | 15.82 ms | 122.81 ms | 2 | 2 |
| B 客机 | 13634 | 1,382 | 7.22 ms | 14.06 ms | 28.59 ms | 104.63 ms | 2 | 2 |

两端超过 100 ms 的帧各 2 个，出现在演出启动/回收时刻。原始切片：
`build/_perf88-t6.json`（脚本 `build/_perf88.ps1`，可再生）。

**边界（2026-10-26 补记）**：t6 期间没有做同机并发使用隔离，也没有记录当时的机器占用。
用户在 #89 的窗口里说明其本人当时正在使用电脑，同类干扰同样可能落在 t6。
因此这两行是「当场观测到的帧时」，**不作为产品性能验收结论**；需要性能结论时应在
确认无人使用、无同机负载的窗口重跑并按同一锚点重新切片。

## 8. 验收边界

- 受控真实 prefab arena 不等于 Abbey/自然路线；本票只覆盖三层 `TankTreaderRoom` 的
  elevator-direct 路线。
- 夹具血量上限 100，伤害/碰撞不取消 ⇒ **不能称为正常难度验收**。
- 性能是本地双端进程的帧时，不是 GPU、跨机或 Steam 终验。
- `excludedOutsideBossRect` 只证明「矩形外的那次生成不属于死亡演出」，未进一步定名它是哪个系统。
- N3 转阶段在本票没有原生来源（票面 U），保持 `unobserved(phase-absent:...)`。
- 本票**零 src 改动**：产品路径未被修改，所有改动都在夹具/包装/gate。

## 9. 产品缺口（不变，按 PREREG §11 归属）

| 代号 | 承接票 | t6 读数佐证 |
| --- | --- | --- |
| `UNCOVERED(product-gap:treadnaught-exhaust-particles)` | #318 | B 端 `exhaustOn=1260 particles=24`，客机副本的排气由本地扫描驱动，不来自产品通道 |
| `UNCOVERED(product-gap:treadnaught-hatch-pop)` | #318 | B 端 `hatch=clips=- open=0 poppedHatch=0`（客机没有任何舱盖读数） |
| `UNCOVERED(product-gap:client-boss-intro-gull-only)` | #317 | 已由 #317 泛化落地：N1 现在实测 `entranceChannel=generic(#317)+children(0xAD)` |

## 10. 本轮共 8 处缺陷（全部在量具/包装/gate，无一在产品）

| # | 缺陷 | 归属 | 窗口 |
| --- | --- | --- | --- |
| 1 | 包装 `pinAuthority` 按两端同判，客机结构性 `client(n/a)` 被当不匹配 | run.ps1 | t1 |
| 2 | 主机侧只认 `IsAlive`，boss 死后仍在演出却被判「已消失」 | 观察器 | t1 |
| 3 | 主机 `deathShow` 用客机才有的计数器，报 `field-missing` | 观察器 | t1 |
| 4 | `postKillHoldSeconds` 默认 4 s 盖不住 8.7 s 原生 show | fixture.json | t1 |
| 5 | 客机副本回收后 `replica=seen=1 retired=0`（绑定退回房敌人表） | 观察器 | t2/t3 |
| 6 | spawn 归属只按 prefab 引用，多算 2 次大爆炸 | 观察器 | t4 |
| 7 | 副本回收后 `actor == null` 提前 return，客机读不到 `bossDeathShows` | 观察器 | t4 |
| 8 | 包装把 `seen=1 retired=1` 当违规（要求副本永不被回收） | run.ps1 | t5 |

## 11. 清理记录

- 本轮开始前 `build/` 基线 **381,142,043 B**。
- 结束清理：**3,287,471,295 → 807,184,164 B**，回收 **2,480,287,131 B**。
- 删除：t1–t5 五个完整原生窗口目录、`l88-t2..t5-compile` 离线门工作目录、
  4 个 `compile-preflight-boss-presentation-treadnaught-room-*` 预检目录、临时回放脚本。
- 保留：
  - `build/treadnaught-native-20261026-t6/` —— 最终窗口完整证据（含帧表、截图、回执）；
  - `build/_evidence88/`（352 KB）—— t1–t5 每轮的 `wrapper-result` / `go-precheck` /
    `process-finalization` / `result` / `network-result` 回执，加每端关键行与最后一次采样，
    足以复算各轮的判据结论而不需要整份 `player.log`；
  - `build/_perf88.ps1` / `build/_perf88-t6.json` —— 性能切片的脚本与读数（可再生）；
  - `build/EtgMultiplayerMod.dll` —— 本票产品候选身份。
- 未清理项：`build/treadnaught-native-20261026-t6` 的整份运行副本（含 `player.log` 与截图）
  在 #88 关闭并核对后按后续轮次清理；目前它是唯一能逐帧复算本票结论的输入。
- 不删除：`.codegraph`、正式插件、游戏资源、存档、配置（本票未触碰）。
