# R1 测试场地与用例编写规范

## 1. 范围

R1 是后续功能开发共用的测试设施，不是一次完成全部玩法测试的任务。
交付物是九房场地、固定锚点、用例合同、执行器、原生观察器、故障工具和可照用的模板。
少量代表用例用于证明设施可用。全武器、完整死亡复活、恢复、压力和协议专项随相应功能批次增补。
保留旧 53 个测试文件及自然地牢场景，不把已有 IP/B0/H1/H2/C/E1/G1/G2-lite 写成未开发。
`legacy-migration.csv` 是旧入口到机制/房间的路由表，`migrate-native` 等是复用方式，
不是迁移验收结论；实际实现程度以 catalog 的 Suite/Implemented 为准，实测结果以 run 为准。

R1 产品基线：protocol 17 / recovery 2，DLL SHA256
`0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73`。
R1 不运行任何模式的 `build_and_run.ps1`。后续批次另行冻结产品候选并更新观察适配。

## 2. 先选场地

资源位于 `tests/assets/test-dungeon/`，是已通过原生生成器加载的 JSON 等价房间资源，
不是要求用户另装 Alexandria 的资源包。参考固定源码和依赖取舍见
[地图设计记录](r1-test-dungeon-design-2026-09-13.md)。

实际拓扑：

```text
Entrance -> Hub -> T01 -> Exit -> F2
            |       原生短门往返
            +-> G1 -> T02 / T03 / T04
            +-> G2 -> T05 / T06 / G3 -> T07 / T08 / T09
```

| 房间 | 用途 | 可复用锚点举例 |
| --- | --- | --- |
| T01 | 玩家、姿态、身体观察 | spawn0..3、center、rollPad；完整名称以 JSON 为准 |
| T02 | 四条武器射击 lane | lane0..3、laneE0..3、laneM0..3、melee0..3 |
| T03 | 弹丸、反弹、贯穿、owner 终态 | burst、ownerTerminal、pierceA/B、bounceN/S |
| T04 | 原生战斗房及增援、真清门 | center、arena0..5、bossBay；Boss 专项仍需独立适配 |
| T05 | 货币、装备、独立消费 | coinSource、walkIn、consume、equipA/B |
| T06 | 环境、事件、地形效果 | blank、waterZone、oilZone、poisonZone、iceZone、tableA/B、breakA/B |
| T07 | 倒地与救援 | downA/B、rescueNear、cancelZone、hurtPad |
| T08 | 重连与恢复场地 | snapshotPad、outagePad、lateJoinPad |
| T09 | 固定负载与工作量测量 | arenaCenter、ring0..7、churnA/B |


锚点是 room-local cell，不是屏幕坐标或百分比。只用 `ExactAnchor` / `ScenarioOracle.TryAnchor` 换算。
未知、越界、落墙锚点必须 INVALID，不找“最近可走格”悄悄纠正。
改房间后用 `tools/update_r1_asset_manifest.ps1` 更新内容 hash，再跑离线校验和新布局确定性。
新增功能通常不改房间、seed 或 case ID。

T04 原生初始敌人和增援由 room resource 声明；敌人的死亡、封门和解封均由原生事件处理。
其余房间是特定几何和锚点设施，测试按自身合同创建并登记所需原生对象，不预先填满所有玩法。

### 2.1 T10 的门锁（`P5-21②d-2`）：**资产路线已试过并回退**，判据落在具名缺口上

`T10-01` 的门锁相（`RunDoorLockPhase`）驱动的是"**任一人解锁即对全队开启**"：四端先必须都读到同一把门并且都
`locked`，再由**一个客户端**按一次原生 `Interact(PlayerController)`（先给钥匙），然后四端**各自那扇门**都必须被
权威状态打开、只有开门者扣一把自己的钥匙、且必须走权威链路（`doorLockFallbacks==0`/`doorLockRejects==0`）。

- **测试地牢没有 lock-a-door**：原生房间装配不会生成 `InteractableLock`，所以这条判据在 T10 上默认落到具名缺口
  `R1-DOOR-LOCK-NO-LOCKED-DOOR`（`Log` + `door-lock` 观测行，既不算通过也不算产品红）。
- **资产路线（已回退，不要重试同一想法）**：曾在 `tests/assets/test-dungeon/T10.room.json` 里加一把
  `kind=lock` 的 `InteractableLock`（`lockMode=NORMAL`）＋锚点，并由 `TestDungeonFactory.MaterializeAuthoredLock`
  按 F.56 神龛同源的路子从原生房间原型取 prefab。**实机失败**：扫了 **1788 个原型一个都没挂 `InteractableLock`**
  （`R1 native InteractableLock prefab missing (scanned 1788 prototypes)`，见
  `build/four-player/r1-20260921-042937-928/A/result.log`），该异常把 `T10-01` 整档变成 `infra=INVALID`。
  按纪律回退：房间 JSON 与 `rooms.manifest.json` 的 T10 hash **逐字节还原**（`3D08982B…`），schema/资产/工厂里的
  `lock` 分支、目录条目的 `InteractableLock` 资产声明一并撤掉。
- **要跑正常路径需要什么**：一个**确定性**的 lock-a-door prefab 来源（与台账 F.45 对普通门"没有可独立取的
  prefab 入口"是同一类问题）。找到之后：资产 + schema 词表 + 物化器 + `rooms.manifest.json` hash 一起加回，
  再按 §8 的证据流程验证（届时缺口分支自然不会再触发）。

## 3. 新增用例

模板：[C# 模板](../tests/templates/R1Case.cs.template)、
[登记模板](../tests/templates/R1Case-registration.txt)。
模板编译验证由 `tools/validate_r1_authoring.ps1` 自动完成，生成的探针不会部署或执行。

1. 选择未占用的稳定 ID，例如 `T01-90`。先在 `TestCaseCatalog.All()` 登记合同，保持 `Implemented=false`、`Suite=draft`。
2. 新增一个 `FourPlayerScenario` partial 测试文件，按模板实现 `Prepare...`、`Execute...`、`Observe...`。
3. 在 `TestCaseActions.All()` 登记 source、执行方法和可选的 Prepare/Observe 方法。插在最终 `HUB-02` 前；这张表同时决定执行顺序，不再另写一张顺序表。
4. 将新源文件写入 `tests/r1-fixture-sources.txt`。不要把模板文件直接放进编译列表。
5. 写完完整动作、独立断言和复位后才改为 `Implemented=true`、`Suite=regression`。用单 case 实跑，记录真实 PASS/FAIL/INVALID。

编译/登记检查会拒绝：未知 case、重复登记、缺动作、动作返回类型不为 `IEnumerator`、
不存在的方法、漏编译源文件、未知房间/required anchor、缺断言或复位合同、非法时间预算、
draft 与 implemented 相矛盾、case manifest 与编译合同不符。
静态检查不能证明动作足以满足行为合同；评审和实测仍然必需。

### 3.1 必填合同

`CaseEntry` 的权威定义是 `tests/TestCaseCatalog.cs`。runner 导出 `inputs/case-catalog.json`
和逐端 TSV，catalog hash 同时覆盖动作绑定及执行顺序，不另维护一份容易过期的手写 `cases.json`。

| 字段 | 写法要求 |
| --- | --- |
| CaseId / RoomId / Title | 稳定机制 ID、实际房间、字面行为描述 |
| MechanismTags / RelatedFinding / MigratedFrom | 可按机制选择；注明需求或发现、旧断言来源 |
| RequiredAssets / RequiredAnchors | 资源/API 条件；锚点写 `T05/coinSource`；准确 gun/module 另查机制表 |
| Participants / InitialState | A=Host、B/C/D=三个客户端；明确每端真实初始状态和测试设置 |
| Actions | 发起者、原生入口、顺序、次数、阶段结束条件 |
| ExpectedObservations / ObservationSchema | 每端独立结果、精确 delta/集合/实例、版本、容差及不允许的替代证据 |
| FaultProfile | 预期故障；实际启用的 JSON/seed 由 runner 保存，不因填了文字就算注入成功 |
| Budgets | Prepare/AllReady/Execute/Observe/Quiesce/Reset 六项秒数，必须有限正数 |
| DeadlineSeconds | 旧兼容字段，必须等于 `Budgets.Execute` |
| ResetPolicy / ResetChecks | 具体释放/终态/残留规则，不写“恢复正常”这样不可检验的文字 |
| Suite / Implemented / ImplementationNotes | 用途与实现程度，不是运行结论 |

Suite 的含义：

- `reference`：设施的少量参考实现；加入此组不代表已实测 PASS。
- `baseline`：显式产品缺陷基线，失败仍是 product FAIL，不能为全绿改期望。
- `regression`：后续功能或保留的完整回归实现。
- `draft`：合同或部分动作草稿。完整 live selection 会拒绝，不记 PASS，也不改成 SKIP。

`CaseSet=all` 不会悄悄过滤草稿。默认是 `facility`，不执行玩法断言；
`references` 只选参考组，`baselines` 显式选择缺陷组。RoomSet 与 CaseSet 取交集，空交集报错。

`CaseSet=implemented`（F.49 / 决策台账第 9 条，已实现）是**只跑已实现用例**的选择器：

- 语义是 `RoomSet ∩ implemented`，草稿（`suite=draft` / `implemented=false`）被**过滤掉**，不是变成 FAIL，
  也不是 SKIP；正因为它会过滤，它**不能**和用例 token 组合（`-CaseSet implemented,T10-01` 会具名报错），
  否则一次回归跑会悄悄变成子集。RoomSet 里若一个已实现用例都没有，报 `IMPLEMENTED_EMPTY`（空跑不算通过）。
- 用法：套件级回归 `-RoomSet all -CaseSet implemented`；单房间回归 `-RoomSet T10 -CaseSet implemented`。
- 与 `all` 的分工：`all` 会拉进草稿并在 live 选择阶段以 `NOT_IMPLEMENTED full contract: <id>` 失败（这正是
  加这个选择器的原因）；`-AllowDraftCases` 则把同一批草稿变成真实 FAIL。想在**一条命令**里跑完"现有的一切"就用 `implemented`。
- 合同用例：`tests/R1FixtureContractTests.cs` 的 `selection` 组（离线 `tests/test_r1_contracts.ps1` 执行）；
  runner 侧探针在 `tests/test_r1_runner_contracts.ps1` 的 `implemented` 项。

## 4. 阶段合同

```text
Prepare -> AllReady -> Execute -> Observe -> Quiesce -> Reset
```

| 阶段 | 框架负责 | 用例负责 |
| --- | --- | --- |
| Prepare | 定位房间、登记 setup teleport、执行自定义 Prepare、捕获本地基线 | 检查准确资产、创建受控对象、挂好观察器；不得启动受测动作 |
| AllReady | 等全部角色保存不可变基线，验证 run/case/ordinal | 不在 Ready 后补读“执行前基线” |
| Execute | 启用 case-scoped gameplay 故障、执行动作、有界等待各端动作结束 | 原生输入/动作，明确发起者；可在同 case 做多事件子屏障 |
| Observe | 执行自定义 Observe、保存原生终态、等所有角色完成观察 | `CheckProduct` / `WaitForProduct` 检查原生结果，允许记录真实 FAIL 后继续取证 |
| Quiesce | 松输入、停止捕包、故障代理排空、短暂终态收敛 | 动作在返回前已停止；所需更长终态等待写入合同和有界观察 |
| Reset | 逆序 restore、原生清理 owned 对象、核对危险残留、四端清理屏障 | 在 Prepare/Execute 登记 own/restore；补充业务特有残留证据 |

自定义 Prepare 先于 `preparedBaseline`。跨事件时每端先建立 EventKey 和该事件基线，
再 `CoordinatedStage`，之后才允许源端执行。不要把“一端写 ready”当四端完成。
`T06-03` 是 event2/event3/silent、慢 Prepare/Observe 和重复事务的参考实现。

EventKey 采用 fixture 的 `run/case/ordinal/action/source`，再记录真实产品 txn/实体 ID；
没有的协议字段不能虚造。记录 source/native effect/terminal 的关联，不只比较最后一个 counter。
瞬时 VFX 在事件到来时锁存；不能数秒后才搜索，也不能把邻近事件的 VFX 算给当前事件。

### 4.1 复位与所有权

- 新建实例立即 `OwnCaseObject(obj)`，可逆 hook/属性/道具用 `caseRestores.Add(...)`，只保存和释放本测试持有的引用。
- 不按名字全局销毁对象，不清产品 ledger/tombstone/收益水位，不回写钱包/HP/统计来让下一个断言成立。
- pooled projectile 的原生归还要验证 `pooled && !spawned && !active && !dangerous`，不能要求 Unity 引用必为 null。
- `SameRoomReset` 只保证已声明对象和输入清理，不把已消耗奖励、破坏物或清过的房间伪造为初始状态。
- `ReloadFloor` / `NewSession` 用例必须位于本次选择末尾；下一次 runner 启动创建新的隔离会话。
  当前执行器不声称可以在一进程中任意重建这两种命名空间。需要该能力的功能批次应先补真实重载合同。
- 产品 FAIL 可以在清理 PASS 后继续下一例；设施异常或清理失败停止当前 run。下一次按 case 重跑是新 attempt，旧失败不覆盖。
- 卸载保留独立存档路径直到进程退出，防止 Unity 最后一次保存写到正式 Slot；正式存档由 runner 前后 hash 独立核对。

## 5. 断言与结果

原生结果使用 `ScenarioOracle`。产品反射字段只能定位对象或提供诊断，不能替代行为结果。

| 目标 | 合格证据 | 不合格替代 |
| --- | --- | --- |
| 钱包/HP | 每端原生 Currency、HealthHaver、护甲及精确 delta | counter 上升、强制四钱包相等、直接写值 |
| 身体/危险 | 准确 body 路径、instanceId、renderer/material/texture/mesh/alpha、真实 collider | shadow、gun、三角形或任意 MeshRenderer |
| 弹丸/敌人 | 精确实例/实体 ID 与 renderer/collider/HP/原生死亡的关联 | 只看到 spawn counter 或只读 tombstone |
| 门/换层 | 原生进入事件和 CurrentRoom、封门/清敌/解封、真实发车、floor/tileset/就绪 | setup teleport、房间名字、计数增长 |
| Goop | 原生管理器 cell 集合、定义、变性、危险/寿命 | 相似 VFX、仅发送/接收次数 |

`FIXTURE-01` 只隐藏 **fixture 复制体** 的身体，保留真实 shadow 资源，
验证同一个 oracle 必须拒绝它。这个预期反例的设施断言应 PASS，不能伪装成真实产品缺陷。

`Check(false, ...)` 表示前置/设施无效；`CheckProduct(false, ...)` 表示有效设施观察到产品不符。
观察器异常为 INVALID，不吞异常返回零。产品已执行但不符合期望的超时是 product FAIL；
玩家/房间未初始化、协调失败、动作调用异常则是 infra INVALID。

runner 退出码：0=设施有效且无产品失败，1=真实产品断言失败，2=设施/输入无效。
`infraResult=PASS, productResult=NOT_RUN` 是场地或观察器自测完成，不是产品全绿。
此 runner 自动重试次数固定为 0；所有重跑都是新目录，不把断言失败当启动挂起重试。

## 6. 故障与工作量

`tests/assets/test-dungeon/faults/` 有 clean、weak80、bad150、duplicate5、
first-request、first-ack、terminal、order21、order132、outage500、outage2000。
固定 seed 默认 438270。80±20ms/3% 和 150±50ms/10% 是单向延迟/丢包；
150ms 档还含 5% 重复，80ms 档不额外重复；`duplicate5` 单独验证 5% 重复。

消息 ID、角色、方向、触发次数必须与当前 codec 匹配。
例如当前 `first-request.json` 定向 CoinClaim，而非任意 case 的首个请求；
Blank 用例需要选择 Blank 类型，不能拿不匹配的 profile 声称故障已发生。
故障 JSON 先通过严格字段校验；不把 jitter 当显式乱序。

文件协调通道独立于 UDP gameplay 代理。每条实际交付记录包含 case key、角色、方向、
接收/发送序号、message/txn、payload hash、决策和单调时间；以 `fault/*-delivery.tsv` 为准。
故障字段 `includeControlInOutage` 指游戏 UDP 中的握手/心跳，不包含 fixture 的文件协调通道。
quiesce 只在真实队列排空后 ACK，取消不会将上一例悬挂包交给下一例。
未触发规则、未凑齐显式重排窗口、故障队列残留必须在验收中报告，不能只看 runner 启动参数。

武器机制清单位于 `weapons.json`，当前 18 个明确资源 profile。
运行时 `weapon-manifest.tsv` 校验 gunId、名字、模块数量、组件、shoot style 与资源指纹。
这证明资源可绑定，不证明 charge/parry/transform 等完整玩法均已测过。
`RunWeaponSequence` 是可复用的动作草稿；全机制 witness 随后续功能批次补，不为填满数量随机发枪。

T09 使用 `workload.json` 和 `WorkloadManifest/EffectiveCombatSeconds` 输入，
驻留/更替/有效战斗字段保留。B/2B/5B 数值与 1200s soak 在 R6/R7 校准，R1 不虚称压力验收关闭。

## 7. 可执行入口

工作目录为 `multiplayer_mod`，用 **Windows PowerShell 5.1**，不是 PowerShell Core。
下面都是测试侧入口，不编译或部署产品：

```powershell
# 新用例静态合同、动作/编译登记、真实 fixture 与模板编译；不开游戏
.\tools\validate_r1_authoring.ps1
.\tools\run_contract_tests.ps1 -Batch R1

# 默认仅验九房设施
.\tests\run_r1_dungeon.ps1 -LaunchGame

# 参考组或直接重跑一个房间/用例
.\tests\run_r1_dungeon.ps1 -LaunchGame -CaseSet references -TimeoutSeconds 600
.\tests\run_r1_dungeon.ps1 -LaunchGame -RoomSet T05 -CaseSet references
.\tests\run_r1_dungeon.ps1 -LaunchGame -CaseSet T06-03

# 保存独立缺陷基线；失败退出码 1 不代表设施坏了
.\tests\run_r1_dungeon.ps1 -LaunchGame -CaseSet baselines

# 套件级回归：只跑已实现用例（草稿被过滤，不会以 NOT_IMPLEMENTED 拒跑）
.\tests\run_r1_dungeon.ps1 -LaunchGame -RoomSet all -CaseSet implemented

# 故障输入示例，必须检查实际交付轨迹
.\tests\run_r1_dungeon.ps1 -LaunchGame -CaseSet T06-03 -FaultScript tests/assets/test-dungeon/faults/weak80.json

# 生命周期设施自测；load-failure 有意返回 infra INVALID，检查它的清理证据
.\tests\run_r1_dungeon.ps1 -LaunchGame -FacilityCheck native-control
.\tests\run_r1_dungeon.ps1 -LaunchGame -FacilityCheck load-failure
.\tests\run_r1_dungeon.ps1 -LaunchGame -FacilityCheck startup-timeout -RoleCount 1

# 批量验设施；只补跑指定条目时，每条仍创建新的 attempt，不覆盖原失败
.\tools\run_r1_facility_suite.ps1 -LaunchGame -Set core
.\tools\run_r1_facility_suite.ps1 -LaunchGame -Set faults -EntrySet 'terminal,order21,order132,duplicate5,outage500,outage2000'
```

所有选择均可先加 `-CompileOnly` 预检。该模式允许列出 draft 合同，但 live 模式拒绝未实现合同。
`-CaseManifest <json>` 校验外部合同副本与已编译 catalog 完全一致，不动态替换动作或降低断言。
`startup-timeout` 是响应正常的菜单等待，runner 五秒到期回收本次进程，不制造系统未响应。
`run_four_player.ps1 -Scenario dungeon` 也转交同一执行器；旧自然地图用
`-Scenario currency -Isolated -LaunchGame` 等安全入口，不调用会改固定输出的旧整轮脚本。

复用同一 fixture：后续 run 指向前一次的 `inputs/candidate-manifest.csv`（`-CandidateManifest`）。
输入或二进制变化就 INVALID，不重建来凑旧 hash。不同 seed/故障/选择另记 `parameters.json`，
比较确定性时同时核对这些参数。四开期间不改被测源文件/资产。

## 7.1 帧时判据：为什么不能用绝对 `33ms`

**一句话**：绝对 `>33ms` 占比在四端 present 量子不同时**没有可比性**，它数的是"这一端的显示量子"，不是"我们造成的卡顿"。

实测（第 18 轮，`GorgunLagPrep` 只读定性 + 三个 run 交叉；四端记录的 pacing 设置完全相同 `targetFrameRate=30 vSyncCount=1`，
但实测帧率稳定分成两组，跨三轮、跨 `gorgun-arena`/`twins-arena` 复现）：

| 端 | 实测 p50 | 换算 fps | 同一战斗段（~23.0~23.7s）帧数 |
| --- | --- | --- | --- |
| A / D | 9.6 ~ 11.6 ms | 81 ~ 101 | 2154 / 2395 |
| B / C | 16.3 ms（≈61Hz 量子） | 57 ~ 58.5 | ~1440 |

⇒ p50=16.3ms 的端掉一个量子就是 **33.4ms**；p50=9.6~11.6ms 的端**同样的绝对损耗**只到 ~27ms。我们代码的份额实测≈0：
B 全程 5853 帧里 `netStalls=1`（A=0），`stalls50=58` = 31 descheduled + 4 GC + 22 other + **1 ours**。

**三条判据（`run_four_player.ps1` 的 `Get-PacedLongFrameVerdict`，`tests/test_bosscase_gates.ps1` 直接钉它）**：

1. **硬门（与 pacing 无关）**：`netStalls == 0`（产品自己记的"这次长帧归我们"）。
2. **长帧门只在四端 p50 同带时启用**（`max/min ≤ 1.3`）：判据是"**超过本端 2×p50 的帧占比 ≤ 5%**"
   （阈值依据：B 端实测 2.6%（38/1447）距 5% 有 ~2× 余量；用户现场是 ~5fps ⇒ 95% 的帧都是长帧，距缺陷 ~19× 分离）；
   同带前提下再保留绝对陈述 `p95 ≤ 33ms`、`p99 ≤ 50ms`。
3. **p50 不同带 ⇒ 绝对读数降级为记账**：打具名行 `…-LONGFRAME-SKEW p50A=… p50B=… ratio=…`，**不判红**
   （那是机器/present 量子差异，不是产品缺陷）。跨端对照项也改用**归一化**份额（`over2q`），
   因为两端量子不同时绝对 `over33` 差本身就有偏差。
4. **pacing 前置**：每跑打印四端 `p50`/`ratio`/`capMode`/`targetFrameRateStart`/`vSyncStart`；
   `capMode` 不一致仍是硬门（`TWINS-FRAMES-CAP-FAIL`/`GORGUN-CAP-FAIL`），
   设置一致而实测分成两组 ⇒ 具名 `…-LONGFRAME-SKEW`（环境级，不判红）。

夹具侧：`bosscase-twins-frames.tsv` / `bosscase-*-frames.tsv` 新增两列 `over2q`（>2×本窗口 p50 的帧数）与
`netStalls`（本窗口 `perfStallsAttributed` 增量，单调计数取 min/max）。

## 7.2 环境解析判据：为什么主机端 `found=0` 可以合法

`tests/FourPlayerEnvironmentScenario.cs` 的"四端解析请求物件"这一步，读数行是：

```
ENV-RESOLVE role=<X> target=(x,y) candidates=<本端全部实例> live=<本端活体> found=<0|1>
            nearestUnits=<n|none> reason=<found|already-broken-local|absent>
            inRangeBroken=<3 单位内存在但 broken/disabled 的实例数> nearestBrokenUnits=<n|none>
```

**为什么主机端会先天少候选（一句话）**：主机是每一笔客户端请求的**执行者**（`src/EtgMultiplayerEnvironment.cs:958-1036`
走原生 `Break()`），它比客户端更早销毁对象 ⇒ 实测主机 `candidates=119` 而客户端 `142/139`，**不是布局差异**；
夹具自己的注释（`tests/FourPlayerEnvironmentScenario.cs:1315-1319`，第 14 轮）早就记录了这个竞态。

**判据（第 19 轮主控批准的口径）**：

| 角色 | 要求 |
| --- | --- |
| 请求者（B/C/D） | **硬要求 `found==1`**（发请求前必须看得见活体）——不放松 |
| 权威端（A） | `found==1` **或** `reason==already-broken-local`（本端已把它打掉） |
| 任意端 | `reason==absent && live==0` ⇒ **红**（3 单位内连实例都没有 = 真缺口） |

`already-broken-local` 必须有**正向证据**：同一 3 单位内存在 `MinorBreakable` 实例但 `IsBroken`/`!enabled`
（`inRangeBroken>0`、`nearestBrokenUnits` 给出距离）；没有证据的一律红。失败消息带
`candidates/live/nearestUnits/reason/inRangeBroken` 全部数字。

**没放松的断言**：请求者仍然必须解析到活体；物件最终在四端都变 broken/消失的那两条（`requestPot == null ||
!activeInHierarchy || IsBroken`）原样保留；`corpse`/`corpseTint` 那类真断言不受影响。

**同族的两个"结构性 0"**（写判据时必须知道）：`goopBaseline*` 的 `fin/fins/keep` 与 `ex`/`bwhole`
**只在安装侧（客户端）增长**，主机结构性为 0（`src/EtgMultiplayerGoopBaseline.cs:964-966` 无排队安装即 return、
`:1078-1093` 在 keep 集上重数）⇒ `CROSS-END-AGREE kind=goop-detail` 的 `fin` 同量级比较只做**客户端之间**，
主机只记 `cells/ch/rd`，判据行里写 `hostFinNotApplicable=1`；四端全空表时给具名结论 `GOOP-DETAIL-EMPTY agree=true`
（"空表一致"，不是"没跑"）。

## 7.3 shots 档的四个口径修正（第 19 轮）

**① 复现体"没动"的归因必须看窗口长度。** `stale-replica` 的判据是"窗口内位移 > sqrt(0.05)=0.224"，
而**采样窗口**（`classSpanMs`，类复现体被采样的跨度）与**绘制窗口**（`observedMs`，复现体被画的时长）
是**不同源**的两个数，不能互推 ⇒ `shot-class-*.tsv` 两者**各占一列**。当 `classSpanMs` 比判动窗口
（250ms）还短时，夹具把 `moveTarget` 记 **`insufficient`**、规则给原因码 **`insufficient-window`**，
门只**具名记账**不判红（实测 6 条 `stale-replica` 全属此类：位移 0.456~1.720 全过阈值，只是窗口 13~55ms）。
短命类（on-death / in-flight 二级弹）的判据因此就是"**窗口内位移 > 0.224**"，不再要求 250ms 的窗口。

**② 判"暗"必须有正测量（第 22 轮对齐成表）。** 判据表：

| 读数 | 判定 |
| --- | --- |
| `litPixels=-1 && changedPixels=-1`（或 `pixelSource` 退化到 `none@0x0-*`） | **没测到** ⇒ `unmeasured-pixels`（豁免） |
| **任一侧 >= `minPixels`**（有正读数） | **测到了** ⇒ 照常判 GREEN / dim / stale（**有正读数就不看投影框**：实测 `lit=0 changed=820 pixelSource=mesh-quads/950 samples=23 presented=1` 属此类，绝不能被当"没测到"豁免——mesh 载体的读数本来就不走投影框） |
| 两侧都 >= 0 但都低于阈值 + 框**退化**（`<2x2` 或 `<8px`，如 69×1） | **没测到** ⇒ `unmeasured-pixels` |
| 两侧都 >= 0、都低于阈值 + 框可用（`>=2x2 且 >=8px`） | **测到了但没点亮** ⇒ `dim-replica`（**红**；规则侧另有 `SHOTS-DIM-PRECONDITION-FAIL` 兜底前提） |

**②b `made` 与 `vis` 必须分开（第 22 轮仲裁）。** 旧实现把三种形态混成一个 `presented=0`：
①**从未创建**（被 `HandlePlayerShots` 的头闸/乱序/同 id 描述变三个**静默闸**丢掉）；
②**创建后早于测量窗结束**（bee 寿命 ≈200ms，而接收窗口开在 `-fired` 屏障之后；tiger 2.5s 必被采到）；
③**创建了但被画成不可见**（射手端 `renderer.enabled=0` 经 `flags&1` 忠实镜像）。
⇒ 夹具列新增 `made`（**只看表条目**：`teammateShots[key] != null && visual != null`，**不要求**
`activeInHierarchy`/`renderer.enabled`）与 `vis`（严格：在屏且渲染开着），且两者**都是粘性**的
（"曾经成立"就一直成立，否则形态②会被误记成①）；`presented`（规则语义"能画"）取 `made`。
**判定表**（配合产品侧 `[shots-make]` 每新 id 一条 + `[diag] shots=` 的 `:hdr/:seq/:desc` 三闸计数）：

| 现象 | 结论 |
| --- | --- |
| 收端**没有**该 id 的 `[shots-make]` 且三闸计数有涨 | ① **产品缺口** |
| `[shots-make] flags=0`（或 `made=1 vis=0`） | ③ 创建了但被画成不可见 |
| `[shots-make] flags=1` 但 `made=0` | ② **时序**（窗口太晚；看粘性 `made`） |

门侧具名分类 `SHOTS-NO-REPLICA-NOT-SENT … made=<0|1> vis=<0|1> => classified shape-N-…`（红照旧）。
另：`shotReplayCapDrops`（`:rcap`）已在四计数内，上限丢帧可直读（实测 D 端 `:rcap17`）。

**③ 收端连副本都没拿到**：`reason=no-replica` 且 `presented=0` 且**四个丢失计数全 0**
（`shotEndedLatchDrops`/`shotCapacityDrops`/`shotFrameRejected`/`shotReplayCapDrops`）⇒ 门具名分类
`SHOTS-NO-REPLICA-NOT-SENT`（"帧/副本没到"，**发送/路由方向**），**红照旧**；四计数缺任一 ⇒ 仍走 `SHOTS-PENDING-COUNTERS` 记账。


采样框**两个方向都要 ≥2px 且面积 ≥8px**（实测 `charge:railgun` 的框退化成 `69x1` ⇒ 面积够但形状没意义）。
⇒ `dim-replica` **只允许**出现在"有正测量 + 框 ≥2x2/≥8px + `presented=1` + `onScreen=1`"时；
门另有一条 `SHOTS-DIM-PRECONDITION-FAIL`，前提一破就判**夹具/规则自相矛盾**（不是产品红）。

**③ 收端丢弹的三个产品计数。** 行里新增 `shotEndedLatchDrops`/`shotCapacityDrops`/`shotFrameRejected`
（`-1` = 产品这一版还没发布，`ShotCounter` 找不到字段就是 -1）。**没到手**时 `no-replica` **既不算产品红
也不算夹具缺口** ⇒ `SHOTS-PENDING-COUNTERS` 具名记账并点名缺哪几个；三个数一旦就位，红照旧（自检里
`lost-shot`/`never-presented-is-a-product-red` 两条就是靠发布这三个数保持红的）。

**red-capable 自检**：`powershell -File tests/test_shots_class_gate.ps1` 用合成行驱动门本体，
59 条用例里既有"发三个计数 ⇒ `RED(no-replica)`"，也有"不发 ⇒ `SHOTS-PENDING-COUNTERS`"，
还有 `unmeasured-pixels`/`insufficient-window` 走具名记账、`dim-replica` 前提破 ⇒ `SHOTS-DIM-PRECONDITION-FAIL`。

**④ 还没做的**：shooter 行缺**每实例 `lifeMs`**（"复现体寿命 vs 射手弹寿命"）。夹具目前**没有**射手侧的
实例句柄（没有 owner 侧 `PostProcessProjectile` 订阅，也没有 spawn/destroy 时间戳）⇒ 要补的是
"射手在自己发火时订阅实例 → 记 spawn 时刻 → 检测销毁/超时 → 行里出 `lifeMs`"这条链路。

## 7.4 shots 表读列的铁律：**按表头名**，不许按位置（第 20 轮事故）

**事故**：`shot-class-*.tsv` 的行尾新增四列（`shotEndedLatchDrops`/`shotCapacityDrops`/`shotFrameRejected`/
`classSpanMs`）时，读列的地方仍是位置索引（`tests/FourPlayerShotsWeapons.cs` 里 `Rule.fired = values[32]` …）。
列一挪，`fired/spriteReady/templateResolved/chargeRequired` **整体错位 4 列** ⇒ 每个 receiver 行
`AdoptShotClassShooterRow` 拿到的 `fired = shotEndedLatchDrops(=0)` ⇒ 四端各 15~16 行 `RED(not-fired)`，
把整条链罩住（铁证：tiger 行 `shared=1 presented=1 samples=17/136/263` 却判 `not-fired`）。
**这次是静默的**：门在 `SHOTS-CLASS-FAIL … created no native projectile` 里只查 shooter 行，错位只在
**receiver 行的 verdict** 上现形。

**铁律**：`shot-class-*.tsv` 的任何字段都**按表头名**取（`ShotColumnIndex`/`ShotCell`）。
新增列只能**追加在行尾**，并且**不得**让任何按位置读的代码活下来；表头缺失即返回 `null`（不猜、不兜底）。
runner 侧本来就是表头驱动（`$row.fired` 等），不受影响。

**同批口径（保留）**：`unmeasured-pixels` 只可能出现在**真正在判"画没画"的那一端**；射手行的
`presentationJudged=false` 天然豁免（它没有像素读数 ⇒ `pixelSource=none`、`lit/changed=-1`），
`MeasuredPixels` 的守卫必须放在这条豁免**之后**。离线自检：`tests/run_shots_rule_offline.ps1`
（`csc` 编 `ShotsVisibilityAccounting.cs` + `ShotsVisibilityCounterexamples.cs` + 控制台 `Main`，
`SHOTS-RULE-PROBE failures=0` 才算过）。

## 7.5 敌人快照的位掩码 = **31**：位 3-4 是负向"隐藏"位（第 20 轮）

**布局**（`src/EtgMultiplayerMod.cs`，`MsgEnemySnapshot` 第 6 字节）：位 0 `flip=1`、位 1 `hittable=2`、
位 2 `visible=4`、位 3 `EnemySnapFlagGunHidden=8`、位 4 `EnemySnapFlagHandHidden=16`，
`EnemySnapDefinedFlags = 31`（解码器守卫 `if ((flags & ~EnemySnapDefinedFlags) != 0)`）。

**语义（关键）**：位 3-4 是**负向**位 —— **置位 = 权威端没在画那个部件**（枪/手）。极性是刻意的：
正向"在画"位无法与"旧端沉默"区分，只有负向才让"权威端真的没画"可表达。**非交换**（两位各管一个部件），
**旧端永不置位** ⇒ 兼容性判据从"三位置不变"变成"**前三位置不变 + 掩码 = 31**"，而**清位**一律解释为
"没有信息"（接收端保留自己的 clip 规则），**绝不当**"权威端在画"。消费者只用它**追加隐藏**，从不用它清空。

**门**：`tests/test_enemyvisual_contracts.ps1` 从产品源码读出布局（编码器正则**不再锚死收尾 `))`**、
只捕前三位的字面量，位 3-4 与掩码改由**具名常量声明**解析；解码器/守卫也认具名常量）并跑
`tests/EnemyVisualContractCases.cs`（25 条，含位 3-4 的负向语义、非交换、未定义位 = **32** 被拒、
"三位置不变 + 掩码 31"的协议断言）。**red-capable**：把 fl/vi/hi 或**两个隐藏位对调**当突变体 ⇒ 用例必须红。

**第 21 轮验收（twins）**：在 `BulletBroRepositionBehavior` 窗口内，`bosscase-twins-visual-combat.tsv`
**四端 weapon 掩码一致**，日志 `abits=11/10/01` + `gun=0 hand=0`；**反例**：把写方改回三位 ⇒ `abits=00`
且 `key=18` 四条 `TWINS-PHANTOM` 必再现。

## 7.6 environment 解析的第三因：`absent-on-authority`（第 21 轮）

`ENV-RESOLVE` 的原因码现在是四种：`found` / `already-broken-local` / **`absent-on-authority`** / `absent`。

* **为什么需要第三个**：`MinorBreakable.Break()` 是**销毁物体**（不留 broken 体）。权威端是每一笔客户端请求的
  执行者，它把自己那口锅打掉之后，本端**连一具实例都不存在**（`nearestLIVE=none`，`inRangeBroken=0`）⇒
  旧口径的 `absent` 会把"权威端已合法销毁"误判成缺口。
* **判据**：`role=A` 且 `resolveReason=absent-on-authority` ⇒ **接受**；请求者（B/C/D）的 `absent` 照旧红。
  产品侧证据：A `publish=4/destroyed=4`，B/C/D 各收到 4 条 `status=1(Broken)` ⇒ 销毁公告送达并已应用。
* **同一 id 四端查同一物体**：这是下一轮的目标（不再靠本端"最近活体"扫描）。**依赖`P5-23`的稳定 id 与产品侧
  `ENV-IDS` 每层一次性转储**（契约 `ENV-IDS layer=<n> kind=<kind> count=<n> ids=<id,id,...>`，截断行写明
  `<truncated> n=`）——在产品发布之前，门对该转储取**具名记账** `ENV-IDS-DUMP-MISSING`（既不算绿也不算红），
  发布后按 `(layer,kind)` 做四端差集并**点名**差额 id/kind（`ENV-IDS-DIFF kind=… only-on A=3(12,45,46)`）。

## 7.7 `ENV-IDS` 四端差集与"同一 id 四端查同一物体"（第 22 轮）

**产品格式（照 `src/EtgMultiplayerEnvironment.cs` 的 `DumpEnvironmentIds` 实现解析）**：
`ENV-IDS floor=<n> k1=<总数> [id,id,…] k2=<总数> [] k3=<总数> […]`
—— 三类（k1 锅 / k2 大件 / k3 可破坏物）**每类上限 64 条**，超限时行内写
`...<截断> n=<总数>`；**每层打一次**（三类都重建过之后），换层复位。

**夹具读数**：`ENV-ID-LOOKUP role=… floor=… kind=… id=… map=<0|1> live=<0|1> scanned=<n>`
—— id 取**主机日志 `ENV-IDS` 的第一个非空 id**，四端用**同一个 id** 各查一次本端冻结表
（`map` = 本端表收录了它；`live` = 本端还能扫到活体，kind=1 走 `MinorBreakable`）。
夹具阶段的调用点是 `environment-break-target-resolved` 之后、并在其后加一道 `environment-id-lookup-done` 栅栏。

**判据（门）**：

| 情形 | 判定 |
| --- | --- |
| 某端**完全没有** `ENV-IDS` 行**且也没有** `skipped=budget` 行 | **红** `ENV-IDS-DUMP-MISSING <ends>`（**四端必打**：`Shrines` R5 已让每层开局主动把三类各重建/冻结一次——每 tick 一类、摊帧、复用 `EnvironmentIndexRebuild` + 扫描预算闸，客户端也跑 ⇒ 四端 player.log 各恰好一行 `ENV-IDS`） |
| 打了但带 `skipped=budget` | **不判红**，`ENV-IDS-BUDGET-SKIP <end=reason>` 记账（15s 到点仍不齐时产品照打一次并标注 ⇒ "预算受限"与"丢表"是两件事） |
| 行里带 `skipped=budget` 一类标记 | **不判红**，单列记账 `ENV-IDS-BUDGET-SKIP <end=reason>`——"预算跳过某类"与"这端从没打过表"是**两件事**，不许混判 |
| 四端都没 dump / 四端都没 `ENV-ID-LOOKUP` | **具名记账**（既不算绿也不算红，绝不假装测过） |
| 四端 `ENV-ID-LOOKUP` 的 `(floor,kind,id)` 不一致 | **红** `ENV-ID-LOOKUP-DISAGREE` |
| 有端打了 `ENV-ID-LOOKUP`、有端没打 | **红** `ENV-ID-LOOKUP-MISSING <ends>` |
| 主机 `live=1` 而某客户端 `live=0` | **红** `ENV-IDS-DIFF kind=… id=… missing-on=…`（真缺口，点名 id） |
| 四端都 `live=1` | 报 `ENV-IDS-DIFF none kind=… id=…`（其余实例数差异是时序/权威差） |
| 主机 `live=0` | 记账 `ENV-ID-LOOKUP-HOST-LIMIT`（权威端已销毁，四端对比本轮不可判） |

**shots 侧前置（不变）**：`shot-class-*.tsv` 的**列数 PARITY**（表头 vs 写行）或形状自检
`SHOTS-ROW-SHAPE-MISMATCH` 未出现，才是 shots 读数可信的前提。

## 7.8 门锁"全队开启"断言（`DOOR-LOCK-*`，第 23 轮 / P5-21②d-2）

**产品通道**（只读定位）：`src/EtgMultiplayerDoorLockWire.cs` 的 `MsgDoorLockRequest 0xA0`（client→host）+ 
`MsgDoorLockState 0xA1`（host→all），`[6] state`（`0=LOCKED` / `1=UNLOCKED` / `2=BUSTED`）、`[12..15] doorId`、
`[24] unlockedBy`、`[25] lockMode`、`[26] doorRevision`（`txn=0` 即**换层快照**）。
**注意**：这一线**不是** `0x9B/0x9C/0x9D`（那三条是宝箱传送器）。

**夹具读数**（environment 档，`ENV-*` 读法**不动**；新行独立命名）：
* `DOOR-LOCK-NO-SUBJECT role=…`：本端**没有**登记在 `LOCKED` 状态的门（具名记账，**不硬凑**）；
* `DOOR-LOCK-SUBJECT role=… kind=… pos=(x,y) doorId=… productState=…`：选题（身份用**产品自己的**
  `doorId`，夹具反射读 `doorObjectById`/`doorStateById`，**不在夹具里复算算法**）；
* `DOOR-LOCK-TRIGGER role=B doorId=… route=client-interact keys=infinite`：**客户端发起**
  （无限钥匙 + 站到门旁；产品自身 `DoorLockInteractRange=6f`）；
* `DOOR-LOCK-STATE role=… doorId=… locked=… busted=… ms=… productState=… [windowMs=3000]`。

**判据（门）**：① 四端必须落在**同一个** `doorId`（不一致 ⇒ 红 `DOOR-LOCK-ID-MISMATCH`）；
② 四端 `locked`/`busted` **逐字一致**且 `locked=0`、每端 `ms<=3000`（超出 ⇒ 红 `DOOR-LOCK-FAIL`，消息里逐端读数）；
③ 有端有 STATE、有端没有 ⇒ 红 `DOOR-LOCK-NOT-RUN <ends>`；④ 四端都没 STATE ⇒ 具名记账（不算绿不算红）。
**窗长 3.0s** 的依据：产品自身 `DoorLockTotalTimeout=5f`，留 2s 余量。

**red-capable（写死复现步骤）**：把任一**接收端**的 `DoorLockSync` 置 false（`Config Gameplay/DoorLockSync`）后重跑
⇒ `DOOR-LOCK-FAIL` 必须命中（该端 `statesRecv` 不涨、`locked` 仍为 1）。

**已知局限（诚实记录）**：若某端本轮没有 `LOCKED` 门（`DOOR-LOCK-NO-SUBJECT`），四端逐字比对退化为可用的那几端，
此时**"全队开启"未被完整验证**——该情形只记账，不判红，也不假装覆盖。

## 7.9 离线门名册（与其它门同格式、同位置口径）

| 门名 | 脚本 | 运行方式 | 判定 | 当前读数（2026-09-21 现场复跑） |
| --- | --- | --- | --- | --- |
| `OPCODE_REACHABILITY` | `tests/test_opcode_reachability.ps1` | `powershell -File tests/test_opcode_reachability.ps1`（离线：不 build／不 deploy／不起游戏，只读 `src/*.cs` 文本） | `exit 0` 且 `unreachable=0`；**自带突变自检**（从源码里删掉一条已声明 opcode ⇒ 必须变红） | `declared=136 values=117 reachable=117 unreachable=0 domains=3 aliases=19`；突变自检（`-SelfTest`：在 %TEMP% 的副本上删一条已声明 opcode ⇒ 必须红）本轮实测：`OPCODE_REACHABILITY_MUTATION removed=EtgMultiplayerMod.cs:4296 0x48 "else if (type == MsgGoopOps) { if (IsClient) HandleGoopOps(data); }"` |
| `FIXTURE-COMPILE` | `build/compile-fixture-check.ps1` | 同上 | `exit=0` | `exit=0` |
| `R1_OFFLINE` | `tests/test_r1_contracts.ps1` | 同上 | `222/222 PASS` | `TOTAL PASS 222/222` |
| `SHOTS-GATE` | `tests/test_shots_class_gate.ps1` | 同上 | `0 mismatched` | `61 cases OK, 0 mismatched` |
| `SHOTS-RULE-PROBE` | `tests/run_shots_rule_offline.ps1` | 同上 | `failures=0` | `SHOTS-RULE-PROBE failures=0 / EXIT=0` |
| `ENEMYVISUAL` | `tests/test_enemyvisual_contracts.ps1` | 同上 | `failures=0` 且突变体必须红 | `failures=0` |

**新增 opcode / 别名时怎么更新期望**：门**从 `src/*.cs` 现场解析**（声明对 = `(opcode, value)`，别名按别名表归并，
域 token 计数），所以新增 opcode 后**不必改门**：直接重跑，`declared/values/aliases` 自己变。**只有当某个 opcode
声明了却没有任何 handler 引用**时门才会红（`unreachable>0`）——那时要么补 handler、要么删掉悬空声明。
别名/域白名单若需扩充，改的是门内的期望表（`tests/` 内），改完**必须**让突变自检仍然通过（它保证门真能红）。

**runner manifest（`build/candidates/*.json`）**：由 `build/make_candidate.ps1` **自动枚举** `src/*.cs`、`tests/*.cs`、
`tests/*.ps1`、`tools/UdpFaultProxy.cs`（最新 profile：270 项输入、37 个门脚本）⇒ `tests/test_opcode_reachability.ps1`
**天然在册**（实测条目 `multiplayer_mod/tests/test_opcode_reachability.ps1`），无需手工登记；manifest→门的链路证明 =
该条目 + 门的 `exit 0` 读数。

## 8. 每次交付证据

每个 run/attempt 独立保存输入 hash、产品/fixture 副本、房间/武器/case manifests、
实际选择、四端日志/截图、原生事件、故障交付、阶段时间及 `fixture-cleanup.tsv`。
`A/B/C/D/result.ok` 是设施计数，`dungeon-<role>.tsv` 和各 case result 才给出产品计数。

`case-trace-<role>.tsv` 的 Prepare 是 setup，Execute 是动作阶段 wall time，
move/wait 是其中的子耗时，不能再加到 phase wall；Observe、Quiesce、Reset 单列。
fixtureCpuMs 测枚举器推进及 LateUpdate 观察/心跳的 CPU 时间，不含整个 Unity 引擎或 GPU，
也不是端到端产品性能归因。冷启动/选人/加载与有效动作时间分开比较。

旧新效率对照必须列清同等行为覆盖与缺测项，不能用一次专用短例冒充整轮加速。
`tools/compare_r1_efficiency.ps1 -LegacyRun <currency-run> -DungeonRun <T05-01-run>`
读取同一候选的两个四端 run，输出每端时间/钱包、输入 hash 和口径限制；不启动游戏。
旧代码没有阶段计时或 fixture CPU 的字段时保留 null，不按零秒计算。
R1-INFRA-READY 是设施可交付；公共 G、全部产品回归、真实四机/公网和发布仍另行关闭。
完成记录及下一轮提示词以 PROGRESS/PROJECT_STATUS 顶部及本批收尾报告为准。
