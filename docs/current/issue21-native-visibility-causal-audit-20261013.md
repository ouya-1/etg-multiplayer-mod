# #21 原生可见性因果审计（只读 IL，2026-10-13）

**结论一句话**：本次只读 IL 审计**没有**证明黑屏根因，也**没有**证明任何产品回归；
它证明的是三件事——(1) `KeepOccupiedRoomVisible` 拦 `PlayerExit` 会真实跳过一组原生副作用，
(2) 拦 `OnBecameInvisible` 在"房间里有任何活着的 `GameManager.AllPlayers` 成员"时**与原生自守门重复**，
(3) 遮挡是"目标值 + 渐隐"两段式，**脚点几何不是 render/occlusion 的有效代理**。

> 本文档只做只读核对：不执行任何原生 body、不构造 Unity 对象、不启动游戏、
> 不编译、不写 Temp、不清理、不部署、不提交。文中行号/IL 序号均可在本机复现。

---

## 1. 输入身份（读前）

| 角色 | 路径 | 字节 | SHA256 / 标识 |
|---|---|---|---|
| 原生程序集（只读） | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\EtG_Data\Managed\Assembly-CSharp.dll` | 7888896 | `C6C0ECA9747651BBE3EEACEAB5E9F391C89E2A7DFB22A0D20F7034A42A9845C3` |
| 原生 MVID | — | — | `e27c5245-924b-4031-bfbb-14aa632e24e2` |
| IL 读取器 | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\core\Mono.Cecil.dll` | 339456 | `7AE470288FFF4A402899C254D0A76CEFEF55877F5C54F96E83C797CC5BB6E2F6` |
| 仓库基线 | HEAD = origin/main | — | `c8ca976117db6826c5468088f832014848a57fdb` |
| 父规则 | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\AGENTS.md` | 5474 | mtime `2026-10-11T16:58:06Z` |

**读前冻结面抽样**（本轮未改，仅登记）：
`src/EtgMultiplayerRoomVisibilityDiagnostics.cs` 24536 B `EAC84C746229BA85DC8BD6A7570E3312925A542E12A409852C01C2942386F51C`；
`tests/RoomVisibilityDiagnosticsTests.cs` 53181 B `0E1842FE7C78A142307F6AD4D4AEF59C232C5B50C39E4506DB1472D52449183A`；
`tests/test_room_visibility_authority.ps1` 40543 B `01146675E2D401FFBAC61B9FB9E96B0FDAC162BB70336ADFEC594233EBAF2F70`；
用户 WIP `src/EtgMultiplayerRoomPresentation.cs` 28665 B `E59E9F7D213A3DF8A584C441DF74EC10377549088B4BCEAAB56C515F879CAD8C`。

**读后**：见 §8。本轮**只新建本文档**，上述任何文件均未被写入。

### 1.1 方法学警告：`decompiled/` 不是可信全文

`decompiled/Pixelator.cs` 中**不存在** `HandleRoomOcclusionChange`，
但真实程序集里 `Pixelator.HandleRoomOcclusionChange` 存在且是 414 条 IL 的核心分支方法。
同理 `overrideOcclusion` 的真实读取点是**编译器生成的协程嵌套类型**
`Pixelator/<BackgroundCoroutineProcessor>c__Iterator0::MoveNext`，在反编译树的同名文件里找不准。
**结论：任何仅凭 `decompiled/` 文本推断遮挡分支的结论都不可采信，必须回到 IL。**

---

## 2. 枚举与字段真值

```
RoomHandler.VisibilityStatus : OBSCURED=0, VISITED=1, CURRENT=2, REOBSCURED=3, INVALID=99
CellOcclusionData 字段声明顺序:
  cellOcclusion(Single)              ← raw：真正参与渲染的当前不透明度
  minCellOccluionHistory(Single)
  occlusionParentDefintion(RuntimeExitDefinition)
  cellRoomVisiblityCount(Int32)      ← 计数，来自"源房是否 CURRENT"
  cellRoomVisitedCount(Int32)        ← 计数，来自"源房是否 VISITED"
  cellVisibleTargetOcclusion(Single) ← target：CURRENT 侧
  cellVisitedTargetOcclusion(Single) ← target：VISITED 侧
  remainingDelay(Single)             ← delay：按距离排队
  cellOcclusionDirty(Boolean)        ← dirty：是否仍需渐隐
  sharedRoomAndExitCell(Boolean)     ← 见 §5.4，本版本只写不读
  overrideOcclusion(Boolean)         ← override：强制透明
```

---

## 3. `KeepOccupiedRoomVisible` 拦截的真实副作用

### 3.1 拦 `PlayerExit` → 实际拦的是 `OnExited`

`Dungeonator.RoomHandler::PlayerExit`（**共 4 条 IL**）：

```
0 ldarg.0   1 ldarg.1   2 callvirt RoomHandler::OnExited(PlayerController)   3 ret
```

`PlayerExit` **本身不是 visibility setter**，它只是一个转发壳。
Harmony prefix 返回 false 时被跳过的是 `OnExited`，其 58 条 IL 的真实副作用为：

| IL 区间 | 被跳过的原生动作 |
|---|---|
| 0-2 | `m_currentlyVisible` 守门（false 则整段不执行） |
| 5 | `OnBecameInvisible(player)` |
| 10-25 | `ExtantEmergencyCrate`：`EmergencyCrateController.ClearLandingTarget()` + `Object.Destroy` + 字段置 null |
| 26-28 | `ProcessRoomEvents(RoomEventTriggerCondition=1)` |
| 29-50 | `Minimap.Instance.DeflagPreviousRoom(this)`（单/双人两分支都归到同一调用） |
| 51-57 | `Exited` 委托 `Invoke()` |

**已证**：拦 `PlayerExit` **不是无副作用操作**——它确定性地跳过
**房间事件处理**、**小地图去旗**与**紧急箱清理**。这三点与黑屏是否相关，**未证**。

### 3.2 拦 `OnBecameInvisible` → 与原生自守门部分重复

`Dungeonator.RoomHandler::OnBecameInvisible`（61 条 IL）：

```
 0-3    if (!m_currentlyVisible) return;                  ← 幂等守门
 4-35   foreach (PlayerController p in GameManager.AllPlayers)
            if (p.healthHaver.IsDead()) continue;
            if (p.CurrentRoom == this) { flag = true; break; }   ← 原生自守门
36-37   if (flag) return;                                  ← 有活人还在本房 → 不隐藏
38-40   m_currentlyVisible = false;
41-43   set_visibility(VISITED /* =1 */);
44-52   UpdateOcclusionData(0.3f, transform.position.IntXY(), false);
54-59   BecameInvisible 委托 Invoke();
```

**已证且重要**：原生**自己**就会因为"某个活着的 `AllPlayers` 成员的 `CurrentRoom == 本房`"而提前返回。
在真实联机里远端玩家的 `PlayerController` 同样位于 `GameManager.AllPlayers`，
所以只要原生的 `CurrentRoom` 是准的，**mod 在 `OnBecameInvisible` 上的 `return false` 是冗余的**。

**未证**：本 mod 的判定走 `plugin.ResolveRemoteRoom(peer)`（网络脚点），
原生走 `p.CurrentRoom`（本地权威字段）。两者**何时分叉**未在本轮证得，
这正是"mod 拦了原生本不会拦的东西"的唯一可能窗口。

**修正旧说法**：`OnBecameInvisible` 在真正执行时写的是 `VISITED(1)`，不是 `OBSCURED`；
而 `PlayerExit` 路径**完全不含 visibility 写入**（写入发生在它调用的 `OnBecameInvisible` 里，且带自守门）。
因此"每次 `return false` 都等于 native 本会标 VISITED"是**错的**，已在本轮证伪。

---

## 4. `HandleRoomProcessing` 与 `CurrentRoom`

`PlayerController.HandleRoomProcessing`（597 条 IL）关键锚点：

| IL | 指令 | 语义 |
|---|---|---|
| 227-235 | `ldfld m_currentRoom; brfalse …; ldfld m_currentRoom; ldarg.0; callvirt PlayerExit; …; stfld m_currentRoom` | 旧房 `PlayerExit` → **紧跟无条件写 `m_currentRoom`** |
| 237-243 | `ldfld m_currentRoom; ldarg.0; callvirt PlayerEnter; …; call EnteredNewRoom` | 新房 `PlayerEnter` → `EnteredNewRoom` |
| 331-347 | 同型第二处（可见分支）：`PlayerExit` → `stfld m_currentRoom` → `PlayerEnter` → `EnteredNewRoom` | 同上 |
| 435 | `callvirt PlayerExit` | 第三处 `PlayerExit` 调用点（另一分支） |
| 260/302/310/306 | `OnBecameVisible` ×3 / `OnBecameInvisible` ×1 | 可见性事件由本方法直接驱动 |

**已证**：
1. `PlayerExit` 是 `void`，其后的 `stfld PlayerController::m_currentRoom` 在两处主分支里都是**无条件**的。
   **跳过 `PlayerExit` 不会阻止 `CurrentRoom` 更新**——这条独立用户论断成立。
2. `IsAnyPlayerInRoom` 在**整个程序集**只有 9 个调用点
   （`CurrencyPickup::Update`、`RoomHandler/<HandleTimedReinforcementLayer>c__Iterator1::MoveNext` ×2、
   `TrapEnemyConfigurator::Update`、`DraGunRoomPlacement::Update`、`MineCartFactory::Update`、
   `SimpleTurretController::Update`、`NPCCellKeyItem::Update`、`KeyBulletPickup::Update`），
   **`HandleRoomProcessing` 一次都不在其中**。
   因此 `RemoteRoomOccupancyPostfix` 改写的 `IsAnyPlayerInRoom` 返回值
   **不参与房间切换判定**，只影响上述 9 个消费者。

---

## 5. 遮挡管线：raw / target / override / shared / dirty / delay

两段式。**A 段写目标，B 段做渐隐。**

### 5.1 A 段：事件驱动写目标

`RoomHandler.UpdateOcclusionData`（两个重载，7 与 25 条 IL）
→ `Pixelator.ProcessOcclusionChange(startingPosition, targetVisibility, source, useFloodFill)`

`Pixelator::ProcessOcclusionChange`（**8 条 IL**）：

```
0 ldarg.0  1 ldarg.1  2 ldarg.3  3 ldarg.s useFloodFill
4 call Pixelator::HandleRoomOcclusionChange(IntVector2, RoomHandler, Boolean)  → 5 stloc.0  6 ldloc.0  7 ret
```

**`targetVisibility`（第 2 个参数，也就是 `OnBecameVisible` 传的 `1f` / `OnBecameInvisible` 传的 `0.3f`）
在本路径上是死参数——从未被加载。** 已证。

`Pixelator::HandleRoomOcclusionChange`（**414 条 IL**）主结构：

| IL | 行为 |
|---|---|
| 0-4 | `if (source.PreventRevealEver) return 0f;` |
| 5-12 | `V0 = (source.visibility == CURRENT) ? 1 : -1` |
| 13-20 | `V1 = (source.visibility == VISITED) ? 1 : 0` |
| 21-34 | `V2 = PrimaryPlayer == null ? Dungeon.data.Entrance : PrimaryPlayer.CurrentRoom` |
| 44-100 | 从 `source.CellsWithoutExits()` 做洪水填充收集 `HashSet<CellData> V4`（跳过非密室房的密室格） |
| 224-246 | 逐格 `remainingDelay = Distance(cell.position, startingPosition) / occlusionRevealSpeed`；返回值 = 最大 delay |
| 247-270 | **若 `source.visibility == REOBSCURED`**：counts=0/0，`visibleTarget=1`，`visitedTarget=1`，`minHistory=1` |
| 272-297 | **否则**：counts=`RoundToInt(Clamp01(V0/V1))`，`visibleTarget=0`，`visitedTarget=0.7`，`cellOcclusionDirty=true` |
| 317-381 | 对同一集合第二遍：`remainingDelay=0`，再按同一 REOBSCURED/非 REOBSCURED 双分支赋同值 |
| 400-411 | `ProcessModifiedRanges(min-3, max+3)` |

**A 段从不读 `overrideOcclusion`，也从不读 `sharedRoomAndExitCell`。** 已证（全类扫描 0 命中）。

### 5.2 B 段：`Pixelator/<BackgroundCoroutineProcessor>c__Iterator0::MoveNext`（375 条 IL）

| IL | 行为 |
|---|---|
| 89-91 | `if (!cellOcclusionDirty) continue;` |
| 92-110 | `if (remainingDelay > 0) { remainingDelay = Max(0, remainingDelay - dt); 标记仍需处理; continue; }` |
| 118-215 | 目标选择分支一：`occlusionParentDefintion != null` → 按其 `parentRoom.visibility != CURRENT` 选 `visitedTarget` / `visibleTarget` |
| 221-230 | 分支二：`cellRoomVisiblityCount > 0` → `visibleTarget` |
| 231-240 | 分支三：`cellRoomVisitedCount > 0` → `visitedTarget` |
| 241-246 | **`if (overrideOcclusion) target = 0f;`** |
| 247-272 | `diff = target - cellOcclusion`；`step = Sign(diff) * Min(Abs(diff), dt * occlusionTransitionFadeMultiplier)`；`cellOcclusion += step` |
| 273-282 | `minCellOccluionHistory = Min(minCellOccluionHistory, cellOcclusion)` |
| 283-294 | `if (cellOcclusion == target) cellOcclusionDirty = false; else 仍需处理 = true;` |
| 295-302 | **`if (overrideOcclusion) cellOcclusion = 0f;`** |

`overrideOcclusion` 在全程序集的**唯一读取点**就是这里的 IL 243 与 297（`ldfld` ×2）；
写入点仅 `CellOcclusionData::.ctor`（false）、`Dungeon.RuntimeDuplicateChunk`、
`ResourcefulRatMazeSystemController::ProcessCell` ×3、`PaydayDrillItem::ShrinkRoom/ExpandRoom`。

### 5.3 由 IL 直接得出的语义

- `cellOcclusion` 是 **raw（真正渲染用的值）**：0 = 透明，0.7 = "来过"的暗，1 = 全黑。
- 目标值只有三档来源：`visibleTarget=0`、`visitedTarget=0.7`、REOBSCURED 写死 `1/1`。
- **全黑（1.0）只可能来自"源房 `visibility == REOBSCURED`"这一支目标写入**，
  或被 `HandleRoomOcclusionChange` 的 REOBSCURED 分支写死。
- `dirty=false` 只表示"当前值已追上目标"，**不等于"画面正确"**——
  它可能追上的是一个错误目标。**本轮明确不把 `dirty=false` 当收敛证据。**
- `remainingDelay` 只影响**何时开始**渐隐，不影响终值（B 段 IL 92-110 把它减到 0 才继续）。

### 5.4 `sharedRoomAndExitCell`

全程序集 6 个引用点**全部是 `stfld`（写），无任何 `ldfld`（读）**：
`CellOcclusionData::.ctor`、`RoomHandler::MakePredefinedRoom`、
`RuntimeExitDefinition::CalculateCellData` ×2、`RuntimeExitDefinition::CorrectForSecretRoomDoorlessness` ×2。
**本版本中它是只写字段，不参与任何遮挡判定。**

---

## 6. 脚点 vs render/occlusion：**不是**有效代理

B 段（IL 118-240）决定某一格最终亮/暗，用的是**该格自己**的
`occlusionParentDefintion.parentRoom.visibility`、`cellRoomVisiblityCount`、`cellRoomVisitedCount`；
A 段（IL 5-20）写入目标时用的是**源房 `RoomHandler.visibility`**。

**全链路没有任何一处读"玩家脚点所在格/所在房"来决定该格的目标值。**

**已证**：`root(156.500, 36.875, 34.375)` 之类的世界坐标、或"玩家脚点落在 `Room_013` 内"，
**在 IL 层面不构成"该格应亮/应暗"的证据**；它最多说明角色位置。
要判定 render/occlusion，必须读**每格**的 `cellOcclusion` / 两个 target / `overrideOcclusion` / `dirty` / `remainingDelay`。

---

## 7. 已证 / 未证 / 已证伪

### 7.1 已证（本次 IL 可复现）

| # | 命题 | 锚点 |
|---|---|---|
| P1 | `HandleRoomProcessing` 不调用 `IsAnyPlayerInRoom` | 全程序集 9 个调用点无一在此方法 |
| P2 | `PlayerExit` 后的 `m_currentRoom` 存储无条件 | IL 232→235、336→339 |
| P3 | `PlayerExit` 只是 `OnExited` 的转发壳，本身无 visibility 写入 | 4 条 IL |
| P4 | 拦 `PlayerExit` 会跳过 `ProcessRoomEvents(1)` + `Minimap.DeflagPreviousRoom` + 紧急箱清理 | `OnExited` IL 10-50 |
| P5 | `OnBecameInvisible` 有原生自守门，且写的是 `VISITED(1)` + `UpdateOcclusionData(0.3f,…)` | IL 36-52 |
| P6 | `ProcessOcclusionChange` 的 `targetVisibility` 是死参数 | IL 8 条，无 `ldarg.2` |
| P7 | A 段目标值只有 0 / 0.7 / 1 三档，REOBSCURED 才给 1 | `HandleRoomOcclusionChange` IL 247-297 |
| P8 | `overrideOcclusion` 只在后台协程被读，A 段不读 | 全程序集读取点仅 2 处 |
| P9 | `sharedRoomAndExitCell` 只写不读 | 6 个 `stfld`、0 个 `ldfld` |
| P10 | 渐隐终值由目标决定，`remainingDelay` 只影响起点 | B 段 IL 92-110、247-272 |

### 7.2 未证（**不得**当成结论）

- **黑屏的必要条件与充分条件均未证**。本次没有拿到运行期 `cellOcclusion` 实测序列。
- **"跳过 `PlayerExit` 导致卡房/黑屏"未证**；P2 反而说明它不阻止 `CurrentRoom` 更新。
- **mod 与原生在 `OnBecameInvisible` 判定上的分叉窗口未证**（§3.2）。
- **`REOBSCURED` 在本机日志那一次是否真的被写入未证**——需要运行期采样。
- 04:52:29 `Entrance CURRENT / dark0` 与 04:52:32 坐标**不构成**玩家已在 `Room_013` 的几何证明（§6）。

### 7.3 本轮证伪（旧说法作废）

| 旧说法 | 证伪依据 |
|---|---|
| "每次 `KeepOccupiedRoomVisible` 的 `return false` 都等于 native 本会标 VISITED" | `PlayerExit` 路径根本不含 visibility 写入（P3）；写入在其下游 `OnBecameInvisible`，且被自守门挡（P5） |
| "`dirty=false` 即遮挡已收敛" | `dirty=false` 只表示 raw 追上了 target，target 本身可能是错的（§5.3） |
| "`decompiled/Pixelator.cs` 可作为遮挡分支依据" | 该文件缺 `HandleRoomOcclusionChange`，且 override 读取点在编译器生成的嵌套类型里（§1.1） |
| "`OnBecameVisible` 传的 1f / `OnBecameInvisible` 传的 0.3f 参与遮挡计算" | 该参数在 `ProcessOcclusionChange` 中从未被加载（P6） |

---

## 8. 回归候选：静态可证的具体行为差异（**非**黑屏根因）

**能静态证明的**只有下列确定性差异，全部来自 §3：

| # | 差异 | 触发条件 | 源码/IL 锚点 |
|---|---|---|---|
| R1 | 旧房永不 `ProcessRoomEvents(1)` | host 上 `KeepOccupiedRoomVisible` 对该房 `return false` | `RoomHandler::OnExited` IL 26-28 |
| R2 | 旧房最小地图旗永不去除 | 同上 | `RoomHandler::OnExited` IL 29-50 |
| R3 | `ExtantEmergencyCrate` 永不销毁 | 同上 | `RoomHandler::OnExited` IL 10-25 |
| R4 | `OnBecameInvisible` 的 `set_visibility(VISITED)` 与 `UpdateOcclusionData(0.3f,…)` 被跳过 | mod 判定"占用"而原生自守门判定"未占用" | `OnBecameInvisible` IL 36-52 |

**R1–R4 都还没有被证明与黑屏有因果关系。** 它们只是"确定会发生的行为分叉"。

### 8.1 交给主审的最小有效用例（**需新授权才可执行**）

```
用例 U1（R4 分叉窗口）
前置：host 端，两个 Peer 同槽位信息就绪；远端 PlayerController 位于 Room_A，本地玩家离开 Room_A
步骤：1) 记录 Room_A 的原生 p.CurrentRoom（对 AllPlayers 逐个）
      2) 记录 mod 侧 ResolveRemoteRoom(peer) 的返回值
      3) 令二者不一致（例如让远端脚点越门槛但原生 CurrentRoom 未更新）
预期：仅当二者不一致时，native 会执行到 IL 38 之后的 VISITED 写入；
      一致时 native 自守门已在 IL 36-37 返回，mod 的 return false 无额外效果
判据：以 AllPlayers 的 CurrentRoom 实测值与 ResolveRemoteRoom 返回值对拍
```

```
用例 U2（遮挡终值）
步骤：对玩家所在房与相邻房逐格采样 CellOcclusionData 的
      cellOcclusion / cellVisibleTargetOcclusion / cellVisitedTargetOcclusion /
      overrideOcclusion / cellOcclusionDirty / remainingDelay
判据：黑屏成立要求 raw 收敛到 1.0；若 raw 收敛到 0 或 0.7，则黑屏另有来源
```

**U1/U2 都未执行**（本轮只允许只读 IL）。执行需新的实机/运行期授权。

---

## 9. 如何证伪本审计

1. **推翻 P6**：若能在 `ProcessOcclusionChange` 找到一处 `ldarg.2` 的使用 → §5.1 死参数结论作废。
2. **推翻 P4**：若 `OnExited` 的调用点全部被其它路径补偿（例如另有代码补做 `DeflagPreviousRoom`）→ R2 严重性下调。
3. **推翻 §6**：若能指出任何一处 IL 用玩家脚点格决定该格 target → 脚点代理成立。
4. **推翻 §7.2**：若能提供运行期 `cellOcclusion → 1.0` 且 `overrideOcclusion=false`、
   `visibility != REOBSCURED` 的实测序列 → 存在本审计未覆盖的黑屏产生路径。

---

## 10. 与 `prefix` / `__runOriginal` 有关的语义边界

- `__runOriginal` 是**该次调用在你这个 prefix 观察点上的**是否将执行原方法的快照。
- 本 mod 的 `RoomProcessingEnterPrefix` 以 `Priority.First` 安装，
  但**后续 prefix（其它插件、或本插件其它 patch）仍可能在该观察点之后改变最终是否运行原方法**。
- 因此：**不得**用"某时刻 `__runOriginal=true`"证明原生最终执行，
  也**不得**用 `prefix` 是否进入来推断原生根因。
- 同理，本轮全部结论都来自**静态 IL**，不依赖任何 prefix 观测。

---

## 11. 本轮明确未做

- 未改任何产品/测试/runner/WIP 文件；**只新建本文档**。
- 未编译、未跑测试、未写 Temp、未清理、未部署、未启动游戏、未构造 Unity 对象。
- **未**对 `local/prune-20261013-065305-883/plan.json`（`52720D5A…`）做任何
  Prepare / Apply / Inspect 重试；该批维持 **BLOCKED**。
- `node.exe 16436` / `pwsh.exe 25208` 的创建与终止时刻**仍为 UNKNOWN，未推断、未倒填**。
- 未提交、未推送，未关 #21。
