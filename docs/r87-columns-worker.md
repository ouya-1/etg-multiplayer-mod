# R87 — TankTreader BreakableColumn 同步（worker 记录）

状态：**已实现并附聚焦真实源码回归 + 负变异**；未经实机验收（无游戏启动/部署/构建）。
本轮为 review-fix 后版本（host 幂等/终止、客户端 fail-closed、cracked 视觉重放、真实源码顺序/重复/晚到/重置测试）。

归属文件（全部在 worker 拥有的 glob 内）：

- `src/EtgMultiplayerEnvironment.cs`（最小接入：常量、Harmony 钩子、守卫、重放分支、ClearColumnState）
- `src/EtgMultiplayerEnvironmentColumns.cs`（新增，列同步全文）
- `tests/ColumnTests.cs`（源码拼接夹具）
- `tests/test_breakable_column.ps1`（真实源码契约 + 负变异驱动）
- `tests/run_column_mutants.ps1`（批量变异驱动器）

## 1. 报障与根因

`docs/r87-boss-visual-batch-20261007.md` 记录 TankTreader 反馈：**主机打破石柱，客户端石柱仍在**。
诊断（读码，未实机复现）：`BreakableColumn` 此前**只有只读逐层探针**（`AppendEnvironmentProbeColumns`），
**没有**发布钩子 / 客户端请求 / 重放 / 身份冻结 / 列表，从未纳入环境同步权威路径，客户端永远保持初始贴图与碰撞。

## 2. 原生契约（`decompiled/BreakableColumn.cs`，逐字）

- `public class BreakableColumn : DungeonPlaceableBehaviour`；私有嵌套 `enum State { Default=0, Damaged=1, Destroyed=2 }`，字段 `private State m_state;`。
- 字段：`damagedSprite` / `destroyedSprite` / `flake` / `puff` / `flakeCount` / 区域参数 / `explosionData`。
- `Start()` 把 `specRigidbody.OnPreRigidbodyCollision` 接到 `OnPreRigidbodyCollision(...)`。
- 守卫：仅当 `otherRigidbody.projectile` 且名字以 `TankTreader_{Fast,Scatter,Spawn,Rocket}_Projectile` 之一开头才继续。
- Default 分支：`sprite.SetSprite(damagedSprite)` → `m_state=Damaged` → `SpawnFlakes()`。
- Damaged 分支：`PhysicsEngine.SkipCollision=true`；**`Exploder.Explode(...)`**（伤害权威）→ `SetSprite(destroyedSprite)` → `specRigidbody.enabled=false` → `SetAreaPassable()` → `IsPerpendicular=false` → `HeightOffGround=-1.95f` → `UpdateZDepth()` → `layer=BG_Critical` → `BreakableChunk.Trigger(false, Contact)` → `m_state=Destroyed`。
- `SpawnFlakes` / `SpawnRandomizeFlakes`：**纯视觉**，`puff.SpawnAtPosition(...)` + `Instantiate(flake)` 于 `UnityEngine.Random` 位置。
- `BreakableChunk.Trigger(bool destroyAfterTrigger=true, Vector3? directionalOrigin=null)`：**纯装饰**，把子块挂到 `SpawnManager.VFX`、加 `DebrisObject` 与速度；无伤害，且**非幂等**（会改动子块列表）。

**关键约束**：`Exploder.Explode` 是伤害权威，**绝不在客户端重放**。`BreakableChunk.Trigger` 无伤害但非幂等，须**至多一次**。

## 3. 设计（复用既有环境路径，主机权威）

新增 `EnvironmentColumn = 8` 与 host→client 中间态 `EnvironmentColumnCracked = 6`（超出 `EnvironmentTriggered=5`，守卫处显式放行 `(kind==EnvironmentColumn && status==EnvironmentColumnCracked)`）。

- **主机发布**：Harmony **postfix** `BreakableColumnCollisionPostfix` 在原生转移后读 `m_state`。
  `PublishColumnState`：`Default` 不发；`Damaged`→`ColumnCracked(6)`；`Destroyed`→`EnvironmentBroken(1)`。
  **幂等/终止**：`entry.destroyed` 为不可逆终态，一旦置位永不再发；同一“非终止已接受状态”（cracked）重复命中不再发。
  即“同状态 + 终止”双门控，避免重复命中产生多余 `revision++` / 日志 / 广播 / 重复 `Trigger`。
- **客户端抑制**：Harmony **prefix** `BreakableColumnCollisionPrefix` 在（已开局 && IsClient && 非重放 && TankTreader 弹跳物）时返回 `false`，整段跳过原生转移——不在客户端本地推进状态机 / 触发 Exploder。
- **客户端重放**：`TryReplayEnvironmentState` 新增 `kind==EnvironmentColumn` 分支 → `FindColumn` → `ReplayColumnState`：
  - 仅接受 `Cracked` / `Broken` 两个精确 status，其余一律拒绝（`return false`，不视为 destroyed）。
  - `Cracked`：`SetSprite(damagedSprite)` + **纯视觉掉渣**（`puff.SpawnAtPosition`，数量受 `ColumnReplayFlakeCap` 上界）+ 同步 `m_state=Damaged`；若已在 Damaged/Destroyed 则跳过（幂等，不重复抖渣）。
  - `Destroyed`：`SetSprite(destroyedSprite)` + `specRigidbody.enabled=false` + `SetColumnAreaPassable` + `IsPerpendicular=false` + `HeightOffGround=-1.95f` + `UpdateZDepth()` + `layer=BG_Critical` + `BreakableChunk.Trigger(false, position)` + 同步 `m_state=Destroyed`。**绝不调用 `Exploder`**。若已 Destroyed 则跳过（不可逆，避免重复 `Trigger`）。
  - `replayingEnvironment` 在 try/finally 中**保存并还原先前的值**（支持嵌套，异常路径亦还原）。
- **fail-closed 读取**：`ReadColumnState` 在反射字段缺失/类型异常/越界枚举值时返回 `NativeColumnUnknown(-1)` 并计数（有界诊断），**不臆造 Damaged**；`PublishColumnState` 对 Unknown 直接返回。
- **身份/查找**：石柱不进通用 warm/index 位掩码（kind=8 超出范围），改用 `FindColumn`，镜像 `FindTrap`：每次调用 `FindObjectsOfType<BreakableColumn>()` + 64f 位置界 + `EnvironmentId` 匹配。
- **晚到/顺序**：复用既有环境包去重与 `DeferEnvironmentReplay`/`DrainEnvironmentReplays`；`revision` 单调，旧包忽略。重放分支位于共享 `TryReplayEnvironmentState`，直连与 drain 两路皆覆盖。

`SetColumnAreaPassable` 对 `GameManager.Instance` / `Dungeon` / `data` / `CellData` 逐层空判，越界返回 null 的 `CellData` 被跳过（与原生直接索引不同但更安全）。

## 4. 源码证据（精确位置）

`src/EtgMultiplayerEnvironment.cs`

- L48 `private const byte EnvironmentColumn = 8;`；L52 `private const byte EnvironmentColumnCracked = 6;`
- Harmony patch：`AccessTools.Method(typeof(BreakableColumn), "OnPreRigidbodyCollision", new[]{...})` + prefix `BreakableColumnCollisionPrefix` / postfix `BreakableColumnCollisionPostfix`；目标缺失时 `LogBoth("Column hook target missing: ...")`。
- 守卫：`(status > EnvironmentTriggered && !(kind == EnvironmentColumn && status == EnvironmentColumnCracked))`、`kind > EnvironmentColumn`、`(kind == EnvironmentColumn && status != EnvironmentColumnCracked && status != EnvironmentBroken)`。
- 重放分支：`if (kind == EnvironmentColumn) { ... return ReplayColumnState(column, columnStatus); }`
- `ClearColumnState();`

`src/EtgMultiplayerEnvironmentColumns.cs`

- 常量 `NativeColumnDefault/Damaged/Destroyed/Unknown`、`ColumnDestroyedHeightOffGround=-1.95f`、`ColumnReplayFlakeCap`；`NativeColumnState = AccessTools.Field(typeof(BreakableColumn), "m_state")`。
- `ClearColumnState()`；`IsTankTreaderColumnProjectile`（四前缀逐字对齐原生守卫）。
- `BreakableColumnCollisionPrefix`（客户端抑制）/ `BreakableColumnCollisionPostfix`（主机发布）。
- `ReadColumnState`（fail-closed）/ `WriteColumnState`（`Enum.ToObject`）。
- `PublishColumnState`（跳过 Default/Unknown；终止 + 同状态双门控）。
- `FindColumn`（专用扫描 + 位置界 + 身份匹配）。
- `ReplayColumnState`（保存/还原 `replayingEnvironment`；仅接受 cracked/broken）/ `ReplayColumnCrackedVisual` / `ReplayColumnDestroyed`。
- `SetColumnAreaPassable(IntVector2,int,int)`（空判）+ `SetColumnAreaPassable(BreakableColumn)`。

## 5. 测试（聚焦真实源码 + 负变异）

`tests/test_breakable_column.ps1`（PW7，`-NoProfile -File`）：

- 校验真实产品契约字符串存在（钩子、`GetMethod(...)`、`OnPreRigidbodyCollision`、重放分支、守卫片段、`EnvironmentColumn = 8`、`EnvironmentColumnCracked = 6`、`ClearColumnState();`）——任一缺失即 fail（防测到 stub）。
- 从真实源码**正则抽取**守卫、列重放分支与列文件全部成员，拼接进 `tests/ColumnTests.cs` 夹具（夹具自带 Unity/Dungeonator/Harmony 桩；`BreakableColumn` stub 复刻原生状态机并调用被补丁 prefix/postfix；`Exploder` / `VFXPool` / `BreakableChunk` 计数）。
- `-Mutation None` → `PASS column checks=74`，退出 0。

夹具覆盖（真实源码级）：
宿主发布只发一次 cracked、销毁后终止不重发；客户端抑制原生转移且不发布；cracked 重放（换图 + 掉渣 + 纯视觉）与 destroyed 重放（换图/关碰撞/还通行区/掉碎块/绝无 Exploder）；
**顺序/重复/晚到/世界重置**：按序 cracked→broken 到达；重复 broken 不再触发碎块；stale cracked 不把视觉回退；晚到仅收 broken 也能到 destroyed；`ClearColumnState` 重置计数；
**嵌套重放**：外层已置 `replayingEnvironment` 时内层重放后仍为原值，异常路径亦还原；
**fail-closed**：越界 `m_state` 读为 -1 且不发布权威；
**ingress/replay 非法 status**（Alive/Spawned/Opened/Damaged/Triggered/未知/超范围 kind）一律拒绝。

结果（本轮，本机）：`-Mutation None` → **PASS column checks=74**；
**23/23 负变异被杀死**（`tests/run_column_mutants.ps1` 输出 `mutants ok=23 of 23`）：
`ClientNative`、`ClientPublish`、`ReplayExploder`、`ReplayPassable`、`ReplayCollision`、`ReplayChunk`、`ReplaySprite`、`CrackedSprite`、`CrackedCollision`、`GuardStatus`、`GuardKind`、`FindRange`、`FindIdentity`、`PostfixGate`、`ProjectilePrefix`、
`PublishDup`（去掉同状态门控→重复命中重发）、`PublishTerminal`（去掉终止门控→销毁后重发）、`IngressColumnStatus`（去掉精确 status 门控→非法 status 放行）、`ReplayStatus`（去掉精确 status 检查→把非 cracked 当 destroyed）、`ReplayTerminal`（去掉销毁重放门控→重复触发碎块）、`ReadFailOpen`（读取不 fail-closed→臆造权威）、`ReplayCrackedVisual`（cracked 不掉渣）、`NestedRestore`（finally 硬置 false→clobber 嵌套）。

## 6. 局限与边界（如实）

- **无实机验收**：未启动游戏、未部署、未构建共享 DLL；全部为真实源码级回归（`nativeUnityExecution=false`），不能替代实机验收。
- 夹具桩的 `SetAreaPassable`/`Exploder`/`PhysicsEngine`/`VFXPool` 等为行为等价近似，非原生二进制；顺序/晚到测试建模在共享的 `ReplayColumnState`/`PublishColumnState`/守卫 + 客户端接收契约上，未执行原生协程/帧循环。
- cracked 重放以 `puff.SpawnAtPosition` 复刻原生**纯视觉**掉渣，位置随机性由本端 local RNG 决定（原生本就随机），故端间粒子位置不保证逐点一致；`flake` 预制体的逐粒 `Instantiate` 未重放（仅取有界 VFX），避免客户端额外分配。
- 石柱“让出可通行区”用空判版实现，与原生直接索引在越界行为上不同（更安全，语义一致）。
- **协议 Revision 未提升**：新 kind=8 / 新 status=6 在既有 40 字节包内为附加语义，未改 `EtgMultiplayerProtocol.cs`。若需与旧客户端互通需版本门控——留给协调者决策。

## 7. 集成编辑（协调者）

**无需** worker 拥有 glob 之外的改动：全部位于 `src/EtgMultiplayerEnvironment.cs` 与新增 `src/EtgMultiplayerEnvironmentColumns.cs`。`build_and_run.ps1` 以 `src/*.cs` 通配，新文件自动纳入。

**待决策项**：协议 Revision 是否需要提升（新 kind/status 为附加，未提升）。若要求旧版本拒绝新包，需要协议层改动——不在本 worker 拥有范围。
