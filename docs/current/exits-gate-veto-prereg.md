# 离场门 veto 诊断（产品票草案 PREREG）

- 票号：**#TBD（待 Lead 分配）**；来源：#92 GO-92b 窗口失败（`2→3` 电梯未推进）
- 基线：`main` = `bab7b737`；代码戳 `e0b31a7e… @ 7822f6d4`；`src` 树 `1eb93a6d`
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
| H2 「夹具 fallback 打到另一个实例」 | **待排除** | 多层电梯共存时同样签名；需在 fallback 打印目标实例名 + `GetInstanceID()` |

## 3. 交付内容（产品侧，最小面）
1. **veto 原因日志**：`EvaluateExitGate` 返回 false 时打一行 `Exit gate blocked: reason=<...> roster=<n> platform=<x,y> blocked=[slot:dist,...]`；成功路径保持现有 `Exit gate open: ...`。
2. **每次 `DoDeparture` 决策留痕**：前缀入口打 `Exit gate eval: instance=<name>#<id> arrived=<state> verdict=<allow|veto:<reason>>`（仅在 session 内、每次调用一行，禁止刷屏）。
3. **不改门语义**：仍 fail-closed；只在日志里说明为什么 closed。

## 4. 验收（离线门 + 窗口）
- 离线：新增 `tests/test_exit_gate_veto_receipt.ps1`，用合成样本断言 —— `allow` 样本不出现 `blocked:`；`veto` 样本必须带 `reason=` 与 `blocked=[slot:dist]`；`roster=0` 必须 `reason=no-blocking-player`；缺字段 ⇒ 抛 `EXIT-GATE-RECEIPT-MISSING`（负控）。带 `checked=/negativeControls=/triStateCases=` 风格计数器与分母。
- 窗口（GO 后）：单层 1→2 + 多层 2→3→4 各一次；收据必须含每个 veto 的 `reason`；若 2→3 仍失败，票面写 `BLOCKED(route:elevator-veto:<reason>)` 并附该行原文。

## 5. 与 #92 的边界
- #92 只等「电梯能到 5 层」这个前置；本票**不**改 Dragon 观察器、不改 `n5=`/`verdict=` 口径。
- 若本票确认为**产品缺陷**（多层下行不工作）⇒ #92 窗口继续 `BLOCKED(route:elevator-unavailable)`，直到本票修复合入。

## 6. 证据与身份
- 窗口两行见 §1；`decompiled/ElevatorDepartureController.cs` 引用行号：`:280-285`（`TransitionToDoorClose` → `:284` 订阅 `TransitionToDepart`）、`:494-513`（`DoDeparture` 入口即置 `Complete`）、`:416-444`（平台触发入口要求 `m_isArrived == Tribool.Ready`）。
- 反编译树只作**源码级核对**，不入 Git（仓库边界）。

