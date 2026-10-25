# 离场门 veto 诊断（产品票草案 PREREG）

- 票号：**#TBD（待 Lead 分配）**；来源：#92 GO-92b 窗口失败（`2→3` 电梯未推进）
- 基线：`main` = `5725195a`（epoch 97 后；`8152378f`、`1d08940f` 均已合入）；代码戳 `e0b31a7e… @ 7822f6d4`；`src` 树 `1eb93a6d`
- 本文件是**草案**（`-- src` = 0）；未获 Lead 批准前不改产品代码。

## 1. 现象（一次窗口，两行诊断原文）
```
A2013 phase=after-depart arrived=false rawState=[Tribool] 2 clip=bullet_elevator_open completedHooks=1 departPath=platform-trigger floorBefore=1 floorAfter=2
A4909 phase=after-depart arrived=false rawState=[Tribool] 1 clip=bullet_elevator_open completedHooks=0 departPath=native-DoDeparture-fallback floorBefore=2 floorAfter=2
```
- 1→2 成功；2→3 失败；两层 prefab 名不同（`Elevator_Departure_Castle` / `Elevator_Departure`）。

## 2. 假设与判读（已做到的离线核对）
| 假设 | 结论 | 依据 |
| --- | --- | --- |
| H3 「产品只匹配 `Elevator_Departure_Castle`」 | **排除** | 补丁按**类型**挂载：`src/EtgMultiplayerExits.cs:32-47`；扫描 `Resources.FindObjectsOfTypeAll<ElevatorDepartureController>()` `:152-159`；全仓仅 `src/EtgMultiplayerMod.cs:1166` 一处注释提到该名字 |
| H1 「离场门前缀 veto 了 `DoDeparture`」 | **主因候选** | `DoDeparture()` 先无条件 `m_isArrived=Tribool.Complete`（`decompiled/ElevatorDepartureController.cs:497`）再 `TransitionToDoorClose`（`:512`）/`AnimationCompleted` 订阅（`:284`）⇒ 观测到状态仍 Ready(1)+`completedHooks=0` ⇒ 原方法体未执行；产品侧唯一拦截点是 `ExitDeparturePrefix`（`src/EtgMultiplayerExits.cs:65-71`） |
| H2 「夹具 fallback 打到另一个实例」 | **待排除（判别手段已就位）** | fallback 行打印 `target=<name>#<id>`、`found`/`eval` 行打印 `instance=<name>#<id>`；**两者相同只排除 H2 一个假设，不构成 H1 成立** |

### 2.1 判读口径（窗后第一步，R13：观察 ≠ 判据）
- **同实例**（`instance=` == `target=`）⇒ **只排除 H2**；H1 仍是剩余假设之一，必须联合判读 `arrived` / `rawState` / `completedHooks` / `floorBefore` / `floorAfter` / `enqueued` / `consumed`：
  - `rawState` 仍 `Ready` 且 `completedHooks=0` ⇒ 只能说明 `DoDeparture` 体未执行（`decompiled:497` 会先置 `Complete`）；仍未区分「前缀 veto」与「`m_isArrived` 未置位 / 回调未挂上」；
  - `floorBefore/After` 已前进但计数未消费 ⇒ 属 `DelayedLoadNextLevel` 记账问题，**不是** veto；
  - `enqueued/consumed` 有进展或 `rawState=Complete` ⇒ veto 假设需重估。
- **不同实例** ⇒ H2 成立、属夹具问题，先修夹具，不开本票。
- **禁止**把「同实例」直接写成「前缀 veto 成立」。

## 3. 交付内容（产品侧，最小面）
1. **veto 原因日志**：`EvaluateExitGate` 返回 false 时打一行 `Exit gate blocked: reason=<...> roster=<n> platform=<x,y> blocked=[slot:dist,...]`；成功路径保持现有 `Exit gate open: ...`。
2. **每次 `DoDeparture` 决策留痕**：前缀入口打 `Exit gate eval: instance=<name>#<id> arrived=<state> verdict=<allow|veto:<reason>>`（仅在 session 内、每次调用一行，禁止刷屏）。
3. **不改门语义**：仍 fail-closed；只在日志里说明为什么 closed。

### 3.1 `reason` 闭集（Lead 硬边界②：不许自由文本）

**主集（Lead 指定的四族）**

| `reason` | 触发条件（代码位置） | 附字段 |
| --- | --- | --- |
| `blocked-players` | `ExitGateSatisfied` 中存在 blocking slot 满足 `(observed[i]-platform).sqrMagnitude > radius²`（`src/EtgMultiplayerExits.cs:88`） | `blocked=[slot:dist,…]`（每个越界 slot 的实测距离，两位小数） |
| `roster-incomplete` | 循环结束 `anyBlocking == false`（`:96`）⇒ 无任何 blocking slot（全部未连接/已倒地）⇒ **无人可离场**（fail-closed） | `roster=0`（blocking 计数）+ `connected=<n>` |
| `readings-missing:roster` | `observed == null \|\| blocking == null \|\| observed.Length != blocking.Length`（`:79`） | `roster=-1` |
| `readings-missing:platform` | `platform` 坐标非有限（`:80`），或 `elevator.spawnTransform == null` 且 `transform` 也取不到（`:99-101`） | `platform=nan|none` |
| `readings-missing:radius` | `radius` 非有限或 `<= 0`（`:80`，配置异常） | `radius=<值>` |
| `readings-missing:position` | 某 blocking slot 的位置非有限（`:87`） | `slot=<n>` |
| `platform-dist` | 平台可读，但**本地 host 玩家**与平台距离 `> ExitHintDistance(12f)` ⇒ 与 `blocked-players` 区分的「根本没走到平台」 | `hostDist=<d>` |

**子集 `gate-unavailable:<state>`（`EvaluateExitGate` 早退，`:93-97`；需 Lead 批准后才允许，因超出四族）**

| `reason` | 触发条件 |
| --- | --- |
| `gate-unavailable:elevator-missing` | `elevator == null` |
| `gate-unavailable:game-missing` | `gm == null` |
| `gate-unavailable:loading` | `gm.IsLoadingLevel` |
| `gate-unavailable:foyer` | `gm.IsFoyer` |
| `gate-unavailable:no-primary-player` | `gm.PrimaryPlayer == null` |
| `gate-unavailable:settlement-pending` | `settlementPending` |
| `gate-unavailable:settlement-finalized` | `settlementFinalized` |
| `gate-unavailable:host-resume-pending` | `HostResumeRosterPending` |

- **互斥与优先级**：早退族（`gate-unavailable:*`）> `readings-missing:*` > `blocked-players` / `platform-dist` > `roster-incomplete`；一次只打**一个** `reason`。
- **禁止**：任何自由文本、任何拼接玩家名、任何未列在此表的取值（门里用 switch/枚举校验，未知 ⇒ 门红）。
- `verdict=allow` 时**必须**同时打 `roster=<blocking 数>` 且不出现 `blocked=[`。

## 3.2 与 Lead 边界①的关系
- 只加输出：不改 `ExitGateSatisfied`/`EvaluateExitGate` 的返回值、不改调用顺序、不改 `fail-closed` 语义；日志计算距离等只读量，不产生副作用。
## 4. 验收（离线门 + 窗口）
- 离线：新增 `tests/test_exit_gate_veto_receipt.ps1`，用合成样本断言 —— `allow` 样本不出现 `blocked:`；`veto` 样本必须带 `reason=` 与 `blocked=[slot:dist]`；`roster=0` 必须 `reason=no-blocking-player`；缺字段 ⇒ 抛 `EXIT-GATE-RECEIPT-MISSING`（负控）。带 `checked=/negativeControls=/triStateCases=` 风格计数器与分母。
- 窗口（GO 后）：单层 1→2 + 多层 2→3→4 各一次；收据必须含每个 veto 的 `reason`；若 2→3 仍失败，票面写 `BLOCKED(route:elevator-veto:<reason>)` 并附该行原文。

## 5. 与 #92 的边界
- #92 只等「电梯能到 5 层」这个前置；本票**不**改 Dragon 观察器、不改 `n5=`/`verdict=` 口径。
- 若本票确认为**产品缺陷**（多层下行不工作）⇒ #92 窗口继续 `BLOCKED(route:elevator-unavailable)`，直到本票修复合入。

## 6. 证据与身份
- 窗口两行见 §1；`decompiled/ElevatorDepartureController.cs` 引用行号：`:280-285`（`TransitionToDoorClose` → `:284` 订阅 `TransitionToDepart`）、`:494-513`（`DoDeparture` 入口即置 `Complete`）、`:416-444`（平台触发入口要求 `m_isArrived == Tribool.Ready`）。
- 反编译树只作**源码级核对**，不入 Git（仓库边界）。

