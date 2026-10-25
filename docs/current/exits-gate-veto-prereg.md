# 离场门 veto 原因输出（产品票 #324 PREREG）

- 票号：**#324「离场门 veto 无原因输出（可观测性缺陷）」**（labels `[bug, product]`，owner `hephaestus-324-a1`）；来源：**#92 GO-92b** 窗口（2→3 层电梯未推进，收窗码 `INVALID(fixture:elevator-unavailable)`）
- lane：worktree `.claude/worktrees/324-a1` / 分支 `wt/324-a1` / base = `git merge-base main HEAD` = `22e98399`（R17 后最新 main；epoch 号以 sisyphus 台账为准，不在本文件写死）
- 基线源码：`src/EtgMultiplayerExits.cs` = 277 行 / 14,514 B / sha256 `3d881c215d7a881c29f8a380dea3722090e473126b3a3f5686ccec08a1f89a10`（与 main 同名 blob 逐字节相同）
- **allowed paths**：① `src/EtgMultiplayerExits.cs`（**只加输出**）② 本 PREREG ③ `tests/test_exit_gate_veto_receipt.ps1`（新增）
- **禁止**：`tests/RealPlayBossPresentationFixture.cs`（#86/#92 共享写域；本票**不改也无需改**，`instance=` 与夹具 `target=` 同格式可直接对照）、`tests/GenerationProbe.cs`、`run_generation_probe.ps1`、bulletking 夹具、他人夹具、`check-fixture-conformance.ps1`、`tools/**`、`docs/current/baseline-red-gates.md`（#86 写域，由 #86 lane 登记本门）

## 0. 硬边界（Lead 裁定 + sisyphus 回执）

1. **只加输出，不改门语义**：不动 `ExitGateSatisfied` / `EvaluateExitGate` 的返回值、条件顺序与 fail-closed 语义；不新增/删除任何 `return true|false` 判定。
2. **`reason` 闭集无自由文本**：只允许 §3.4 表内 15 个取值；表外一律归一化为 `unobserved(reason:unknown)`，**禁止**映射到最近似已知值；枚举唯一来源数组 + `ExpectedReasonCount=15` + 门内漂移断言。
3. **禁止用默认值冒充读数**：读不到就打 `unobserved(input-missing:<field>)`，不许落 `0` / `false` / `-1` / 空串 / `NaN`。
4. **验收必须含真实窗口**：1→2 与 2→3→4 各一次，且必须能在 2→3 那次读到 `verdict=`；缺它不许关票（窗口由 prometheus 在 sisyphus 的 GO 下跑，本 lane 不开窗）。
5. **只与 sisyphus 通信**；不碰 Gitea、不启 EtG、不改主树。

### 0.1 判定零改动的机械核验（提交前/交付时各跑一次）

```bash
git diff -- src/EtgMultiplayerExits.cs | grep -E '^-.*return (false|true)'   # 必须为空
git diff --stat -- src                                                      # 只允许 EtgMultiplayerExits.cs
```

另外交付时给 `src/EtgMultiplayerExits.cs` 的 **base blob 相等性**：`git rev-parse <base>:src/EtgMultiplayerExits.cs` 与 `git rev-parse main:src/EtgMultiplayerExits.cs` 相等（本票 base 上实测内容 sha256 = `3d881c21…`）。交付报文必须贴 `git diff -- src/EtgMultiplayerExits.cs | grep -E '^-.*return (false|true)'` 的**实测输出**（应为空；grep 退出码 1 = 无匹配），不得只写承诺。

### 0.2 minos 五条送签口径的落实（逐条）

| # | 口径 | 本票落实 |
| --- | --- | --- |
| 1 | allow 也必须打，不能只打 veto | `Exit gate eval:` 每次决策都打（allow 也打，`verdict=allow`）；`Exit gate blocked:` 只在 veto 时出。二者不是二选一，见 §3.1/3.2/3.3。 |
| 2 | `reason` 闭集 + 计数断言 + DRIFT；未知值不得取最近似 | `ExitGateReceipt.Reasons` 唯一来源；`ExpectedReasonCount = 15` 是**独立字面常量**（不从数组长度推）；门内 `STATIC_REASONS_COUNT`/`REASONS-SET`/`COUNTERS-*` + `EXIT-GATE-RECEIPT-DRIFT` throw；未知值统一 `unobserved(reason:unknown)`（含 `reason:unknown`，绝不映射到已知值）。 |
| 3 | 必须带被评估对象身份 | `instance=<name>#<id>`（`elevator.name + "#" + GetInstanceID()`），与 #92 夹具 `target=` 同格式。 |
| 4 | 离线门把 1–3 钉成机器判据（正控+负控+echo+计数 DRIFT） | `tests/test_exit_gate_veto_receipt.ps1`：20 个用例（allow + 15 reason + cause-unknown + arrived-missing + mismatch×2）+ 8 负控 + 合成输入逐行 echo + `checked/negativeControls/reasons/triStateCases` 分母与 DRIFT；每条静态/动态断言都有对应 token（§4.4/§4.5）。 |
| 5 | 报文写明「只加日志」还是「改判据」 | **只加日志**。判定表达式一行未动：`git diff -- src/EtgMultiplayerExits.cs | grep -E '^-.*return (false|true)'` 实测为空（见 §7）；`ExitGateSatisfied`/`EvaluateExitGate` 的 return 计数由静态 token 钉死。 |

## 1. 现象（原文照抄，不重推）

```
A2013 phase=after-depart arrived=false rawState=[Tribool] 2 clip=bullet_elevator_open completedHooks=1 departPath=platform-trigger floorBefore=1 floorAfter=2
A4909 phase=after-depart arrived=false rawState=[Tribool] 1 clip=bullet_elevator_open completedHooks=0 departPath=native-DoDeparture-fallback floorBefore=2 floorAfter=2
```

- 1→2 成功；2→3 未推进。失败行 `INVALID(fixture:elevator-unavailable) detail=counter-not-advanced before=2 after=2 departPath=native-DoDeparture-fallback`。
- 机制（已核）：`decompiled/ElevatorDepartureController.cs` 的 `DoDeparture()` `:494-513` 先无条件 `m_isArrived = Tribool.Complete`（`:497`）再 `TransitionToDoorClose`（`:512`），而 `TransitionToDoorClose` 到 `:284` 才订阅 `AnimationCompleted → TransitionToDepart`。窗口读到「仍是 Ready(1) + `completedHooks=0`」⇒ 方法体没执行 ⇒ 产品侧唯一拦截点是 `ExitDeparturePrefix`（`src/EtgMultiplayerExits.cs:65-71`）。**本票不解决「为什么 veto」，只让 veto 说出原因。**

## 2. 根因定位（分支级；不越过无读数能证的范围）

### 2.1 `EvaluateExitGate` 返回 false 的分支清单（行号 = 本 lane base 实测）

| 组 | 位置 | 条件原文（或等价的各条件） | 闭集 reason |
| --- | --- | --- | --- |
| 早退 A | `:96` | `elevator == null` | `gate-unavailable:elevator-missing` |
| 早退 A | `:96` | `gm == null` | `gate-unavailable:game-missing` |
| 早退 A | `:96` | `gm.IsLoadingLevel` | `gate-unavailable:loading` |
| 早退 A | `:96` | `gm.IsFoyer` | `gate-unavailable:foyer` |
| 早退 A | `:96` | `gm.PrimaryPlayer == null` | `gate-unavailable:no-primary-player` |
| 早退 A | `:97` | `settlementPending` | `gate-unavailable:settlement-pending` |
| 早退 A | `:97` | `settlementFinalized` | `gate-unavailable:settlement-finalized` |
| 早退 A | `:97` | `HostResumeRosterPending` | `gate-unavailable:host-resume-pending` |
| 纯判定 B | `:79` | `observed == null` 或 `blocking == null` 或两者长度不等 | `readings-missing:roster` |
| 纯判定 B | `:80` | `!IsFinite(platform.x)` 或 `!IsFinite(platform.y)`（platform 半） | `readings-missing:platform` |
| 纯判定 B | `:80` | `!IsFinite(radius)` 或 `radius <= 0f`（radius 半） | `readings-missing:radius` |
| 纯判定 B | `:87` | `!IsFinite(observed[i].x)` 或 `!IsFinite(observed[i].y)`（blocking slot） | `readings-missing:position` |
| 纯判定 B | `:88` | `(observed[i] - platform).sqrMagnitude > radiusSquared` | `blocked-players` / `platform-dist` |
| 纯判定 B | `:90` | `return anyBlocking;`（`anyBlocking == false`） | `roster-incomplete` |

- 另有两条**不是门判定**的闸：`:68` `!sessionStarted ⇒ true`（放行，不记）；`:69` `IsClient ⇒ false`（角色分流，不记 `reason`；按 sisyphus 回执可另打一条独立 `Exit gate skip: role=client`，**不是** `verdict=veto:`）。`TickExitGate` 的 `:181` `!ElevatorReady ⇒ continue` 不调门，也不产生决策。
- 位置读数缺失的上游守卫（只用于 `missing=[slot:cause]`，见 §3.5）：`ExitObserveSlot`（`src/EtgMultiplayerExits.cs:114-120`）在 `TryCoopPosition` 失败时写 `+infinity`；`TryCoopPosition`（`src/EtgMultiplayerLifecycle.cs:337-356`）的失败点：`:340` 未连接、`:344` 本地 `specRigidbody == null`、`:349` `!remote.hasPos`、`:350` `remote.floor != (IsClient ? myFloor : hostFloorCounter)`、`:351` 1.5s 过期。

### 2.2 2→3 那次实际走的分支：只能收敛到 `:87` 或 `:88`

- **可排除早退 A**：elevator 被夹具持有并读出 `rawState`；`GameManager` / `PrimaryPlayer` 在用（夹具刚 `WarpToPoint` 同一玩家）；非 loading/foyer（场景内正常行走、无换层加载）；无结算/续档标志（本窗为正常游戏，未触发结算或 checkpoint 续档）。
- **可排除 `:79`**：`observed`/`blocking` 在同一方法内等长新建，无法不同长。
- **可排除 `:90`（roster-incomplete）**：主机自己是 blocking slot（`PrimaryPlayer` 非空、`localDowned` 未置位）⇒ `anyBlocking == true`。
- **剩余分支 = `:87`（位置读数缺失）或 `:88`（距离越界），且只可能落在客机 slot**（失败前夹具刚把主机 `WarpToPoint(platform + offset)`，偏移≈0.5 < 2.5）。
- **现有窗口读数无法在 `:87` / `:88` 之间唯一判定** —— 这正是本票要补的可观测性缺口；禁止把「剩余假设」写成「已证根因」。

### 2.3 第二缺陷候选（**本批不修，另记**）

- 若 2→3 当时客机其实站在平台上（夹具两端都会把本地玩家 `WarpToPoint` 到同一 platform + 各自 offset），则 `:87` 的根因是 `TryCoopPosition` 的 `remote.floor != hostFloorCounter`（`EtgMultiplayerLifecycle.cs:350`）或 1.5s 新鲜度（`:351`）造成的**假 veto**。
- 没有窗内输入（roster/platform/各 slot 位置/floor 字段），**不能断言**「按当时输入本应 allow」；本票只记录候选，等下一窗的 `dist=` + `missing=[slot:cause]` 唯一判定。若下一窗证实假 veto，另开票修 `TryCoopPosition` / 门语义，**不在本批**。

### 2.4 已排除的旧假设（不再查）

- **H3「产品只匹配 Castle 变体」= 排除**：补丁按类型挂（`src/EtgMultiplayerExits.cs:32-47`）、扫描 `Resources.FindObjectsOfTypeAll<ElevatorDepartureController>()`（`:152-159`）、全仓 `Elevator_Departure` 仅 1 处注释。
- **H2「夹具 fallback 打到另一个实例」**：夹具 `target=`（`tests/RealPlayBossPresentationFixture.cs:769-771`）与本票 `instance=` 同格式；两者相同**只排除 H2**，不证明 H1（#92 §9.20 口径照旧）。

## 3. 交付：两条日志 + 闭集常量（只加输出）

### 3.1 每次决策一条（`Exit gate eval`）

```
Exit gate eval: instance=<name>#<id> arrived=<true|false|unobserved(input-missing:m_isArrived)> verdict=<allow|veto:<reason>> roster=<n|unobserved(input-missing:roster)> connected=<n|unobserved(input-missing:roster)> platform=(<x>,<y>)|unobserved(input-missing:platform) dist=[<slot>:<F2>|unobserved(input-missing:position),…]|unobserved(input-missing:positions) source=<prefix|tick> [missing=[<slot>:<cause>,…]] [mismatch=<receipt-allow|receipt-veto>]
```

| 字段 | 取值来源 | 缺失形态（禁止默认值） |
| --- | --- | --- |
| `instance` | `elevator.name + "#" + elevator.GetInstanceID()`（与 #92 夹具 `target=` 同格式） | `unobserved(input-missing:instance)` |
| `arrived` | 反射 `m_isArrived`：`Tribool` 值 1 ⇒ `true`，其他可读值 ⇒ `false` | `unobserved(input-missing:m_isArrived)` |
| `verdict` | **照实际门结果**：门 allow ⇒ `allow`；门 veto ⇒ `veto:<reason>`（reason 来自收据分类器；分类器给不出 ⇒ `veto:unobserved(reason:unknown)`） | 不得缺省 |
| `roster` | blocking slot 数（connected 且非倒地） | `unobserved(input-missing:roster)` |
| `connected` | connected slot 数（含不 blocking 的） | `unobserved(input-missing:roster)` |
| `platform` | `spawnTransform.position`；`spawnTransform == null` 时回落 `transform.position`（照实打，不标 missing） | `unobserved(input-missing:platform)` |
| `dist` | **仅 blocking slot** 的逐 slot 距离（`F2`，invariant） | 单 slot 不可读 ⇒ 该 entry 为 `slot:unobserved(input-missing:position)`；整列不可建（roster/platform/radius 不可用或早退）⇒ 整列 `unobserved(input-missing:positions)` |
| `source` | `prefix`（`ExitDeparturePrefix`）/ `tick`（`TickExitGate` 调用处） | 不得缺省 |
| `missing` | 仅当存在单 slot 位置不可读时出现，逐项 `slot:cause`；cause 见 §3.5 | cause 取不到 ⇒ `slot:unobserved(input-missing:cause)` |
| `mismatch` | 收据分类器与真实门结果不一致时出现（见 §3.7） | 一致时不出现 |

- **`dist` 的两种缺项形态不互斥、必须能同时出现**（sisyphus 第③条）：`dist=[…]` 里某个 slot 的 `unobserved(input-missing:position)` 是**该列里的单项**；`missing=[slot:cause]` 是同一批不可读 slot 的**原因明细**。二者同时出现是设计，不是矛盾；整列 `unobserved(input-missing:positions)` 只在整列建不起来时出现（此时不会有 `missing=`，因为原因不可归类）。

### 3.2 被拦时一条汇总（`Exit gate blocked`）

```
Exit gate blocked: reason=<reason> roster=<n|unobserved(input-missing:roster)> platform=(<x>,<y>)|unobserved(input-missing:platform) blocked=[<slot>:<dist>,…]|unobserved(input-missing:distances) connected=<n> [missing=[<slot>:<cause>,…]] [hostDist=<F2>|unobserved(input-missing:host-position)] source=<prefix|tick>
```

- 仅 `verdict=veto:<reason>` 时输出；`verdict=allow` **不输出本行**，且 **不得出现 `blocked=[`**。
- `blocked` 只列**位置可读且越界**的 blocking slot（`slot:F2`）；位置不可读的 slot 不进 `blocked`，进 `missing=`。整列不可建 ⇒ `blocked=unobserved(input-missing:distances)`。
- `hostDist` 只在 `platform-dist` 分类时必要（也是分类依据），其余 reason 可省略。

### 3.3 发射策略（不刷屏、不伪造决定）

- `source=prefix`：**每次调用都打**（原生 trigger 与夹具 `DoDeparture()` fallback 都走这里）；这是 2→3 失败那次必须能读到的行。
- `source=tick`：`TickExitGate` 每 2s 扫描一次；仅当该实例的 `verdictToken` 相对上次**发生变化**时打（allow 也打），避免 2s 刷屏。`ClearExitState` 清空去重表。
- `verdict=allow`：只打 eval 行；随后原有 `Exit gate open: …` 保留不变。
- 客机角色分流（`:69`）：按 sisyphus 回执，打独立行 `Exit gate skip: role=client instance=<name>#<id>`（每实例一次，去重；**不是** reason、**不是** verdict，不参与闭集与门断言）。
- 所有日志经 `LogBoth`（BepInEx 控制台 + `etgm_logs/etgm_pid<PID>.log`），与既有诊断同一出口。

### 3.4 `reason` 闭集（15 项；唯一来源 `ExitGateReceipt.Reasons`，`ExpectedReasonCount = 15`）

**主集 7**

| `reason` | 触发条件（代码位置） | 附字段 |
| --- | --- | --- |
| `blocked-players` | `:88` 存在越界 blocking slot，且 host 位置可读、`hostDist <= ExitHintDistance(12f)`（正常等掉队） | `blocked=[slot:dist…]` |
| `platform-dist` | `:88` 存在越界 blocking slot，且 host 位置可读、`hostDist > ExitHintDistance(12f)`（整队没走到平台；与 `blocked-players` **互斥**，hostDist>12 优先） | `blocked` + `hostDist` |
| `roster-incomplete` | `:90` `anyBlocking == false`（无任何 connected 且非倒地的 slot ⇒ 无人可离场） | `roster=0` + `connected` |
| `readings-missing:roster` | `:79` 数组 null 或长度不一致 | `roster=unobserved(input-missing:roster)` |
| `readings-missing:platform` | `:80` platform 非有限；或 `:98-100` `spawnTransform == null` 且 `transform` 也取不到 | `platform=unobserved(input-missing:platform)` |
| `readings-missing:radius` | `:80` radius 非有限或 `<= 0f`（配置异常；常量 2.5 下不可触发，闭集保留） | 由 blocked 行携带 |
| `readings-missing:position` | `:87` 某 blocking slot 位置非有限 | `missing=[slot:cause]` |

**子集 8（`EvaluateExitGate` 早退，一对一映射 §2.1 A）**

`gate-unavailable:elevator-missing` / `gate-unavailable:game-missing` / `gate-unavailable:loading` / `gate-unavailable:foyer` / `gate-unavailable:no-primary-player` / `gate-unavailable:settlement-pending` / `gate-unavailable:settlement-finalized` / `gate-unavailable:host-resume-pending`

**互斥与优先级**：`gate-unavailable:*` > `readings-missing:*` > `:87 readings-missing:position` > `blocked-players` / `platform-dist` > `roster-incomplete`；一次只输出一个 reason。分类器按**门自身首个失败点（slot 升序）**归因：若 slot 1 越界、slot 2 位置缺失，实际门在 slot 1 返回 false ⇒ reason=`blocked-players`，slot 2 只进 `missing=` 诊断。

### 3.5 位置 cause 闭集（字段，不是 reason）

`no-player`（本地 player 取不到）/ `no-rigidbody`（本地 `specRigidbody == null`）/ `no-entry`（`remotePlayers` 无该 slot）/ `no-pos`（`!remote.hasPos`）/ `floor-mismatch`（`remote.floor != hostFloorCounter`）/ `stale`（`Time.unscaledTime - remote.lastPacketTime > 1.5f`）。表外 ⇒ `unobserved(input-missing:cause)`；门里对 cause 数组做同表校验。cause 只镜像 `TryCoopPosition`（`src/EtgMultiplayerLifecycle.cs:337-356`），**不改其行为**；门内用静态守卫断言该函数两处守卫原文仍在（§4.4），防止产品后续改动让 cause 静默错位。

### 3.6 无默认值（逐项）

| 读数 | 禁止的伪造值 | 正确形态 |
| --- | --- | --- |
| roster/connected | `0` / `-1` | `unobserved(input-missing:roster)` |
| platform | `(0,0)` / `NaN` | `unobserved(input-missing:platform)` |
| dist 单项 | `0.00` | `slot:unobserved(input-missing:position)` |
| dist 整列 | `[]` | `unobserved(input-missing:positions)` |
| arrived | 读不到时的 `false` | `unobserved(input-missing:m_isArrived)` |
| instance | 空串 | `unobserved(input-missing:instance)` |
| blocked（整列不可建） | `[]` | `unobserved(input-missing:distances)` |
| cause | 空串/最近似 | `unobserved(input-missing:cause)` |

### 3.7 不变量：日志不得改变门结果；`mismatch=` 只是标记

- 门判定仍是 `EvaluateExitGate` 的返回值，原样返回；日志路径整体包在 try/catch（异常只 `Log.LogWarning`，**绝不把异常抛回 Harmony 前缀**，也不改变 allow/veto）。
- 收据分类器（纯函数，Unity 无关）复算一次 `ExitGateSatisfied` 语义，仅用于**解释**；与真实门结果不一致时打 `mismatch=receipt-allow`（门 veto 但收据认为 allow）或 `mismatch=receipt-veto`（门 allow 但收据认为 veto），**verdict 永远写真实门结果**。
- **`mismatch=` 不是判据**：不得据此改门、改失败码、改票面结论；它只用于下一窗抓第二缺陷（§2.3）。

## 4. 离线门 `tests/test_exit_gate_veto_receipt.ps1`

### 4.1 结构

- 用 `// <EXIT-GATE-RECEIPT-BEGIN>` … `// <EXIT-GATE-RECEIPT-END>` 从 `src/EtgMultiplayerExits.cs` **原样抽取**纯分类/格式化类（Unity 无关），与本脚本生成的 harness 一起用 `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe -langversion:5 -codepage:65001` 编译执行（不启游戏、不引用 Unity）。
- harness 逐例构造合成 `ExitGateReceipt.Input`，打印 `EXIT-GATE-RECEIPT-CASE <name> <line>`（**合成输入 echo 到日志**），随后由 PowerShell 用同一套字段解析器断言行格式。
- 输出目录 `build/exit-gate-receipt-<stamp>`（`ExitGateReceipt.cs`、`Harness.cs`、`compile.log`、`output.txt`、`assertions.json`）；跑完只留 `assertions.json` 与输出文本，源码副本按存储清理规则删除。

### 4.2 正控（每例必须绿）

- `allow`：`verdict=allow`、含 `roster=`/`connected=`/`platform=`/`dist=[`/`source=`，**不得**出现 `blocked=[`，且**无** `Exit gate blocked` 行。
- 15 个 veto reason 各一例（主集 7 + 子集 8）：`verdict=veto:<reason>`、`Exit gate blocked: reason=<reason>` 行存在、`reason` ∈ 闭集、`roster=`/`platform=`/`blocked=`/`connected=`/`source=` 齐全。
- 字段边界用例：`readings-missing:roster`（`roster=unobserved(input-missing:roster)`，不得出现 `roster=-1`）、`readings-missing:platform`（`platform=unobserved(input-missing:platform)`）、`readings-missing:position`（`dist` 单项 missing + `missing=[slot:floor-mismatch]` **同时**出现）、`platform-dist`（`hostDist=` 存在且 >12）。
- `mismatch` 标记两向各一例：门 veto/收据 allow ⇒ `verdict=veto:unobserved(reason:unknown) mismatch=receipt-allow`；门 allow/收据 veto ⇒ `verdict=allow mismatch=receipt-veto`（且**无** blocked 行）。
- 哨兵反查：任何一例不得出现 `=NaN`、`=-1`、`=,`（含正控行与 blocked 行）。

### 4.3 负控（必须红）

1. 缺字段：从合法 eval 行删 `roster=`（或 `platform=`、`dist=`、`source=` 任一）⇒ 解析器抛 `EXIT-GATE-RECEIPT-MISSING`。
2. `reason` 出闭集：把 `reason=blocked-players` 改为 `reason=blocked-player`（少 s）/ `reason=halted` / 空 ⇒ 抛 `EXIT-GATE-REASON-UNKNOWN`。
3. `NormalizeReason`：`null`、`""`、`"blocked-player"` 三例 ⇒ `unobserved(reason:unknown)`，且**不等于**任何已知 reason。
4. cause 出闭集：`missing=[1:stale-ish]` ⇒ `unobserved(input-missing:cause)`，不回退到最近似 cause。
5. 默认值反例：把 `roster=unobserved(input-missing:roster)` 改成 `roster=-1` ⇒ 门红（哨兵反查）。
6. 判定漂移：静态区段里 `ExitGateSatisfied` 的 `return false;` 数量 ≠ 4 或 `return anyBlocking;` ≠ 1（用临时副本变异，不改产品源码）⇒ 门红。

### 4.4 静态守卫（防漂）

| token | 断言内容 | source |
| --- | --- | --- |
| `STATIC_PREFIX_WIRING` | 前缀方法内含 `LogExitGateDecision(__instance, allowed, "prefix")` 且先 `bool allowed = plugin.EvaluateExitGate(__instance);` | `src/EtgMultiplayerExits.cs` 前缀方法区 |
| `STATIC_TICK_WIRING` | `TickExitGate` 内含 `LogExitGateDecision(elevator, gateOpen, "tick")` | `src/EtgMultiplayerExits.cs` `TickExitGate` |
| `STATIC_SATISFIED_RETURNS` | `ExitGateSatisfied` 方法体内 `return false;` == 4、`return anyBlocking;` == 1 | `src/EtgMultiplayerExits.cs:77-91` |
| `STATIC_EVALUATE_RETURNS` | `EvaluateExitGate` 方法体内 `return false;` == 1（早退 if） | `src/EtgMultiplayerExits.cs:93-110` |
| `STATIC_PREFIX_CLIENT_BRANCH` | `if (plugin.IsClient) return false;` 原样存在 | `src/EtgMultiplayerExits.cs:69` |
| `STATIC_TRYCOOP_FLOOR_GUARD` | `remote.floor != (IsClient ? myFloor : hostFloorCounter)` 原样存在 | `src/EtgMultiplayerLifecycle.cs:350` |
| `STATIC_TRYCOOP_FRESH_GUARD` | `Time.unscaledTime - remote.lastPacketTime > 1.5f` 原样存在 | `src/EtgMultiplayerLifecycle.cs:351` |
| `STATIC_HINT_DISTANCE` | `ExitHintDistance = 12f` 原样存在 | `src/EtgMultiplayerExits.cs:20` |
| `STATIC_PLATFORM_THRESHOLD` | 收据常量 `PlatformDistanceThreshold = 12f` 与 `ExitHintDistance` 同值 | 收据类 + `src/EtgMultiplayerExits.cs:20` |
| `STATIC_RECEIPT_MARKERS_ORDER` / `_BEGIN` / `_END` | BEGIN/END 标记各 1 次且顺序正确 | `src/EtgMultiplayerExits.cs` |
| `STATIC_RECEIPT_CLASS` | 区段内含 `class ExitGateReceipt` | 收据区段 |
| `STATIC_RECEIPT_UNITY_FREE_ENGINE` / `_DUNGEONATOR` / `_HARMONY` / `_VECTOR2` / `_MAXPEERS` | 收据区段**代码行**（忽略注释）不含 Unity/Dungeonator/Harmony 类型与 `MaxPeers` | 收据区段 |
| `STATIC_PREFIX_EVAL_CALL` | 前缀方法先 `bool allowed = plugin.EvaluateExitGate(__instance);` | `ExitDeparturePrefix` |
| `STATIC_CLIENT_SKIP_RECEIPT` | 前缀方法含 `plugin.LogExitGateClientSkip(__instance);`（角色跳过独立行，不是 reason） | `ExitDeparturePrefix` |
| `STATIC_FRESHNESS_MIRROR` | `ExitGatePositionFreshness = 1.5f` 与 `TryCoopPosition` 的 1.5s 守卫同值 | `src/EtgMultiplayerExits.cs` |
| `STATIC_EVALUATE_DELEGATES` | `EvaluateExitGate` 体内恰好 1 次 `return ExitGateSatisfied(`（判定仍由纯函数给出） | `EvaluateExitGate` body |
| `STATIC_NO_VERDICT_RETURN_DELETIONS` | `git diff $(git merge-base main HEAD) -- src/EtgMultiplayerExits.cs` 中被删行匹配 `^-.*return (false\|true)` == 0 | git |
| `REASONS-COUNT` | `ExitGateReceipt.Reasons.Length == ExpectedReasonCount == 15`（动态，harness + PS 双读数） | 收据类 + `EXIT-GATE-RECEIPT-CHECKS` |
| `REASONS-SET` | 15 个闭集名逐一存在且唯一（不多不少） | 收据类 vs §3.4 |
| `CAUSES-COUNT` / `CAUSES-SET` | 6 个 cause 名逐一存在且唯一 | 收据类 vs §3.5 |

### 4.5 计数器与输出（分母独立）

- 门输出：`EXIT-GATE-RECEIPT-CHECKS checked=<n> negativeControls=<m>/<M> reasons=15/15 triStateCases=<k> failed=[] nativeUnityExecution=False`；任何分母不符 ⇒ `...-DRIFT` 抛错。
- **本批实测（工作树内 `pwsh -NoProfile -File tests/test_exit_gate_veto_receipt.ps1`）**：`checked=255 negativeControls=8/8 reasons=15/15 triStateCases=4/4 failed=[] nativeUnityExecution=False`，exit 0；输出目录 `build/exit-gate-receipt-<stamp>/`（`assertions.json` 255 条断言，全部 `pass=true`）。
- `assertions=[{token,kind,expect,source}]` 写入 `build/exit-gate-receipt-<stamp>/assertions.json`，并在 stdout 打一行 `EXIT-GATE-RECEIPT-ASSERTIONS <json>`；token 与 §4.2/4.3/4.4 一一映射。
- 失败即非零退出；固定失败码 `EXIT-GATE-RECEIPT-MISSING` / `EXIT-GATE-REASON-UNKNOWN` / `EXIT-GATE-RECEIPT-DRIFT` / `EXIT-GATE-RECEIPT-FAILED`。

## 5. 窗口验收（prometheus 在 sisyphus GO 下执行；本 lane 不开窗）

- 两个窗：①单层 1→2 一次；②多层 2→3→4（或 2→3→4→5）一次。
- 必读：**2→3 那次必须出现 `Exit gate eval: ... source=prefix ... verdict=veto:<reason>`**（若门仍拦）或 `verdict=allow` + 层数推进（若未拦）。缺 `verdict=` ⇒ 窗不合格，不许关票。
- 判读规则：
  - 仍 fail-closed 且 reason ∈ 闭集 ⇒ 票面记 `BLOCKED(route:elevator-veto:<reason>)`，附该行原文与 `instance=`；`blocked-players`/`platform-dist` 属「等人/没到位」，需与夹具行为对照；`readings-missing:position` + `missing=[slot:cause]` 才能指向 §2.3 第二缺陷候选。
  - `verdict=allow` 但层数未推进 ⇒ 不再是门的问题（`DelayedLoadNextLevel` 记账/路由），按原 #92 口径另判。
  - 出现 `mismatch=` ⇒ 原样上报，**不得**当作门语义变化或通过。
- 原生窗不得由本 lane 启动；窗内 grep `Exit gate ` 即可（日志经 `etgm_logs/etgm_pid<PID>.log`）。

## 6. 边界

- #92：只等「电梯能到 5 层」；本票不改 Dragon 观察器、不改 `n5=`/`verdict=` 口径；若本票确认产品缺陷，合入前 #92 窗口继续 `BLOCKED(route:elevator-unavailable)`。
- #86：`docs/current/baseline-red-gates.md` 是该 lane 写域，本门由 #86 lane 登记（`gate-new`）；本 lane 不写。
- 本票不碰 `tests/RealPlayBossPresentationFixture.cs`；窗口读 `instance=` 与夹具既有 `target=` 对照即可。

## 7. 交付身份与「只加日志」声明（最终报告填）

- **改动性质 = 只加日志 / 只加常量**（不是改判据）：`git diff -- src/EtgMultiplayerExits.cs | grep -E '^-.*return (false|true)'` **实测无输出**（grep 退出码 1 = 无匹配）；`ExitGateSatisfied` 的 `return false;` 计数 = 4、`return anyBlocking;` = 1，`EvaluateExitGate` 的 `return false;` = 1、`return ExitGateSatisfied(` = 1，全部由静态 token 钉死。
- **base blob 相等性**：`git rev-parse 22e98399:src/EtgMultiplayerExits.cs` == `git rev-parse main:src/EtgMultiplayerExits.cs`（base 内容 sha256 `3d881c21…`）；本 lane 的 diff 只含两处接线（前缀/扫描）+ 新增采集与收据类，不含对 main 其它实现的改写。
- **plan 三字段**：v1 = `98b291e5…`（sha256）/ 232 行 / 24,375 B（内容同 rebase 前后，blob 不变）；v2 = 终版，最终三字段由交付报文给出（自指文件无法在自身内冻结最终哈希）。
- **canonical patch 三字段**：`git diff --binary $(git merge-base main HEAD)..HEAD -- src tests | sha256sum` / 管道 `wc -c` / `git diff --name-only … | wc -l`；由交付报文给出。
- **assertions**：`build/exit-gate-receipt-<stamp>/assertions.json`（`[{token,kind,expect,source}]`），token 见 §4.2–§4.5；本轮实测 255 条断言全 `pass=true`。
- **原生窗口**：`#92` 窗排在本票之后，且 R17 要求分表 `product=pre-#324 (src=3d881c21…)` / `post-#324 (src=<新哈希>)`，不拼同比；窗内直接读 `verdict=`/`reason=`，不再靠六项联合推断。
- 清理：`build/exit-gate-receipt-*` 只留最后一次 `assertions.json`/输出文本；其余删除并记录清理前后占用。
