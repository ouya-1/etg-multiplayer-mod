# #312 前置：客机弹丸副本受击回归夹具与引擎语义核查（2026-10-24）

## 范围与结论

本轮只做三件事：

1. 静态回答四个引擎语义问题；
2. 建立可重复的“敌方弹丸副本打到客机本地玩家”受击回归夹具；
3. 用**一个原生 A/B 窗口**记录 `projectileMs` / `projectileCalls` 基线，并判定当前副本受击是否成立。

**结论：当前客机副本受击成立。** 第 3 次原生窗口中，客机收到产品 `remoteProjectileIds` 的 4 个世界 id，`Projectile.HandleDamage` 记录到 `worldId=4` 的副本身份命中本地 `PlayerController`，本地 `HealthHaver` 从 1000 降到 3。`remoteHitEvents=1`、`damageObserved=true`。因此本轮**不进入产品实现**；后续应转向命中覆盖/精度/性能，而不是补一条“客机副本完全不能伤害玩家”的路径。

边界：未改 `src/`、未改产品行为、未改 `ETGM_REPLICA_VISUAL...`、未改碰撞/伤害/权限逻辑、未改正式角色配置；未改 #310/#311/#313 的结论。

## 一、静态四问

### Q1：客机副本的位置是怎么推进的？

**默认（非 visualOnly）副本不是写 transform 推进，而是由产品写 `SpeculativeRigidbody.Velocity`，再由 `PhysicsEngine.LateUpdate` 积分并写回 transform。**

- 产品在 `src/EtgMultiplayerProjectiles.cs:1285-1286` 写速度：

```csharp
projectile.specRigidbody.Velocity = IsFinite(nativeDelta) && nativeDelta > 0f
    ? (target - (Vector2)projectile.transform.position) / nativeDelta : Vector2.zero;
```

- `decompiled/PhysicsEngine.cs:1103` 的 `LateUpdate()` 是弹丸移动/碰撞循环；`1300-1304` 用 `Velocity` 算 `PixelsToMove`，`1447` 写 `transform.position`：

```csharp
specRigidbody.transform.position = specRigidbody.Position.GetPixelVector2().ToVector3ZUp(specRigidbody.transform.position.z);
```

- 只有 `visualOnlyReplicas` 分支在 `src/EtgMultiplayerProjectiles.cs:1248-1252` 直接写 `projectile.transform.position`，并跳过物理。
- **只写 transform 不会同步 `m_position`**：`SpeculativeRigidbody.Position` setter 在 `decompiled/SpeculativeRigidbody.cs:258-269` 才写 `m_position`；`Reinitialize()` 在 `634` 读取 `base.transform.position`。所以假设的“arm E 只写 transform”会把碰撞体/宽相位留在旧位置。

### Q2：`Projectile.Update` 里 `Velocity *= LocalTimeScale` 之后，命中是谁触发的？

**命中是 `PhysicsEngine.LateUpdate` 的碰撞循环触发的，不是 `Projectile.Update` 触发的。** 对普通副本，`Projectile.Update` 甚至被产品前缀整段跳过。

- `decompiled/Projectile.cs:1084` 确实有：

```csharp
base.specRigidbody.Velocity *= LocalTimeScale;
```

  但 `src/EtgMultiplayerProjectiles.cs:783-786` 的 `NetworkProjectileUpdate` 对 `remoteProjectileIds` 返回 `false`，即不执行基类 `Update`。
- 每帧顺序是：插件 `src/EtgMultiplayerMod.cs:1473` 的 `Update()` -> `1597` `TickProjectileSync` -> `src/EtgMultiplayerProjectiles.cs:1116` `TickRemoteProjectiles` -> `1285-1286` 写速度；随后 `PhysicsEngine.LateUpdate` 用该速度移动并触发 `OnRigidbodyCollision`（`decompiled/PhysicsEngine.cs:1525-1535`）。
- 因此当前副本的命中来源是“网络目标速度注入 + 物理扫掠”，不是 `Projectile.Update` 内部的 `Move()`、`LocalTimeScale` 或 `EnemyBulletSpeedMultiplier`（`Projectile.cs:1087`）。
- 副本创建时速度被清零（`src/EtgMultiplayerProjectiles.cs:1891`），但之后 `TickRemoteProjectiles` 每帧写入非零速度，所以速度不是恒为零。

### Q3：`Reinitialize` / `UpdateCollisionMask` 是否依赖 `Update` 先跑？

**不依赖。** 两者都不读 `Projectile.Update` 的副作用。

- `decompiled/Projectile.cs:1193-1255` 的 `UpdateCollisionMask()` 只读 `collidesWithProjectiles` / `collidesWithEnemies` / `collidesWithPlayer` / `Owner`，写 `PixelColliders[i].CollisionLayerCollidableOverride` / `CollisionLayerIgnoreOverride`；没有调用 `Update`。
- `decompiled/SpeculativeRigidbody.cs:627-642` 的 `Reinitialize()` 读 `base.transform.position` 写 `m_position.UnitPosition`，更新每个 collider 的 `Position`，再 `PhysicsEngine.Instance.Register(this)` 和 `PhysicsEngine.UpdatePosition(this)`。
- 副本创建路径在 `src/EtgMultiplayerProjectiles.cs:1839` 调 `projectile.Start()`、`1878` 调 `UpdateCollisionMask()`、`1883` 调 `Reinitialize()`；这三步都发生在 `TickRemoteProjectiles` 的物理步之前，不需要 `Projectile.Update`。
- `Projectile.Start()` 本身仍需要（`StaticReferenceManager.AddProjectile` 等初始化）；但 `Start()` 不是 `Update()`。

### Q4：跳过 `Projectile.Update` 后，哪些可见效果会缺失？

以下都是 `Projectile.Update` 内、普通副本不会执行的路径：

1. **电/诅咒火花尾迹**：`decompiled/Projectile.cs:1064` 调 `HandleSparks()`；实现在 `987-1006`，用 `GlobalSparksDoer.DoLinearParticleBurst` 画电/诅咒尾迹。跳过 `Update` 后没有这条尾迹。
2. **地面 goop 反应**：`Projectile.cs:1129-1132` 调 `HandleGoopChecks()`；实现在 `1157-1173`，对房间 `DeadlyDeadlyGoopManager.ProcessProjectile`，会点燃/通电/冻结 goop 并触发水洼电击音效。跳过 `Update` 后没有这些环境反应。
3. **出界 5 秒自销毁**：`Projectile.cs:1116-1123` 在 `CheckInBounds` 失败累计 5 秒后 `gameObject.SetActive(false)` + `SpawnManager.Despawn`。跳过 `Update` 后没有这个 5 秒自销毁；网络侧只在快照停止 0.75 秒后移除（`src/EtgMultiplayerProjectiles.cs:1203`），所以出界副本可能比原生更久地保留可见/可碰撞状态。
4. **`OnPostUpdate` / 自定义 `ModifyVelocity` / 射程自过期**：`Projectile.cs:1139-1142` 的 `OnPostUpdate`、`1145-1154` 的 `DoModifyVelocity`、`1067` 的 `HandleRange` 都不会在副本上跑。产品把副本 `baseData.range` 设为 10000（`src/EtgMultiplayerProjectiles.cs:1833`），所以射程自过期也不由原生 `Update` 负责。

本轮只静态列出；没有为这些可见效果另开产品改动。

## 二、夹具与注册

新增/修改的文件：

- `tests/RealPlayReplicaHitInstance.cs`：夹具驱动。
  - 主机解析真实 `EnemyDatabase` 的 `BulletKin`（GUID `01972dee89fc4404a5c408d50007dad5`，失败时按名字回退），生成 1 个真实 `AIActor`，用其真实 `AIBulletBank` 发 4 发真实弹丸：1 发从客机中心 `(-1,0)` 的近距离对照，3 发从 `(-3, y)`，`y in {-0.2,0,0.2}`，全部朝客机中心，`Speed=8`。
  - 客机把本地玩家放到房间中心 `+(4,0)`，只读记录 `Projectile.HandleDamage`，并用产品 `remoteProjectileIds` 识别副本身份；窗口结束比较真实 `HealthHaver.GetCurrentHealth()`。
  - 不改 `collidesWithPlayer`、`baseData.damage`、碰撞层或权限。
- `tests/projectile-instances/replica-hit-regression.json`：实例登记与验收条件（`issue_id=312`、`parent_issue_id=23`、`PRJ-ENEMY-REPLICA-HIT`）。
- `tests/RealPlayProjectileInstanceArena.cs`：新增 `ReplicaHitInstanceId` 与 admission。
- `tests/run_real_play_probe.ps1`：三处实例白名单、source manifest、compile manifest。
- `tests/RealPlayProbe.cs`：`ReplicaHitMode` 分派。
- `tests/RealPlayProjectileInstance.cs`：安装 `HandleDamage` 观察钩子。
- `tests/test_replica_hit_native.ps1`：单窗口 wrapper；选择 heavy 记录器、之一 `ETGM_FIXTURE_HEALTH=1000` + `ONESHOT=1`，只跑一次。
- `tests/test_replica_hit_receipt.ps1`：对已结束窗口做只读回执复核，避免 wrapper 与 verifier 两套判定漂移。
- `tests/test_replica_hit_options.ps1`：离线登记/边界检查，26 项。

## 三、原生窗口

### 启动次数

本轮共启动 3 次，满足“最多 3 次”；每次只开一个 A/B 窗口，未重试：

1. `build/issue312-native-20261024-0158`：`exit 1`。`REPLICA-HIT instrumentation FAILED MissingMethodException`——观察钩子用 `BindingFlags.NonPublic` 查找 public static 方法，是夹具 bug。未重试。
2. `build/issue312-native-20261024-0205`：`exit 1`，`FAIL_NO_REPLICA_HIT`。当时只有 3 发 `-3` 距离的弹丸，客机收到 3 个副本但没有命中；尚未加入近距离对照。
3. `build/issue312-native-20261024-0230`：`runner childExit=0`；A/B 的 `projectile-instance.json` 均 `validated=true, passed=true`。**本轮有效窗口。**

> 原始 `build/issue312-native-20261024-0230/native` 的运行时副本已按清理规则删除；保留的最小证据在
> `build/issue312-evidence-20261024/native/`。下面的原始路径是历史路径。

### 命中证据（第 3 次）

- 主机：`created=4`，`hostWorldIds=[1,2,3,4]`；敌 actor `BulletMan(Clone)`，bullet `8x8_enemy_projectile_dark`，`bulletDamage=0.5`，`bulletHitsPlayers=true`。
- 客机：`remoteWorldIds=[1,2,3,4]`，`expectedWorldIds=[1,2,3,4]`。
- 事件：`frame=2370`、`seconds=24.9356`、`worldId=4`、`replica=true`、`projectile=8x8_enemy_projectile_dark(Clone)004`、`owner=EtgmEnemy_0`。
- `remoteHitEvents=1`、`allHitEvents=1`、`damageObserved=true`；`healthBefore=1000.0`、`healthAfter=3.0`、`healthMinimum=3.0`。
- 未命中的 1-3 号仍以副本存在并移动；不能据此推断四发都应命中，也不能把“只有近距离对照命中”解释为伤害路径不存在。

**关于 1000 -> 3**：`ETGM_FIXTURE_HEALTH=1000` + `ONESHOT=1` 只用于让真实伤害 delta 可见；游戏在第一次受伤后把玩家生命钳回正常上限，因此 997 的差值不是弹丸伤害量。判据只用“事件存在 + 血量确实下降”，不用该差值反推伤害数值。正式角色配置未改。

### 记录器基线

两个 BepInEx `player.log` 都有：

```text
ALLOC-RECORDER role=host mode=heavy source=env raw=heavy heavy=enabled ... gapRing=1
ALLOC-RECORDER role=client mode=heavy source=env raw=heavy heavy=enabled ... gapRing=1
```

回执复核（`window-verdict.json` / `receipt-replay.txt`）：

- `projectileRowCount=12`（host 6、client 6）；
- `hostProjectileMsMax=0.0`，`clientProjectileMsMax=0.0`；
- `projectileCallsTotal=6`（host 存储行 2，client 存储行 4）；
- `gapCount=16`（A 9 行、B 7 行，含一行多个 GAP）；
- `ALLOC-SPIKE-SUMMARY stored=4`（每端 4 条），没有 per-frame projectile 直方图。

**未覆盖**：heavy 记录器只保留 top `ALLOC-SPIKE` 帧，`projectileMs` 的 p50/p90 不是总体分位数；本基线只记录“已存储行的最大值/调用总数”，标记 `UNCOVERED(no-per-frame-projectile-histogram)`。

### Wrapper 假失败与修正

原始 `case-result.json` 的 `status=FAIL_NATIVE`，原因是 wrapper 在 `A/realplay.log` 找 `ALLOC-RECORDER`；实际记录器回执在 BepInEx 的 `A/player.log`。这是**定位错误**，不是窗口失败。

已做：

- 修正 wrapper：把记录器回执和 `projectileMs`/`GAP` 行改为从 `A|B/player.log` 读取；
- 新增 `tests/test_replica_hit_receipt.ps1`，对同一窗口做只读复核，输出 `window-verdict.json`；
- 同一窗口复核结果：`REPLICA-HIT-RECEIPT PASS`，`health=1000->3`，`remoteHitEvents=1`。

修正后的 wrapper **没有再次原生启动**（避免第 4 次窗口）；下次原生入口会使用修正后的回执入口。

### 存档审计

原始 `case-result.json` 的 `saveAudit.failures` 为：

```text
FORMAL_SAVE_MISSING
SAVE_FILE_SET_CHANGED
FORMAL_SAVE_METADATA_CHANGED
```

明细只有 Unity Analytics 的 `ArchivedEvents` 轮转（4 个旧目录缺失、8 个新目录、3 个 Analytics 目录元数据变化）；`formalChanged=0`，没有正式存档槽文件内容变化。`formal-save-backup` 在清理时已删除；本记录保留审计摘要，不保留用户存档副本。该审计失败是 Unity Analytics 写入，不是产品改存档；但“备份/审计完全干净”未成立，后续入口应把 Analytics 纳入排除项。

## 四、离线门

| 门 | 结果 | 证据 |
| --- | --- | --- |
| 产品构建 | `BUILD-OK NOT-DEPLOYED`（此前） | `gates/product-hash.txt`：`3A77179C...97A0` |
| compile-only | `exit 0`，末行 `COMPILE-ONLY NOT-LAUNCHED` | `gates/compile-gate.txt` |
| 本夹具 options | `REPLICA-HIT-OPTIONS PASS checks=26`，`exit 0` | `gates/options.txt` |
| 旧 arena 合同 | `FAIL_CONTRACT checks=154 failed=3` | `gates/arena-old-summary.txt` |

旧 arena 的 3 个失败是 `run-real-plan-exit`、`runner-arena-wrong-instance-rejected`、`runner-arena-argument-gated`。其中后两项是**测试文本早于当前 runner 门形状**（`HEAD` 的 `run_real_play_probe.ps1:244` 已是扩展 whitelist），不是本轮 #312 引入；未改该无关合同。

## 五、未覆盖 / 限制

- `projectileMs` 只有 heavy 存储帧，没有总体 p50/p90；`projectileCalls` 也只是存储行合计，不是全量调用计数。
- 四发中只有近距离对照 `worldId=4` 命中；1-3 号未命中，原因未继续深挖（瞄准/玩家碰撞体偏移/高速穿透均未排除）。本轮只证明“至少一个真实副本身份可以触发本地伤害”。
- 没有做“关闭/移除 `Projectile.Update`”的对照臂；当前产品本来就对普通副本跳过 `Update`，本轮是基线观察，不是 arm E 改造。
- 没有做持续/多房间/多敌人压力；一只 `BulletKin`、四发、12 秒窗口。
- 没有重跑修正后的 wrapper；同一窗口的只读 verifier 已 PASS，原生入口修正留待下次。

## 六、判定

1. **当前客机副本受击成立**：有产品 `remoteProjectileIds` 身份、`HandleDamage` 事件、本地 `PlayerController`、真实 `HealthHaver` 下降四类证据。
2. **本轮不做产品实现**；不应以“客机副本无法伤害玩家”为前提推进 #312。
3. #312 保持 open；后续做命中覆盖率/精度/性能，或按新证据另开实现项。
4. 下一步若要继续，应先决定是否接受“近距离对照命中、远距离三发未命中”的覆盖率差异，再设计 arm E/性能对照；不要把本轮观察说成全部距离都通过。

## 七、清理

- 清理前 `build`：`60,502,296,372` 字节；本轮 `issue312-*` 临时输出：`627,646,759` 字节。
- 清理后 `build`：`59,874,654,677` 字节；删除 `627,646,759` 字节（13 个临时目录 + 2 个 helper 文件）。
- 保留：`build/issue312-evidence-20261024`（`113,818` 字节）、`build/EtgMultiplayerMod.dll`。
- 未触碰 `.codegraph`、正式插件、游戏资源、存档、正式角色配置；未部署产品 DLL。
- 证据包 `README.md` 与 `cleanup-plan.json` / `cleanup-result.json` 记录同一组数字。

## 八、关键文件

- 静态：`decompiled/Projectile.cs`、`decompiled/SpeculativeRigidbody.cs`、`decompiled/PhysicsEngine.cs`、`src/EtgMultiplayerProjectiles.cs`、`src/EtgMultiplayerMod.cs`
- 夹具：`tests/RealPlayReplicaHitInstance.cs`、`tests/projectile-instances/replica-hit-regression.json`、`tests/test_replica_hit_native.ps1`、`tests/test_replica_hit_receipt.ps1`、`tests/test_replica_hit_options.ps1`
- 证据：`build/issue312-evidence-20261024/native/window-verdict.json`、`.../native/receipt-replay.txt`、`.../gates/compile-gate.txt`、`.../gates/options.txt`
