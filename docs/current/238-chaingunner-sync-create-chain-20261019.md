# #238 客机链锤弹丸：同步→创建链路只读核查与长帧绑定判据（C）

- 任务：共享看板 `task-5`（只读核查），本文件是交付物；`task-7`（条件性产品修复）尚未领取。
- 源码身份：HEAD = origin/main = `3e11d87b14e85abeda74dfb8d33f7fe8941472c0`（2026-10-19 实读）。
- 边界：本轮**没有启动游戏、没有改 src/tests、没有写 Gitea、没有 git 写操作**；工作区里他人的未提交 WIP
  （`docs/current/enemy-native-presence-inventory-*` 等）未被触碰。本文所有结论只有两类来源：
  **源码/反编译源码事实**、**既有测试工具事实**；性能结论一律待 D 基线数据（`task-6`）判定。
- 行号均指上述 HEAD 的当前文件内容（与 10-19 上游文档里的旧行号有少量偏移，本文以当前为准）。
- **2026-10-19 收窄（Lead 裁决）**：本轮 observer 只做最小子集（per-id 四 stage + per-frame 聚合 + install bool/drops/开销声明）；
  `18 列 call 表 / PrefabPool 逐调用 / Tick 全方法表 / per-attack 分位本轮不采集`。§5.1/§5.3/§7/§10 中依赖这些的条目
  一律降级为**候选/无样本**，不得因缺表判 observer 不合格；C3 的 plugin/outside 分离以既有 FRAME-SPIKE 为准。

## 0. 核查输入与 SHA256（本机实算）

| 文件 | SHA256 |
|---|---|
| src/EtgMultiplayerProjectiles.cs | 7a6a4e32fd4ea58650a3276d39f8e7cc164dbb895e2243545076817d04880389 |
| src/EtgMultiplayerProjectilePooling.cs | 4948a6dae25de4350523f56a8a28c54eb0af94402c992eedb7261a7b5be1152f |
| src/EtgMultiplayerProjectileMotion.cs | 11e40c6d4188053194799a6ebdda09621637ee473025d53d98a8a63e6dff947e |
| src/EtgMultiplayerWorkScheduler.cs | 95daa53af5c741f9ff8126e3364cde3844b69f9fca62ace063e1d5e73be5df3f |
| src/EtgMultiplayerProjectileDescriptorWire.cs | ac968f4959d3c326f411d88b8ba7cb5c8ef5614756ee9a37af9df1268775fa56 |
| src/EtgMultiplayerMod.cs | b04a33737366d798b90869652a06d938f0a68def0724e2ddec6170b7fdbd392f |
| tests/RealPlayProjectileCaseDiagnostics.cs | 29033eb2b01ff4ea5d2897248d57a83189dbad64db788763f80a78234ceb4685 |
| tests/RealPlayProjectileCases.cs | db73eef7639eb187bd002f88a46179096c29a112e803a6ddecd191081a272979 |
| tests/RealPlayProjectileInstance.cs | a50486efd581248f4475766d593aaa6f797c7e014dda10819d2d42cd83b18eff |
| tests/RealPlayProbe.cs | 69b34a4d628e4cf72495ac86e0fa18d0fe3c917d130e1c1a37cb2668c84ece6a |
| tests/analyze_projectile_creation.ps1 | 97d3e70f15df294d077c31e8f33aab6ec5e7975ac46e599545a293ba48cdf144 |

## 1. 一句话结论

客机上每颗链锤球镜像，是**主机权威弹丸快照**驱动的纯表现副本：收包（`HandleProjectileSnapshot`）先入
`pendingProjectiles`；下一次插件 `Update` 的 `TickRemoteProjectiles` 按到达顺序尝试
`CreateRemoteProjectile`，后者先过**帧工作预算**（`FrameWorkGovernor.TryConsumeCreate`，最坏 4 ms/帧），
过了才走 `SpawnManager.SpawnProjectile(prefab, pos, rot, false)`（池借用或 `Instantiate`），然后做模组自己的
初始化（`Start()`、关掉除 `Projectile`/`SpeculativeRigidbody`/`tk2dBaseSprite` 外的全部 MonoBehaviour、
SBR 重建、碰撞掩码、反射身份登记），此后逐帧由模组把插值目标写进 `specRigidbody.Velocity`（原生
`Projectile.Update` 被前缀短路），**物理/碰撞/TrailRenderer/粒子仍在本机跑**；移除包或 0.75 s 无更新则
`DestroyRemoteProjectile`→把对象还回引擎池。**该路径的创建量、每帧容量与推迟行为都可以从既有事件/帧表逐帧绑定**，
但本票计划中的 instance 夹具默认**没有** per-id 收包/创建事件与逐调用耗时表（见 §5.1、§7），这是 D 基线前必须
补的最小测试侧接线，否则“收包帧”这一环无法成为可执行判据。

## 2. 链路逐步（文件:行号）

### 2.1 主机侧：worldId 从哪来（客机来源判据的上游）

- 敌人弹丸的登记入口是 `AIBulletBank.CreateProjectileFromBank` 的 postfix：
  `src/EtgMultiplayerProjectiles.cs:114-133` 安装，`135-164` 的 `EnemyBankProjectileCreated` 在主机侧
  `TryFindEnemyActor` 后调用 `RegisterHostProjectile(__result.GetComponent<Projectile>(), owner, 0, (ushort)index, 0, 0)`
  （`163`）。无主 bank（陷阱/炮塔/LotJ）走另一支（`153-157`、`185-256`），与本票链路无关。
- `RegisterHostProjectile`（`614-632`）：分配单调 `state.id = ++nextProjectileId`，写 `hostProjectiles/hostProjectileIds`，
  `WatchProjectile` 挂 `OnDestruction`，`ReadHostProjectile` 采样一次，并**立即广播一条单记录快照**
  （`631` `BroadcastProjectileChunk(new List<NetworkProjectile>{state},0,1)`）。
- 常规节拍：主机 `TickProjectileSync` 每 `ProjectileSnapshotInterval = 0.05 s`（`src/EtgMultiplayerProjectiles.cs:14`）
  扫 `StaticReferenceManager.AllProjectiles`，重采样并每 24 条分块广播（`774-800`、`939-969`）。
- 链锤球具体 prefab：原版 `GunNutSpin1` 的 bolas 投掷每发 `Fire` 5 颗
  （`decompiled/GunNutSpin1.cs:47-51`：`ball_trail` ×2 + `link` ×3；`BolasBullet` 的基类名见同文件 `72-76`）。
  ⇒ 主机每次投掷会登记 5 个 worldId，客机应有 5 个对应镜像（若只观测到 2 个，说明 `link` 未进这条通道，
  是 D 基线要报的未覆盖，不得用 24 条碰撞行倒推创建数）。

### 2.2 客机收包（PhaseReceive）

- `Update` 里 `workGovernor.Enter(PhaseReceive) → PumpReceive()`（`src/EtgMultiplayerMod.cs:1485-1489`）；
  收包泵自身有软/硬时限与 200 条/帧上限（`4726-4738`、`4980-5070`）。
- `MsgProjectileSnapshot(0x30)` 在业务分发处直接调 `HandleProjectileSnapshot(data)`
  （`src/EtgMultiplayerMod.cs:5377`；移除包 0x31 在 `5378`）。
- `HandleProjectileSnapshot`（`src/EtgMultiplayerProjectiles.cs:979-1037`）：
  - 先按包内每条记录解码/校验（`998-1011`），再按 `id` 找现成 state（`1012-1015`），
  - 更新字段 + `state.motion.Add(...)`（`1016-1033`；`ProjectileMotionHistory.Add` 是定长 8 样本、零逐帧分配，
    见 `src/EtgMultiplayerProjectileMotion.cs:7-27,71-91`），
  - `state.projectile == null ? pendingProjectiles[id]=state : remoteProjectiles[id]=state`（`1034-1035`）。
  ⇒ 收包帧本身只做解码与入表；**创建不在收包帧发生**，除非该 state 已存在另一条路径（不会）。
  单条记录 48 B（`13`），一帧一批 5 颗 = 1 个 `12+5*48=252 B` 的包 + 之后每 50 ms 的刷新。

### 2.3 客机创建（PhaseState 内的 `TickProjectileSync`）

调用链：`src/EtgMultiplayerMod.cs:1525` `workGovernor.Enter(PhaseState)` → `1526-1551` 一串 Tick →
`1551 TickProjectileSync(dt)` → `src/EtgMultiplayerProjectiles.cs:801` `else if (IsClient) TickRemoteProjectiles()`
→ `RefreshResourceTelemetry()`（`Mod:1558`）→ `Mod:1560` `Exit(PhaseState)`。

`TickRemoteProjectiles()`（`src/EtgMultiplayerProjectiles.cs:814-937`）：

1. 闸门：`CanCreateEnemyDummies()`（`Mod:2859-2869`：读盘/生成/前厅/下落/房间外时为 false）且不可重入（`816`）。
2. 候选：把 `pendingProjectiles` 的 key 拷进**复用**的 `scratchPendingProjectileIds`（`820-821`），
   按 `receivedAt` 升序排序（`822-826`、`804-812`）；上限 `PendingProjectilePolicy.PendingCapacity = 512`（`827`）。
3. 逐条：0.75 s 无新包则丢弃（`831`）；解析模板失败按策略重试/丢弃（`837-860`；
   `PendingProjectilePolicy` 见 `src/EtgMultiplayerProjectileDescriptorWire.cs:84-106`，模板死线 1.5 s、容量 512）；
   `CreateRemoteProjectile(state)` 成功才从 pending 移除（`863`）。
4. 随后遍历已 live 的 `remoteProjectiles`（`866-927`）：0.75 s 无包或对象空则进 expired（`874-875`）；
   `ApplyProjectileVisual`（`876`）；视觉开关；单帧修正限速（`912-921`，默认开，`708-709`）；
   把目标位移写成 `specRigidbody.Velocity = (target-pos)/Δ`（`924-925`）；expired 统一
   `DestroyRemoteProjectile(id, false)`（`928`）。

`CreateRemoteProjectile`（`src/EtgMultiplayerProjectiles.cs:1205-1411`）的顺序与开销点：

| # | 步骤 | 行号 | 开销性质 |
|---|---|---|---|
| 1 | 解析模板 prefab：live owner → guid/终态缓存 → 资源键缓存 | 1226-1252；`ResolveProjectilePrefab` 1112-1152，`ResolveEnemyTemplate` 1158-1172 | 缓存命中是字典；**首见**要做 bank 索引/资源键（`1117,1133-1140`） |
| 2 | 预算门 `TryConsumeCreate(CreateClassProjectile, now)`，拒绝→`NoteCreateDeferred` 返回 false | 1253-1258 | 纯计数；拒绝时对象未创建 |
| 3 | 同 id 已 live 先销毁 | 1264 | 回收路径前置 |
| 4 | 出生点 = 插值时钟采样 | 1265-1267 | 无分配 |
| 5 | `SpawnManager.SpawnProjectile(prefab.gameObject, pos, rot, false)` | 1275-1276 | 池借用或 `Instantiate`（`decompiled/SpawnManager.cs:233-240,417-435`） |
| 6 | `GetComponent<Projectile>()`，失败销毁 | 1277-1282 | 组件查找 |
| 7 | 清掉池复用对象上的旧网络身份（映射/反射投影/旧 id live 项） | 1286，实现在 `src/EtgMultiplayerProjectilePooling.cs:66-85` | 字典操作；命中复用对象时触发 `RetireMineFlayerTrail`/`RememberClientReflectionProjection` |
| 8 | 写模板缓存/占号/登记 `remoteProjectiles`、`remoteProjectileIds`、反射投影 | 1287-1294；模板缓存 `1473-1526` | 可能触发模板缓存淘汰（`1478-1514`）；反射投影登记见 `src/EtgMultiplayerProjectileReflectionNative.cs:830` |
| 9 | owner/shooter、伤害、range/speed、碰撞位 | 1308-1324 | 直接字段写 + `collidesWithPlayer` 可能触发 `UpdateCollisionMask`（1322-1323 只写 bool） |
| 10 | `WatchProjectile`、`projectile.Start()` | 1325-1326 | **原生 Start**（`decompiled/Projectile.cs:698-800`）：`StaticReferenceManager.AddProjectile`、`DepthLookupManager.ProcessRenderer`、可能的 `AkSoundEngine.PostEvent`、sprite 高度/翻转；首次还会在 `OnSpawned` 里分配 `ProjectileData`/`BulletScriptSettings`（`Projectile.cs:2843-2850`） |
| 11 | 逐组件关 MonoBehaviour（保留 Projectile/SBR/tk2dSprite） | 1347-1354 | **每次创建一次 `GetComponentsInChildren<MonoBehaviour>(true)` 数组分配 + 整棵子树遍历**；`BeginDisabledComponentTracking` 首次给该 projectile 分配 `List`（`Pooling.cs:48-59`） |
| 12 | `UpdateCollisionMask`、SBR enable/忽略层/`Reinitialize` | 1358-1363 | `AddCollisionLayerIgnoreOverride` 与 `Reinitialize` 是物理侧登记 |
| 13 | `ApplyProjectileVisual`（角度/spriteId/scale/flip/黑弹） | 1364；实现在 1413-1435 | 逐创建一次，另有逐帧调用（见 2.4） |
| 14 | 视觉审计开关分支 | 1365-1378 | 默认全关 |
| 15 | finally：`Exit`+`SettleProjectileCreate(elapsed)` | 1405-1410 | 实测耗时回写预算估计 |

**注意池行为**：`ignoresPools=false` 时 `Spawn` 走 `PathologicalGames` 池（`decompiled/SpawnManager.cs:430-434`）。
池借用的对象若来自 `_despawned`，走 `SetActive(true)` 而**不会**自动再跑 `Awake`；但无论新造还是复用，
`SpawnPool.Spawn` 都会对整棵子树 `BroadcastMessage("OnSpawned")`（`decompiled/PathologicalGames/SpawnPool.cs:209-248`），
因此模组在 `Projectile.OnSpawned/OnDespawned` 的前缀 `NetworkProjectileReused`（`src/EtgMultiplayerProjectiles.cs:518-528`）
每次借用都会执行身份清理。池空时 `PrefabPool.SpawnNew` 才 `Instantiate`（`decompiled/PathologicalGames/PrefabPool.cs:257-295`），
这条分支的耗时对应 heap 观测里的 `PrefabPool.SpawnNew`/method 行（见 §5.1）。

### 2.4 逐帧维持（客机）

- 原生 `Projectile.Update` 被前缀短路：`NetworkProjectileUpdate` 对 `remoteProjectileIds` 中的对象返回 false
  （`src/EtgMultiplayerProjectiles.cs:120-121,512-516`）。运动由模组每帧写 `specRigidbody.Velocity` 驱动
  （`914-925`），所以**物理步进/碰撞检测仍在本机发生**（`specRigidbody.enabled=true`，`1359`；
  与票面“客机 24 条 `COMBAT-COLLISION` 链锤球行”一致）。
- 动画：`tk2dSpriteAnimator` 等 MonoBehaviour 在创建时被关（`1347-1354`），但 `tk2dBaseSprite` 保持启用
  （`1349-1350` 显式跳过），`ApplyProjectileVisual` 每帧写角度/spriteId/scale/flip（`1413-1435`）。
- 渲染/拖尾：`TrailRenderer`/`CustomTrailRenderer`/`ParticleTrail` 是 Renderer/粒子组件，**不在**被关的
  MonoBehaviour 名单里；池借用的原生 `OnSpawned`/首次 `Start` 会 `Clear()` trail 并开粒子发射
  （`decompiled/Projectile.cs:2869-2889`），`Cleanup` 时再 `Clear()`/关发射（`2950-2961`）。⇒ 每颗镜像的
  Trail 渲染与粒子模拟是客机侧真实负载，且**不**计入模组 Update。
- 音频：`Projectile.Start` 只有在 prefab 配了 `additionalStartEventName` 时才 `PostEvent`（`Projectile.cs:706-709`），
  prefab 具体取值本轮未核（见 §8 未覆盖）。

### 2.5 回收（客机）

- 主机 `RemoveHostProjectile` 发 `MsgProjectileRemove(0x31)`（`src/EtgMultiplayerProjectiles.cs:659-673`）；
  客机 `HandleProjectileRemove`→`DestroyRemoteProjectile(id, true)`（`1437-1440`）。
- 还有两条本地回收：0.75 s 无快照过期（`874-875,928`）、对象被原生销毁
  （`OnNetworkProjectileDestroyed` 客机分支 `639-657`）。
- `DestroyRemoteProjectile`（`1442-1468`）：tombstone 记账（1444）→ 清 pending（1446）→
  `RememberClientReflectionProjection`（1453）→ `RestoreReusedComponentState`（1464，把模组关掉的组件**逐个重新启用**）
  → `TryReturnProjectileToPool`（1465-1466；`SpawnManager.Despawn` 成功则池内停用，失败才 `Destroy`；
  见 `Pooling.cs:118-127`、`decompiled/SpawnManager.cs:274-296`）。
- 池内停用会 `BroadcastMessage("OnDespawned")`（`PrefabPool.cs:144-163`）→ 原生 `Projectile.Cleanup`
  （`decompiled/Projectile.cs:2894-3000`）：`StaticReferenceManager.RemoveProjectile`、trail clear、sprite 复位、
  `specRigidbody.Cleanup()`、`PhysicsEngine.DeregisterWhenAvailable` 等；池超过 `cullAbove` 时还会起
  `CullDespawned` 协程延后 `Destroy`（`PrefabPool.cs:157-204`）。⇒ 回收帧也可能出现一次性原生开销，
  必须与创建帧分开绑定（§5.3 C5）。

### 2.6 敌人复制体组件禁用与本链路的边界

- `src/EtgMultiplayerMod.cs:2421-2452`（当前行号）：复制体建好后 `GetComponentsInChildren<MonoBehaviour>(true)`，
  除 `tk2dBaseSprite`（2433）、`PlayParticleSystemDuringBossIntro`（2440）、`AdditionalBraveLight`（2445）
  之外全部 `enabled=false`；随后所有 `Collider` 关掉（2451-2452）。`BehaviorSpeculator/AIActor` 因而是关的，
  **冻结副本不跑甩链锤 AI**（与 M 轮结论一致，此行号是当前 HEAD 的准确位置；上游文档写的 2426-2461 是同一循环的近似区间）。
- 但敌人 prefab 上的 `AIBulletBank.Awake` 在复制体 `Instantiate` 时就已跑过（`Mod:2388`），它对
  `preloadCount>0` 的 bullet entry 会 `PoolManager.Spawn/Despawn` 预热（`decompiled/AIBulletBank.cs:254-278`）。
  ⇒ **子弹池可能在敌人复制体创建帧就被预热**，客机首次投掷未必是首次 `Instantiate`；D 基线必须把
  “敌人复制体创建帧 / 首次攻击 / 重复攻击”分阶段比较，不能把首次攻击的耗时直接外推到每次攻击。

## 3. 创建预算与推迟的可执行语义

| 机制 | 事实 | 行号 |
|---|---|---|
| 预算总量 | `SoftBudgetMs=2.0`、`BurstBudgetMs=4.0` | `src/EtgMultiplayerWorkScheduler.cs:31-32` |
| 创建配额 | 敌人 2/帧、弹丸 128/帧；后者只是“零成本/坏时钟护栏” | `99-110` |
| 弹丸有效门 | `TryConsumeCreate(CreateClassProjectile, now)`：`RemainingMsAt(now) < projectileCreateEstimateMs` 则拒绝 | `1086-1092` |
| 剩余预算 | `BurstBudgetMs − 本帧顶层 union`（含当前打开区间已耗时，不是把嵌套区间相加） | `264-274` |
| 创建估计 | 初值 0.10 ms；每次成功创建后 `SettleProjectileCreate` 用实测，clamp [0.01 ms, 4.0 ms]，25 % 平滑 | `110-110,1094-1101,157` |
| 拒绝行为 | `NoteCreateDeferred`，state **留在** `pendingProjectiles`（原 `receivedAt` 不变），下一帧按到达顺序重试 | `1103-1108`；`src/EtgMultiplayerProjectiles.cs:863,1254-1258` |
| pending 生命周期 | 0.75 s 无新包丢弃；模板 1.5 s 死线；容量 512 | `src/EtgMultiplayerProjectiles.cs:831`；`DescriptorWire.cs:84-106` |
| 可观测输出 | `FRAMEBUDGET … createProj=<granted>/defer=<items>/peak=<per-frame peak>` 附在 PERF 行 | `WorkScheduler.cs:1154-1156`；`src/EtgMultiplayerProfiler.cs:962` |

**推导出的可检验预测（D 基线用）**：

- P1：一批 N 颗若在同一收包帧到达且创建预算够，则它们在同一帧创建（事件里 `replica_created.frame` 相同）；
  若超预算，则**跨帧**创建、且帧序与 `receivedAt` 序一致——这是“推迟”最直接的签名。
- P2：首帧的接受量由“剩余 4 ms / 当时的 estimate”决定；estimate 初始 0.10 ms，因此**第一颗创建前**可能连试多次，
  一旦实测把 estimate 抬高（最多 4 ms），同帧后续创建即被拒 ⇒ 长创建帧后面紧跟“欠账帧”是常见形态，
  不能当成“多批攻击”。
- P3：`createProj/defer` 是**累计/窗口**值，不是帧级；帧级推迟只能由事件（成功 vs 调用）或 heap 观测的
  调用行反推（§5.3 C2）。
- P4：若长帧的 `pluginFrame`/`state/max` 很小而 `unknownMax` 接近长帧，则帧耗时在模组计时之外（GC/原生渲染/
  物理/调度），不能记成“创建慢”。

## 4. 重开销点清单（候选，不是结论）

| 编号 | 位置 | 机制 | 期望在数据里的签名 | 否证条件 |
|---|---|---|---|---|
| E1 | `Projectiles.cs:1275-1276` + `SpawnManager.cs:417-435` | 池借用 vs `SpawnNew`（`Instantiate`） | heap 观测 `PrefabPool.SpawnNew` 行出现/耗时高；`Spawn` 的 `ignoresPools=false` 行对应池借用 | 全部命中 `SpawnInstance` 且耗时可忽略 |
| E2 | `Projectiles.cs:1226-1252,1112-1152` | 首次模板解析/资源键 | 每资源只一次；长帧次数远少于攻击次数 | 每个创建周期都出现 |
| E3 | `Projectiles.cs:1326` + `decompiled/Projectile.cs:2841-2892,698-800` | 原生 `Start/OnSpawned`（SBR 登记、depth、trail clear、粒子发射） | 计入 `CreateRemoteProjectile` 的 heap 行 `elapsedMs`；`SpawnNew` 首次更高 | 创建行耗时小 |
| E4 | `Projectiles.cs:1347-1354` | 每次创建 `GetComponentsInChildren<MonoBehaviour>(true)` 数组 + 遍历 | 每创建一次的 `liveHeapDeltaBytes` 有稳定正值（受堆噪声影响，需多帧均值） | 分配量低于噪声 |
| E5 | `Projectiles.cs:1286-1294`；`ReflectionNative.cs:830` | 反射身份登记/旧身份清理 | 池复用对象的创建行额外高 | 复用/新建无差异 |
| E6 | `Projectile.cs:2869-2889`，客机逐帧渲染 | TrailRenderer/粒子 | **不在插件计时**：长帧 `pluginFrame` 小、无 GC、无 deschedule | `pluginFrame`≈长帧 |
| E7 | `Projectiles.cs:1358-1363` + 每帧 SBR 速度写入 | 物理/碰撞体重建与步进 | 创建行含 `Reinitialize`；长帧若物理为主则 CPU 忙等、plugin 小 | 创建行与长帧无关 |
| E8 | `Projectiles.cs:1413-1435` | 逐帧 visual 写（每 live 镜像） | 与 live 数成正比、与攻击批次无强绑定 | 相关性不符 |
| E9 | `Projectiles.cs:1442-1468`；`PrefabPool.cs:144-204` | 回收/池停用/清理/延后 cull | 移除帧或其后出现长帧；heap 行 `TickRemoteProjectiles`/`DestroyRemoteProjectile` 高 | 长帧全在创建帧 |
| E10 | 全路径 | GC（小对象：state、数组、字符串、池登记） | `FRAME-SPIKE gc1/gc2>0`、`gcAllocDelta` 大；或 `gc0` 单列不足 | `gc1=gc2=0` 且 heap delta 小 |
| E11 | `Projectiles.cs:979-1037` | 收包解码/motion.Add | `HandleProjectileSnapshot` heap 行耗时；收包帧 `net` 相位峰值 | 收包行耗时可忽略 |
| E12 | `Projectiles.cs:631,939-969` | 主机广播（对照） | 主机侧发送/接收帧成本 | 主机无同拍长帧 |

## 5. 与 D 基线逐条对齐判据

### 5.1 证据载体矩阵（先确认口径，再谈结论）

| 载体 | 何时产生 | 关键列/行 | 缺口 |
|---|---|---|---|
| `projectile-case-events.tsv` | 仅 `-etgm-projectile-case`（`tests/RealPlayProbe.cs:88`，安装门 62-64） | `id stage frame seconds wave ordinal`；stage 8 种（`tests/RealPlayProjectileCaseDiagnostics.cs:12-15`） | instance 启动与 case 参数混用被拒（`RealPlayProbe.cs:91-99`） |
| `projectile-case-heap.tsv` | 同上 + `-etgm-projectile-allocation true`（`RealPlayProjectileCaseDiagnostics.cs:77-78`） | `frame phase method elapsedMs liveHeapDeltaBytes gcDelta startFrame endFrame startTick endTick depth exception heapSampled ignoresPools prefixTick finalTick prefixMs tailMs`（398-426） | 只记 `GC.CollectionCount(0)`；无 gc1/gc2；**本轮 chaingunner observer 不采集该表**（Lead 收窄），只有既有 case 入口才有；E1/E3/E4/E5/E9 的逐调用证据因此不可得，只能候选 |
| `projectile-case-frames.tsv` | case 驱动写（`tests/RealPlayProjectileCases.cs:438-445`） | `seconds phase frameMs worldProjectiles gc0 frame startTick endTick startPhase endPhase startGc0` | 无 gc1/gc2/heap |
| `frame-times.tsv` | **非 case 模式每帧**（`RealPlayProbe.cs:153,258-275`） | `seconds deltaMs frame loading wallClock clockText gc0 gc1 gc2 heapBytes heapSizeBytes` | case 模式不写数据行（`258` 的 `!ProjectileCaseMode`） |
| `FRAME-SPIKE`（realplay.log） | 非 case 模式、`frameMs>100`，10 s 窗口最多 8 条（`RealPlayProbe.cs:2053-2057,2216`） | `ms gc0 gc1 gc2 gcAllocDelta heapMB pluginPeak pluginFrame phasePeak phaseFrame`（2221-2246） | **不带 frame 号**；需用计数器元组与 frame-times 行配对 |
| 产品 PERF/PROFILE 行 | 每 10 s（`Profiler.cs:1237`） | `FRAMEBUDGET` 全区段（`WorkScheduler.cs:1130-1156`）、`PROFILE combat-part=projectiles … max=… peakFrame=`（`CombatProfile.cs:61-69`）、STALL-OURS/BURST-PLUGIN 带 phases/combatParts（`Profiler.cs:1184-1222`） | 窗口聚合，非帧级 |
| `projectile-instance-frames.tsv` / `projectile-instance-events.tsv` | instance 驱动（`RealPlayProjectileInstance.cs:1547-1561`） | frame 行含 `role stage frame seconds phase … worldId … stopwatchTicks`（1152-1554）；事件行含 `world_registered/replica_appear/replica_remove/script_vanish/native_termination`（239-277,943-958,1186,1238） | **没有 snapshot_received/replica_deferred**；`replica_appear` 是“首个 LateUpdate 观察到”，不是创建调用本身 |

**本票 fixture 的既定形态是 instance 模式**（`task-2` 契约）。2026-10-19 Lead 收窄后的 observer 子集：per-id 只记
`source_created/snapshot_received/replica_created/replica_deferred` 四个 stage，另有 per-frame 聚合
（received/created/deferred/pending/liveRemote/createCallCount/createElapsedMsSum/Max）。⇒ 收包帧与推迟帧**可以**成为
可执行判据（C1/C2/C4/C6），但 `snapshot_sent`、18 列 call 表、`PrefabPool` 逐调用、per-attack 分位**本轮不采集**；
依赖这些的条目（C0 的 sent 校验、C1 的逐调用父子拆分、C3 的 SpawnNew vs 池借用、C5 的回收调用行）一律降级为候选/无样本。

### 5.2 绑定规则（强制）

用 `worldId`（= `projectile-case-events.id` / instance 的 `worldId`）做**唯一 join 键**，时间只作顺序校验：

- R1 同一 id 的 stage 必须满足顺序 `source_created ≤ snapshot_sent ≤ snapshot_received ≤ replica_created`；
  本轮 `snapshot_sent` 未采集，故只校验 `source_created ≤ snapshot_received ≤ replica_created`，缺的阶段跳过（不记未命中）。
  （同端点内 `frame`/`seconds` 单调；跨端只比较相对本机 case 起点的 `seconds`，不比较 `frame`）。
- R2 帧号语义：事件 `frame=Time.frameCount`（postfix 时刻，可能发生在 Update 内）；帧表行 `frame` 是
  **闭合采样帧**（该行区间 `startTick→endTick` 覆盖该帧 Update，见 `RealPlayProjectileCases.cs:16-27,162-187`）。
  所以“创建发生在帧 F”对应帧表 `frame==F` 的行，**不允许**取 F+1 行替代（除非明确记录并单独标记）。
- R3 FRAME-SPIKE ↔ frame-times 的配对只能按元组：同一帧的 `deltaMs`、`gc0` 差、`gc1` 差、`gc2` 差、`heapBytes`
  与 FRAME-SPIKE 的 `ms/gc0/gc1/gc2/gcAllocDelta/heapMB` 精确对应；配对失败就记 UNBOUND，不得按时间邻近猜。
- R4 事件表没有“收包”时，用 instance 事件行推定收包帧只允许写成
  `snapshot_received≈最早可证帧`（例如 `replica_appear.frame` 的前一帧），并标注“推定”。
- R5 攻击编号 k 由 A 驱动按真实攻击开始/结束计数给出（`task-2`），事件/帧行必须带 k 或能由
  `seconds` 落入 [attackStart,attackEnd] 区间唯一归属；**不得**用 6.7 s 周期硬切。
- R6 主机侧 `source_created` 用 `RegisterHostProjectile`/`hostProjectileIds` 首次出现（instance 驱动
  `InstanceRefreshWorldIds` 的 `world_registered` 是首帧观察，见 `RealPlayProjectileInstance.cs:943-958`，
  允许 1 帧误差，必须写成“首帧观察”而不是真实登记时刻）。
- R7 回收：`remove_received`（事件）优先；无事件时用 `replica_remove`（instance 事件）并把两者分开列。

### 5.3 判据清单（每条都有通过/否证条件）

- **C0 攻击↔创建帧绑定**：对每个攻击 k，统计主机 `source_created` 的 id 集合 S_k 与客机
  `replica_appear/replica_created` 的 id 集合 C_k；通过条件：`S_k` 非空、`C_k ⊆ S_k`、`|C_k|` 与
  “本攻击真实发射数”一致（bolas 一次投掷 5 颗，见 §2.1；若 `link` 不进通道则差额必须被计数，不能用估计补）。
  否证：出现 `C_k ⊄ S_k`（客机自造）或 `C_k` 集中在无攻击帧。
- **C1 长帧是否创建帧**（>100 ms 帧 F）：帧表 → 事件中 `replica_created.frame==F` 的 id 数 n_F、
  `snapshot_received.frame==F` 的 id 数 r_F；per-frame 聚合 `createCallCount/createReturnedFalse/deferred/
  createElapsedMsSum/Max`：正常路径 `n_F + createReturnedFalse == createCallCount`，`deferred` 是其中预算拒绝的子集；
  `createElapsedMsSum/Max` 给出该帧创建耗时上界；通过（创建型）条件：n_F>0 且这些 id ∈ S_k。
  否证（非创建型）：n_F==0 且 r_F==0。缺 12 列版时用 11 列（无 `createReturnedFalse`）并记 NA，C1 仍以 n_F/r_F 判。
  （完整 18 列 call 表本轮不采集：不得因此判 observer 不合格，也不能把“逐调用父子拆分”当 C1 前提。）
- **C2 推迟判定**：同一 id 出现 `snapshot_received.frame < replica_created.frame`；用 `receivedAt→createdAt`
  （`src/EtgMultiplayerProjectiles.cs:1300` 的 `PerfDangerSpawn` 语义，注意该统计当前**没有**产品上报出口，
  只有 `tests/FourPlayerStutterScenario.cs:2719-2722` 这种场景侧读取）或事件差值重算；通过条件：
  推迟量与该帧 `FRAMEBUDGET createProj/defer` 的窗口增量方向一致。收窄 observer 的直接证据是 per-frame
  `pending/deferred/createReturnedFalse/createCallCount` 四列；这套列缺失时才降级为候选。否证：所有 id 同帧创建且 defer 无增长。
- **C3 materialize vs 大代 GC（根因分离，本票最关键；收窄后只判到 plugin/outside 两级）**：
  - 若 `FRAME-SPIKE`/`frame-times` 显示长帧 `gc1/gc2` 增量为 0 且 `gcAllocDelta` 与平时同量级 ⇒ 大代 GC 否证；
    注意 `FRAME-SPIKE-CAPS maxGeneration=0` 时 `gc1/gc2` 恒 0，**不构成**否证，必须看 `gcAllocDelta`/`heapBytes`/`gc0`。
  - 若 `pluginFrame`/`pluginPeak`/`phasePeak` 占长帧 `ms` 的绝大部分，且 per-frame
    `createElapsedMsSum/Max` 能解释其中创建部分 ⇒ PLUGIN-CREATE（创建路径内）；
  - 若 `pluginFrame` 小、`unknownMax` 接近长帧、`gc1/gc2`=0、`gcAllocDelta` 小 ⇒ OUTSIDE-PLUGIN；
    **收窄 observer 下 native materialize 与 render/physics/池内部不可再分离**，只能记 OUTSIDE-PLUGIN（未分离）候选，
    不得写成“materialize 成立”。
  - 若 `cpuMs≈wallMs` 且无 GC/无插件工作 ⇒ DESCHED；其余记 UNBOUND。
  - 既有 FRAME-SPIKE 的 `phasePeak/phaseFrame` 只用于命名产品相位，不用于推断单次原生调用；
    完整 call 表的父子嵌套规则在本轮不适用（无该表），保留为后续可选。
- **C4 镜像来源清楚（票面验收 3）**：对整段观测：`sourceIdsWithoutReceipt`、`clientIdsWithoutSource` 必须为 0
  （`tests/analyze_projectile_creation.ps1:94-112` 已有同口径实现）；客机侧 `hostProjectileIds` 应恒空、
  客机 `remoteProjectiles` 的所有 id 都能在主机 `S_k` 里找到；客机自造计数=0、模板未解析落 pending 的 id 与原因
  （`TemplateDeadline`/`DropOverflow`，`DescriptorWire.cs:99-105`）必须单列。
- **C5 回收帧**：对移除 id 的 `remove_received.frame`（无该事件时用 instance 事件 `replica_remove` 兜底）
  统计该帧是否 >100 ms；通过条件：长帧与创建帧/回收帧的归属互斥说明清楚，不能把“回收帧”混进创建帧解释。
  收窄 observer 下回收→池/销毁的逐调用证据不可得（无 call 表），只能候选。
- **C6 每帧创建量**：从事件按 frame 重算 `createsPerFrame`；与 per-frame 聚合
  `created/deferred/createReturnedFalse/pending/liveRemote/createCallCount` 交叉校验：正常路径
  `created + createReturnedFalse == createCallCount`、`deferred ≤ createReturnedFalse`；`deferred` 与
  `createReturnedFalse` 重叠，**禁止**把 `created+deferred+createReturnedFalse` 相加再比 `createCallCount`。
  并与 `FRAMEBUDGET createProj/peak`（窗口，仅方向）对照。product 里 `perfSpawnPeakPerFrame` 只写不读
  （`Profiler.cs:311,1223-1228`），**不能引用它当输出**。缺 per-frame 聚合列时只保留 `createsPerFrame` 与分位，不判闭合。

### 5.4 明确禁止的推断

1. **±0.6 s / ±1.0 s / ±2.0 s 时间窗重合只作候选**（票面数字本身只是同一现象的另一表述，且 130 个长帧里
   仍有 15/55/38 个不在窗内）——根因判定必须落到同一个 worldId/同一帧。
2. 不得把包含区间相加：帧耗时以帧表一行/FRAME-SPIKE 一行为准；phase union/max 用 `FRAMEBUDGET` 的 per-phase
   `max`，**不要**把 `net+session+state+...` 或 heap 的父子行相加当总耗时（设计说明见
   `src/EtgMultiplayerWorkScheduler.cs:6-24`）。
3. 不得用平均值替代分位数；不得用 `gc0` 单列断言“大代 GC”；不得用 10 s 窗口聚合值当帧级证据；
   不得用 `maps:rp`（报告时刻瞬时值）代替帧级 `worldProjectiles`；不得用碰撞行数反推创建数。
4. 不得用 `ETGM_REPLICA_*` 审计开关下的表现数字当验收（`src/EtgMultiplayerProjectiles.cs:1174-1203`，
   这些开关关掉物理/动画/渲染，只用于拆分归因）。

## 6. 候选修复路径（本轮不改，按证据触发；`task-7` 需 Lead 批准）

仅在 D 数据按 §5.3 命中对应签名时考虑；否则保持 #238 open，不“先改再找理由”。

- **P1（创建批次摊平/节奏）**：`src/EtgMultiplayerProjectiles.cs:1253-1258`。
  若证据 = C1 成立且 C2 显示“首帧一次创建 N 个/或长帧=创建帧”，最小改法是把**每帧创建上限**从“只看剩余预算”
  改为显式预算（例如同时限制条目数或把 estimate 下限抬高到实测中位），让批次在到达后的前几帧均匀摊开。
  风险：把单帧 450 ms 摊成多帧 >100 ms 可能更差，必须先有 C1/C2 数字。
- **P2（组件枚举分配）**：`src/EtgMultiplayerProjectiles.cs:1347-1354`。
  若证据 = C3 指向插件内创建路径且 heap 的 `CreateRemoteProjectile` 行 `liveHeapDeltaBytes` 稳定偏高，
  最小改法：按 prefab 缓存 `MonoBehaviour[]`（或复用池对象上一次的 disabled 列表，`Pooling.cs:48-59` 已有按
  projectile 的列表），避免每次创建重新 `GetComponentsInChildren` 分配。风险：prefab 实例化结构是否一致需断言。
- **P3（池路径确认/预热）**：`src/EtgMultiplayerProjectiles.cs:1275`。
  若证据 = E1 命中（每攻击都 `SpawnNew`），说明池没留住对象：最小改法是查 `TryReturnProjectileToPool` 的
  失败分支与 `CullDespawned` 行为（`PrefabPool.cs:157-204`），修回收路径而不是改渲染。风险：可能只是首次攻击。
- **P4（逐帧 visual 成本）**：`src/EtgMultiplayerProjectiles.cs:1413-1435`。
  若证据 = C3 指向插件内**逐帧**（而非创建帧）且与 live 数线性，最小改法是只在新快照/角度变化时写 sprite 字段
  （需要 `state` 记录上次写入值）。风险：漏写会破坏视觉一致性，需离线回归。
- **P5（收包侧）**：`src/EtgMultiplayerProjectiles.cs:979-1037`。
  若证据 = C3 指向 receive 相位且 `HandleProjectileSnapshot` 行高，最小改法是限制单帧处理的记录数/提前批量
  （已有 `PendingProjectilePolicy` 容量语义，但会改变首帧可见性）。风险：视觉延迟，不改出货。

**没有直接证据前不改任何一条。**本轮（`task-5`）的产出只是判据与候选。

## 7. 团队接口需求（测试侧，最小、不改产品源码）

> 以下不是“计划”，是 D 基线要满足 `task-6` “接收/创建/推迟逐条对齐”所缺的**具体接线**。
> 建议 owner：A（driver 文件）/B（入口与脚本），Lead 决定是否接受。

**2026-10-19 收窄（Lead 裁决）**：以下取代本节原 N1–N3。只做最小子集：不做 18 列 call 表、`PrefabPool` 逐调用、
Tick 全方法表、per-attack 分位；评审 observer 时**不得**因缺这些判不合格。C3 的 plugin/outside 分离用既有 FRAME-SPIKE。

**N1a per-id 事件（4 stage，必需）**：在 chaingunner instance 入口安装测试侧**只读** Harmony 探针（与
`tests/RealPlayProjectileCaseDiagnostics.cs:62-77,228-291` 同型，只改测试代码）：

| stage | patch 点 | 最少字段 |
|---|---|---|
| `source_created` | Host: `RegisterHostProjectile` postfix | worldId, frame, seconds |
| `snapshot_received` | Client: `HandleProjectileSnapshot` prefix | worldId, frame, seconds |
| `replica_created` | Client: `CreateRemoteProjectile` postfix，`__result==true` | worldId, frame, seconds |
| `replica_deferred` | 同一 postfix，`__result==false` | worldId, frame, seconds |

要求：worldId 唯一 join；同 (id,stage) 去重；容量/溢出计 lifecycleObservationDrops；缺方法必须 FAIL_HARNESS 不得静默降级。
（`snapshot_sent`、`remove_received` 本轮不采：C0 只用 `source_created`，C5 用 instance 事件 `replica_remove` 兜底。）

**B 落地命名与接线（2026-10-19 已实读 `tests/RealPlayProbe.cs`；第一次评审后已修 1/2/4）**：事件表
`chaingunner-create-events.tsv`（列 `id stage frame seconds attack`；stage=snapshot_received/replica_created/
replica_deferred/source_created）；帧表 `chaingunner-create-frames.tsv`（12 列：`frame deltaMs received created
deferred createReturnedFalse pending liveRemote liveHost createCallCount createElapsedMsSum createElapsedMsMax`；
11 列旧版兼容由 analyzer `hasCreateReturnedFalseColumn` 标记）。安装状态：required 点 = snapshot/create/
hostRegister(+id/pending 字段)，`FrameWorkGovernor/NoteCreateDeferred` 只进 optional（`RealPlayProbe.cs:2376-2440`）；
`ChainGunnerObserverInstalled` 只由 required 决定（`2610`）；`ChainGunnerObserverWrite` 在 installed=false 时
返回 -1 **不写表**（`2712-2723`，`ChainGunnerObserverFinishWrite` 幂等兜底 `2725-2739`）；状态行含
`failure/optionalFailure/frames/frameDrops/events/eventDrops/callbackErrors/overhead`（`2620-2638`）。
analyzer 以 evidence `createObserverInstalled` 为门（`tests/analyze_chaingunner_frames.py:369-372`），并对账
frame/event rows+drops（`436-443`、`479-487`）；boundary 写明 deferred 双语义、received 先于墓碑/校验、client
`events.attack=-1` 用冻结窗（`355-361`）。
驱动接线 `tests/RealPlayChainGunnerInstance.cs:861`(Reset)、`959,976,1005,1026`(SetAttack)、`2236-2258`(Write+status)，
字段已进 evidence：`createObserverInstalled/Points/DeferCountAvailable/FrameRows/FrameDrops/EventRows/EventDrops/Failure/Status/Overhead`（`2444-2464`）。

**N1b per-frame 聚合（必需）**：每帧一行（可并入 instance 帧表或单独 tsv），列：
`frame, deltaMs, received, created, deferred, createReturnedFalse, pending, liveRemote, liveHost, createCallCount,
createElapsedMsSum, createElapsedMsMax`（`createReturnedFalse` 为第一次评审后新增第 6 列；旧 11 列版由 analyzer 兼容标记）；
host 角色 liveRemote 为 0、liveHost 有值。`pending` 取 `pendingProjectiles.Count`、`liveRemote` 取
`remoteProjectileIds.Count`（反射只读计数）；`createCallCount/createElapsedMs*` 只包 `CreateRemoteProjectile` 调用
（只读计时，不改返回值）。每帧一次采样，开销声明为 “2 次 Stopwatch + 字典 Count”，随 N2 一并上报。

**N2 安装与开销声明（必需）**：输出一行 `CHAINGUNNER-OBSERVER installed=<bool> drops=<n> capacity=<n>
overhead=Stopwatch+reflection-counts`（或等价字段，字段名可不同但语义一致）；observer 不得 patch 产品逻辑、不得改参数/
返回值、不得在 ChainGunnerMode 外安装；drops 必须可复算。**不做 18 列 call 表。”

**N3 分析（必需，最小）**：每帧聚合与 frame-times 按 `frame` join；输出：
（a）双端帧分布 p50/p95/p99/max 与 >100 ms 计数（整体，可与攻击窗重叠标注）；
（b）每长帧一行：frame, deltaMs, nF, rF, dF, pending, createCallCount, createElapsedMsSum/Max, pluginFrame, verdict；
（c）`createsPerFrame` 与 `created`/`deferred`/`createReturnedFalse` 的一致性检查：正常路径
`created + createReturnedFalse == createCallCount`、`deferred ≤ createReturnedFalse`、`created + deferred ≤ createCallCount`；
`deferred` 与 `createReturnedFalse` 重叠（一次预算拒绝同时计入二者），**禁止**把 `created+deferred+createReturnedFalse`
相加再比 `createCallCount`（会多计）。帧列 `deferred` 只计 `NoteCreateDeferred(projectile)` 预算拒绝，事件 stage
`replica_deferred` 含模板未解析/半创建失败等全部 false，两者不等价。
分位口径=最近秩（与 `tests/analyze_projectile_creation.ps1:33-43` 一致）。**不做** per-attack 分位表（Lead 收窄）。

**N4 D 基线 evidence manifest（必需）**：`task-6` 的回执必须给每份原始文件的路径+SHA256+精确命令+全部 `ETGM_*` 开关+
productHash/fixtureHash/runId/role/drops；长帧列表要带 **frame 号**（不是只有秒）；FRAME-SPIKE 按 §5.2 R3 元组配对并报
matched/unmatched；`CHAINGUNNER-OBSERVER installed=false` 时必须显式写“收包帧/推迟帧无直接证据”，不能写通过。

## 8. 未覆盖与边界（如实）

- 本轮没跑游戏、没做任何性能判定；本文所有“可能开销”都是候选。
- 链锤球的 prefab 音频/粒子/trail 具体配置未核（只读了 `Projectile` 的通用分支）。
- `GunNutSpin1` 每发 bolas 的 2 `ball_trail` + 3 `link` 来自反编译源码；**spin 阶段 8 link + 1 ball**
  是 `task-2` 合同里的数字，本轮未在源码里逐条复核（不把它当前置条件）。
- case heap 观测的 `gcDelta` 只记 `GC.CollectionCount(0)`；能分大代 GC 的只有 `FRAME-SPIKE`/`frame-times` 的
  `gc1/gc2`（非 case 模式）；如果最终只跑 case 模式，C3 的大代分支无法判定，必须如实记未覆盖。
- **2026-10-19 Lead 收窄**：observer 只做 N1a（4 stage）+ N1b（每帧聚合）；18 列 call 表/`PrefabPool` 逐调用/
  Tick 全方法表/per-attack 分位**不采集**。因此 C3 只能判到 plugin/outside 两级（native materialize vs render/physics 未分离），
  C5 的回收逐调用只能候选；**不得以缺这些表判 observer 不合格或拒收 D 基线**。
- `perfSpawnPeakPerFrame`、`perfDangerSpawn*` 在产品 PERF/PROFILE 行里**没有上报字段**（`src/EtgMultiplayerProfiler.cs:311,1223-1228,741-757` 只写）；
  测试侧只有 `tests/FourPlayerStutterScenario.cs:2691,2719-2722` 那个 stutter 场景通过反射读取。本票 fixture 若不复用该场景，
  这两组读数拿不到，不能当现成输出使用。
- 工作区有他人 WIP；本文不修改任何不属于写域的文件。

## 9. 复核命令（示例，供 D/B 复算；本轮未执行任何原生命令）

客机帧表最长帧与 frame 号：

```powershell
# 只读；Build 输出目录按 D 实际路径替换
Import-Csv build/<run>/B/frame-times.tsv -Delimiter "`t" |
  Where-Object { [double]$_.deltaMs -gt 100 } |
  Sort-Object { [double]$_.deltaMs } -Descending |
  Select-Object -First 20 frame,deltaMs,gc0,gc1,gc2,heapBytes
```

事件表 join（若 N1 已接线；A=host、B=client 同一 run 目录）：

```powershell
$a = Import-Csv build/<run>/A/projectile-case-events.tsv -Delimiter "`t"
$b = Import-Csv build/<run>/B/projectile-case-events.tsv -Delimiter "`t"
# 每个 id：A 的 source_created，B 的 snapshot_received/replica_created/replica_deferred（本轮 observer 子集；不含 snapshot_sent）
```

既有 case 分析器（仅 case 模式可用，边界见 `tests/analyze_projectile_creation.ps1:202-207`）：

```powershell
pwsh -NoProfile -File tests/analyze_projectile_creation.ps1 -Run build/<case-run> -OutputPath build/<fresh>.json
```

---

**交付状态**：只读核查完成；未改产品/测试；未跑原生。下一步等 Lead 给 D 基线路径后按 §5.3 逐条核对，
命中可修路径才把“定位证据 + 最小补丁”发 Lead 申请 `task-7`。

## 10. 附录：C0–C6 可执行核对清单（D 基线读入；只读核对用）

> 用途：D 基线出来后，C 按本清单逐条在同一份 evidence 上核对；每条都要落到**文件:列 + 帧号/worldId + 原始数字**。
> 三条硬规则：缺文件/缺列 = NO-SAMPLE（不推断）；禁止时间窗/窗口聚合替代帧键；所有输入先用 N4 manifest 核身份。

### 10.1 输入约定（预期布局；B 实际命名不同则先登记映射再核对）

| 路径 | 内容 | 用途 |
|---|---|---|
| build/<run>/native/A/ | realplay.log、frame-times.tsv、projectile-instance-{frames,events}.tsv、chaingunner-create-events.tsv（N1a）、chaingunner-create-frames.tsv（N1b）、projectile-instance.json（含 createObserver* 字段） | A=host |
| build/<run>/native/B/ | 同上；client 侧 N1a 为 snapshot_received/replica_created/replica_deferred（source_created 只可能在 host 文件） | B=client |
| build/<run>/analysis/ | chaingunner-analysis.json / chaingunner-analysis.txt（N3；**无 per-attack 分位表**）、manifest.json（N4） | 复算入口 |
| manifest.json | 每份产物 路径+SHA256+bytes；命令+全部 ETGM_* 开关；runId/role/instanceId/productHash/fixtureHash/probe digest/drops | 身份闭合 |

- 通用 join 键：**worldId**；帧键：**frame**（跨端 frame 号不可比，跨端只用 seconds/顺序）；攻击键：**attack k**。
- 先在 A/result、B/result、analysis/manifest 三处核对 runId/productHash/fixtureHash 一致，再开始 C0。
- 若 N1a/N1b 未接线：C1/C2/C4/C6 记 NO-SAMPLE；C0/C3/C5 用降级版本并显式标注。
- N2 的 18 列 call 表本轮**不采集**：C3 的 SpawnNew/池借用分离、C5 回收逐调用只能候选，不得作为判据前提。
- observer 是否安装以 driver evidence `createObserverInstalled` 为准（= required 点全过；defer 缺失只降 deferCountAvailable，
  不翻转 installed）；installed=false 时 Write 不产生表（`RealPlayProbe.cs:2717`），analyzer 直接记 unavailable（`analyze:369-372`）；
  此时不得把“收包/推迟”写成已判定。
- **实际列语义（2026-10-19 实读 B 实现）**：`chaingunner-create-frames.tsv` 每帧一行；`pending/liveRemote/liveHost` 在
  LateUpdate 采样（= 该帧 Update 之后的值，能看“收包帧末上升/创建帧末下降”，看不到创建尝试瞬间）；
  `createCallCount/Sum/Max` 是 `CreateRemoteProjectile` 调用包络（含其内嵌套原生调用，非独占耗时）；帧列 `deferred`
  只计 governor `NoteCreateDeferred(projectile)` 预算拒绝；`createReturnedFalse`（12 列版第 6 列）= 该帧 `__result==false`
  的次数，与 `deferred` **重叠**（一次预算拒绝同时计入二者）。`chaingunner-create-events.tsv` 的 `replica_deferred` 计**全部**
  `__result==false`（含模板未解析/半创建失败），与帧列 `deferred` **不等价**；client 侧事件的 `attack` 列恒 -1
  （`SetAttack` 只在 host 攻击循环调用），C0 必须用 frame→attack 窗（evidence `attackWindows` 或 `chaingunner-frames.tsv`
  的 `seconds/attackOrdinal` 反推），不得把 -1 当丢失。
- **observer 有效性门（N4）**：先读 `projectile-instance.json` 的 `createObserverInstalled/createObserverPoints/
  createObserverDeferCountAvailable/createObserverFrameDrops/createObserverEventDrops/createObserverStatus`；installed=false 或
  deferCountAvailable=false 时对应判据降级/NO-SAMPLE，**不得用可能存在的空表判“无事件”**。
- **deltaMs 口径**：`chaingunner-create-frames.tsv.deltaMs` 与 frame-times.tsv 的 deltaMs 指向同一帧边界但采样点略后
  （LateUpdate 内不同位置）；C1 以 frame-times 为准，observer deltaMs 只作交叉（可容忍 sub-ms 差）。
- **received 口径**：`received` 计包内出现的 id（在产品 tombstone/校验闸之前）；“received 未 created”不能一律判丢失。

### 10.2 逐条判据

| 编号 | 输入（文件:列） | 命中 | 未命中 | 无样本/降级 |
|---|---|---|---|---|
| C0 攻击↔创建 | A/chaingunner-create-events.tsv: stage=source_created；B/chaingunner-create-events.tsv: replica_created（+instance events replica_appear 兜底）；frame→attack k 用 evidence `attackWindows` 或 `chaingunner-frames.tsv` 的 seconds/attackOrdinal（client 事件 attack 恒 -1，不得直接用） | 每个 k=1..N：S_k 非空；C_k ⊆ S_k；C_k 与“本攻击实测发射数”一致（bolas 每投掷 5 颗 = 2 ball_trail + 3 link；差额必须单列原因；attack=-1 事件单列不丢） | 任一 k 出现 C_k ⊄ S_k（客机自造）或 C_k 落在无攻击帧 | 缺 events 或缺 frame→attack 映射 → NO-SAMPLE |
| C1 长帧归属 | B/frame-times.tsv: frame,deltaMs>100；B/chaingunner-create-frames.tsv: frame/received/created/deferred/createReturnedFalse/createCallCount/createElapsedMsSum/Max（analysis 已把该帧行挂到 longFrames[].create，见 `tests/analyze_chaingunner_frames.py:413-416`）；B/chaingunner-create-events.tsv 提供 id 级 | 对每个长帧 F 输出一行：nF=created、rF=received、dF=帧列 deferred（预算拒绝）、createCallCount、createElapsedMsSum/Max=创建耗时上界；nF>0 且对应 id ∈ S_k → CREATE 型；events.frame 与帧表 frame 同域直接 join | nF=0 且 rF=0 且该帧无创建/收包计数 → 非本体（转 C3） | 缺 frame-times 或 observer 帧表 → NO-SAMPLE；installed=false → NO-SAMPLE |
| C2 推迟 | B/chaingunner-create-events.tsv: 同 id 的 snapshot_received 与 replica_created/replica_deferred；B/chaingunner-create-frames.tsv: pending/deferred/createReturnedFalse/createCallCount（帧列 deferred=预算拒绝）；产品 PERF 行 FRAMEBUDGET createProj/defer（仅方向） | 至少一个攻击内存在 received.frame < created.frame；且该帧 dF>0 或 pending 在创建帧前上升后下降；FRAMEBUDGET defer 增量方向一致；事件 replica_deferred 与帧列 deferred 的差额用 pending/created 配对解释（不得当相等互校） | 所有 id 均 received.frame==created.frame 且 dF 恒 0 且 pending 恒 0 | 无 replica_deferred 事件或 deferCountAvailable=false → NO-SAMPLE（只有“同帧创建”不能反证没有推迟） |
| C3 materialize vs 大代 GC | B/frame-times.tsv: gc0/gc1/gc2/heapBytes 逐帧差；realplay.log FRAME-SPIKE: ms,gc0,gc1,gc2,gcAllocDelta,pluginFrame,phasePeak；FRAME-SPIKE-CAPS: maxGeneration；per-frame 聚合: createElapsedMsSum/Max；产品 PROFILE combat-part=projectiles max/peakFrame | 每个长帧给 verdict：①GC 型 = gc1 或 gc2 增量>0（且 maxGeneration≥1）；②PLUGIN-CREATE = pluginFrame 或 createElapsedMsSum/Max 能解释该帧；③PLUGIN-OTHER = pluginFrame 高但创建行小；④OUTSIDE-PLUGIN = pluginFrame 小、unknownMax 接近长帧、gc1/gc2=0、gcAllocDelta 与平时同级（收窄 observer 下 native materialize/render/physics 未分离，只记“未分离”候选）；⑤DESCHED = cpuMs≈wallMs 且无 GC/无插件工作；⑥UNBOUND = 以上都不成立 | 长帧全部判不出且无可解释元组 → 记录“未分离”并列出缺的列 | maxGeneration=0（非分代）时 gc1/gc2 恒 0 **不构成**大代 GC 否证；缺 FRAME-SPIKE-CAPS → 该分支 NO-SAMPLE；若只有 case heap（无 gc1/gc2）→ GC 分支 NO-SAMPLE；**不得以缺 call 表判 observer 不合格** |
| C4 来源清楚 | A/chaingunner-create-events.tsv: source_created；B/chaingunner-create-events.tsv: snapshot_received,replica_created,replica_deferred；A/projectile-instance-events: world_registered；A/B 每帧 liveHost/liveRemote（snapshot_sent 本轮不采，不作为命中前提；received 是包内 id、在产品校验/墓碑闸之前） | sourceIdsWithoutReceipt=0；clientIdsWithoutSource=0；B 端 hostProjectileIds 恒空；created∉source=0；模板 DropTemplateMissing/DropOverflow 计数单列；每攻击 S_k 与主机登记数闭合；received>created 的 id 若在攻击窗内，需按“可能被产品墓碑/校验丢弃”分类，不判丢失 | 出现客机自造 id、或主机 id 无客机收包、或来源计数不闭合 | 缺 events → NO-SAMPLE；只有主机侧日志 → 只能写“上游成立，下游未证” |
| C5 回收 | B/chaingunner-create-events.tsv 无 remove stage（本轮不采）；用 B/projectile-instance-events: replica_remove（兜底）+ B/frame-times | 每个移除 id 有 frame；若该帧 >100 ms，标注“回收帧”并与创建帧归属分开（回收→池/销毁的逐调用闭合本轮不可得，仅候选） | 移除帧与创建帧在同一帧且无法区分批次（需 attack k 判定，否则记 UNBOUND） | 缺 remove 事件 → NO-SAMPLE（0.75 s 过期与真实移除必须分开）；逐调用回收证据本轮不可得（候选） |
| C6 每帧创建量/容量 | B/chaingunner-create-frames.tsv: created/deferred/createReturnedFalse/pending/liveRemote/createCallCount/createElapsedMsSum/Max；B/chaingunner-create-events.tsv 按 frame 计 created；FRAMEBUDGET createProj（窗口，仅交叉）；evidence createObserverFrameDrops/EventDrops | createsPerFrame 与帧表 created 一致；正常路径 `created+createReturnedFalse==createCallCount`、`deferred≤createReturnedFalse`、`created+deferred≤createCallCount`；**禁止**把 `created+deferred+createReturnedFalse` 相加比 callCount（deferred 与 false 重叠）；差额用事件 replica_deferred 解释；peak/frame ≪ 128（护栏）；pending peak ≤ 512；drops=0 或已解释；per-frame 与 FRAMEBUDGET 峰值方向一致 | 计数不闭合（事件丢失/容量截断/重复记录），或 pending 超 512 未报 | drops>0 且无原因 → 该 run 降级；缺帧表/installed=false → NO-SAMPLE |

### 10.3 每长帧输出模板（一行 CSV，供 Lead/D 复算）

runId,role,frame,deltaMs,gc0,gc1,gc2,heapBytes,attackK,received,created,deferred,createReturnedFalse,pending,createCallCount,createElapsedMsSum,createElapsedMsMax,pluginFrame,verdict,evidenceRef

- verdict 取值：CREATE / RECEIVE / DEFER-NO-CREATE / GC-MAJOR / PLUGIN-OTHER / OUTSIDE-PLUGIN / DESCHED / UNBOUND。
- evidenceRef 写“文件:行号或列值”，禁止只写“见日志”。
- createElapsedMs* 只作“创建耗时上界”；无 call 表时不得再拆 `SpawnNew`/池借用（本轮收窄）。
- attackK 由 frame→attack 窗导出（client 事件 attack 列恒 -1）；deferred 记帧列（预算拒绝），createReturnedFalse 记该帧 false 数，
  事件 replica_deferred 另记（三者不可相加后比 createCallCount）。
- 同一帧多个来源时必须列全（例如同时 GC-MAJOR 与 CREATE 占 <25% 的帧，verdict 仍记 GC-MAJOR 并在 evidenceRef 注明插件占比）。

### 10.4 四条票面验收与证据映射（本清单只负责 2/3/4 的下层证据）

| 验收 | 需要的数字 | 由谁给 |
|---|---|---|
| 1 副本位置/甩链动作跟随 | 客机副本 pos/clip 采样与主机对比（已有 presentation 采样链） | D/既有工具；本清单不重复 |
| 2 攻击期卡顿 | 双端 frame p50/p95/p99/max + >100 ms 计数（整体+每攻击窗），C1/C2/C3 归属 | N3 summary + C1–C3 |
| 3 客机链锤球来源 | C4 全闭合 | C4 |
| 4 独立小测试 | C6 + N4 身份（可独立选择、独立出结果） | C6 + N4 |

### 10.5 拒收条件（任一条出现即不得写“通过/已定位”）

1. 长帧只有秒级时间、没有 frame 号；2. 只有时间窗重合（±0.6/1.0/2.0 s）；3. 聚合值/窗口值当帧级；4. 父子 heap 行相加；
5. 用 gc0 单列断言大代 GC；6. maxGeneration=0 时用 gc1/gc2=0 否证 GC；7. 无 drops 计数的证据；8. 无输入身份/SHA256；
9. 客机自造 id 或 source/receipt 计数不闭合仍宣称“来源清楚”；10. N1a/N1b 未接线却宣称“收包→创建耗时/推迟已判定”；
11. 以缺少 18 列 call 表/`PrefabPool` 逐调用/per-attack 分位为由判 observer 不合格（超出 Lead 收窄范围）；
12. 收窄 observer 下把 OUTSIDE-PLUGIN 强行写成“native materialize 成立”（未分离）；
13. 在 `createObserverInstalled=false` 或 `createObserverDeferCountAvailable=false` 时，用可能存在的空/半表判“无收包/无推迟”；
14. 用 client 事件 `attack` 列（恒 -1）判事件丢失或未归属；
15. 把帧列 `deferred`（预算拒绝）与事件 stage `replica_deferred`（全部 false）当同一语义互校；
16. 把 `created+deferred+createReturnedFalse` 相加再与 `createCallCount` 比大小（deferred 与 false 重叠，会多计）。

**本附录与正文 §5.3 同义；冲突时以本附录的“命中/未命中/无样本”判法为准。**

---

**修订 2026-10-19（Lead 收窄，task-5 后续）**：observer 最小子集 = N1a 四 stage（source_created/snapshot_received/
replica_created/replica_deferred）+ N1b 每帧聚合（received/created/deferred/pending/liveRemote/createCallCount/
createElapsedMsSum/Max）+ install bool/drops/开销声明；**不做** 18 列 call 表、`PrefabPool` 逐调用、Tick 全方法表、
per-attack 分位。§5.1/§5.3/§7/§10 已同步降级；C3 以既有 FRAME-SPIKE（pluginFrame/pluginPeak/phasePeak/unknownMax/
maxGeneration）判 plugin/outside，native materialize 与 render/physics 不再分离。评审 observer 时以本节收窄范围为准。

**修订 2026-10-19（第二次，B 修 1/2/4 后复读）**：§7/§10 已同步 B 的实际 12 列帧表（第 6 列 `createReturnedFalse`）、
required/optional 安装语义、installed=false 不写表的 gate、analyzer 的 evidence 门与 rows/drops 对账；C6 的闭合式改为
`created+createReturnedFalse==createCallCount`、`deferred≤createReturnedFalse`，并明确禁止三项相加；
analyzer boundary 里 `created+deferred+createReturnedFalse<=createCallCount` 的写法不成立（预算拒绝同时计入 deferred 与
createReturnedFalse），已在本轮向 B 指出。

