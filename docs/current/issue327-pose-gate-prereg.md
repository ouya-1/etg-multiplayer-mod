# #327 客机姿态门死锁：票面必答、修法与观测（PREREG）

> 基线：`main` = `6755a66743eb9ed1054688ad85f71c364b108423`（本 lane `wt/327-a1`）。
> 本文件只做①票面必答与②修法登记；③观测在第二个提交；不改 wire。
> **本批（#327 第一批）只落 D1/D2 + 观测；§5.3 的读点迁移与独立字段明确定为第二批，等窗口读数后再做，本批不碰。**

## 1. 判据与现象

- 客机 `poseTx=154` 冻结、主机 `poseTx=2755` 继续、客机 `[s0] rx=965` 继续收。
- 客机 `TryGetLocalPlayerPosition` 返回 false ⇒ `TickSend` 降级发 `MsgHeartbeat`（`Mod.cs:6640`），主机收不到位置 ⇒ `no-pos` ⇒ 下行门死锁。

## 2. ①票面必答：`pendingStartSeen` 全部写入点

| # | 位置 | 值 | 条件/时序 |
| --- | --- | --- | --- |
| 1 | `src/EtgMultiplayerFloors.cs:200` | `true` | `ConsumeDeferredFloorRequests` 发现“更晚的待办请求”无法被本次装载覆盖，重新武装下一次 follow（同时 `followLoadTimer=0`） |
| 2 | `src/EtgMultiplayerFloors.cs:760` | `gm == null || gm.PrimaryPlayer == null || gm.IsLoadingLevel` | `AcceptFloorDescriptor` 接受宿主描述符、`myFloor` 已前移；玩家/加载未就绪则置 true |
| 3 | `src/EtgMultiplayerFloors.cs:849` | `true` | `FailClientFloorWait` 超时，先闩住再 `LeaveMultiplayerToMainMenu` |
| 4 | `src/EtgMultiplayerFloors.cs:1339` | `true` | `TickExplicitFloor`：已跟随层 == 描述符层，但 `!ExplicitFloorRecoveryReady()`（输入/布局未就绪） |
| 5 | `src/EtgMultiplayerFloors.cs:1344` | `false` | 同一分支 `ExplicitFloorRecoveryReady()` 成立、`clientFloorWait=null` 后 |
| 6 | `src/EtgMultiplayerFloors.cs:1372` | `true` | `TickExplicitFloor` 在 follow 计时前发现 `gm/Player/IsLoadingLevel` 不可用 |
| 7 | `src/EtgMultiplayerFloors.cs:1455` | `false` | 即将 `InvokeNativeFloorDestination`/`InvokeNativeCoopRestart` 之前 |
| 8 | `src/EtgMultiplayerMod.cs:3210` | `false` | `pendingStartSeen && HasManualPeer && startLoadTimer<0 && followLoadTimer<0`，玩家已可进入 foyer 时（随后 `followLoadTimer=1.5`） |
| 9 | `src/EtgMultiplayerMod.cs:6886` | `false` | 离开会话 teardown |
| 10 | `src/EtgMultiplayerSession.cs:1010` | `false` | 新 session/epoch 初始化 |
| 11 | `src/EtgMultiplayerSession.cs:1033` | `false` | 收到 floor 描述符且 `gm/Player` 就绪（随后 `followLoadTimer=1.5`） |
| 12 | `src/EtgMultiplayerSession.cs:1038` | `true` | 收到 floor 描述符但 `gm/Player` 未就绪 |
| 13 | `src/EtgMultiplayerRestart.cs:157` | `false` | foyer restart teardown |
| 14 | `src/EtgMultiplayerHostContinuation.cs:321` | `false` | host continuation 重置 |

**结论**：`pendingStartSeen` 自身有出口（1344/1455/3210 等），不是唯一卡点；真正永久为真的是 `followLoadTimer >= 0f`。

## 3. `TryGetLocalPlayerPosition` 三个 `return false`（`Mod.cs:7432-7449`）

| 行 | 条件原文 | 命名（③） | 时序 |
| --- | --- | --- | --- |
| `:7438` | `if (gm == null || gm.IsLoadingLevel) return false;` | `loading` | 场景/原生加载中；`TickSend` 在 `sendAccumulator >= interval` 且 `sendTargets.Count>0` 时才调用（`:6571/:6584/:6593`） |
| `:7439` | `if (IsClient && (pendingStartSeen || followLoadTimer >= 0f)) return false;` | `pending-start` / `follow-window` | 客机 start 未完成或换层窗口；`follow-window` 是本票死锁点 |
| `:7441` | `if (pc == null || pc.gameObject == null) return false;` | `no-player` | 玩家对象未建立/已销毁 |
| `:7445` | `catch (Exception) { return false; }` | `exception:<Type>`（独立值，不复用 `no-player`） | 有 PlayerController 但读取 position 抛异常；与 `no-player` 可区分 |

## 4. 定性：设计缺陷为主 + 两个实现缺陷

- **D0 设计违反（根）**：`Floors.cs:753-758` 明文承认同一 `float` 兼作“定时器”和“换层窗口标志”；`>= 0f` 读点把它当窗口。这是 R18 的故意违反。
- **D1 实现缺陷（复活）**：`Floors.cs:1377` 无条件 `Mathf.Max(0f, followLoadTimer - dt)`；空闲 `-1` 被提升为 `0`，之后所有 `>=0` 读点永久当真。
- **D2 设计缺陷（无独立出口）**：`Floors.cs:1321` 的解除唯一依赖 `lastFollowedFloor == currentFloorDescriptor.generation`；描述符在装载完成前前进一代则等式不成立，窗口闩在 `0`。
- **不是单纯“清零缺失”**：只把 `0` 改 `-1` 会放宽 8 个窗口读点（注释自己承认）；必须“D1 守卫 + D2 无条件解除 + 独立 window 字段”三件一起。

## 5. ②修法（照 sisyphus 裁定，两处 + 一字段）

### 5.1 D1（`Floors.cs:1377` 一行）

```csharp
if (followLoadTimer > 0f)
    followLoadTimer = followLoadTimer > dt ? followLoadTimer - dt : 0f;
```

- 只在 `>0f` 时递减；`-1`/`0` 不动，绝不从负复活。
- **不许**写成 `Mathf.Max(-1f, ...)`。

### 5.2 D2（`Floors.cs` 原生装载完成分支）

- 在 `clientLoadingFloor != null` 且 `NativeFloorReady` 成立、`clientLoadingFloor = null`、`ConsumeDeferredFloorRequests(..., "follow-complete")` 的同一分支，**无条件** `followLoadTimer = -1f;`。
- 同分支置 `clientFloorDescriptorPending = false;`；不再依赖 `lastFollowedFloor == generation` 才解除。
- 保留 `:1321` 的 equality 分支作为兜底（仍置 -1 + false）。

### 5.3 独立 window 字段（第二批，本批不做）

> **本批不新增字段、不改任何 `>=0f` 读点。** D2 修好后，原读点的“窗口”语义重新正确；迁移留到第二批，等本批窗口读数建立基线后再谈。

- 新增 `private bool clientFloorDescriptorPending;`（`Mod.cs` 与 `followLoadTimer` 同区声明）。
- **置 true**：`AcceptFloorDescriptor` 接受描述符、`followLoadTimer = 0f` 时；`ConsumeDeferredFloorRequests` 重新武装时。
- **置 false**：原生装载完成分支；`FailClientFloorWait`；`ResetFloorDescriptors`；session/restart/continuation/teardown 重置。
- **替换读点**（把 `followLoadTimer >=0f` 改 `clientFloorDescriptorPending`，`<0f` 改 `!clientFloorDescriptorPending`）：
  `Currency.cs:478/547/649`、`DoorLock.cs:682`、`Goop.cs:2717`、`Vitals.cs:240`、`Pickups.cs:301`、`Mod.cs:1905/2969/3028/7439`；`Mod.cs:3205` 用 `!clientFloorDescriptorPending && followLoadTimer < 0f`。
- **保留为 timer 的判断**：`Floors.cs:1378`（`>0f` 早退）、`Mod.cs:3190`（旧无描述符路径的递减）、`Mod.cs:1466`/`Session:1032`/`Mod:3214` 的赋值。

### 5.4 影响面

- 本批不改 wire/包布局/原生时序；只改 `Floors` 的 D1 递减与 D2 装载完成解除。
- **本批不改读点、不新增字段**；8 处 `>=0f` 读点继续用原条件，靠 D2 让窗口在装载完成时真正结束。
- `pendingStartSeen` 语义不变，仍有独立出口。

## 6. ③观测（第三个提交）

- `Mod.cs` 新增 `private long heartbeatAttempts;`，心跳分支 `:6685` 递增；**计数发生在构造消息、真正发出之前 ⇒ attempts，不是 confirmed sends**。
- 新增 `private string poseGate = "ok";`；在 `TryGetLocalPlayerPosition` 的 7438/7439/7441 及 catch 处赋值：`loading` / `pending-start` / `follow-window` / `no-player` / `exception:<Type>`。
- 摘要行（`Mod.cs:7757` 附近）追加：`heartbeatAttempts=`、`poseGate=`、`sendAccumulator=`、`sendTargets=`（`sendTargets.Count`）。
- **禁令**：心跳不得携带过期坐标当位置用；`pos` 仍为 `Vector3.zero`，不写 `lastKnown`/`stale` 到位置通道，也不让门把心跳当位置输入。

## 7. 离线验收（R24/R25）

- 抽出纯函数：窗口状态推进（D1）与“装载完成无条件解除”（D2），离线 csc `-langversion:5` 跑。
- D1 负控：去掉 `if (followLoadTimer > 0f)` ⇒ 断言“空闲 -1 经过一次 tick 仍是 -1”必须红。
- D2 负控：把无条件解除改回 `lastFollowedFloor == generation` ⇒ 断言“描述符前进一代后窗口仍解除”必须红。
- 行为判据：客机一次下行后 `poseTx` 继续增长、`poseGate` 不长期停在 `follow-window`。
- R24：合并前 `-BuildOnly` 绿读数；R25：`被测文件在范围内` 的实参/源清单证明。
