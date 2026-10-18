# replicaBodyResyncs=3821 归因（2026-10-19）

范围：只读分析。文件未改动（本文件除外）。证据全部来自当前工作树 src/ 与 decompiled/，实跑证据来自
`build/gcpace-run5-20261019-0137/native/B/player.log`。

## 0. 一句话结论

`resync` 只有一个自增点（`src/EtgMultiplayerMod.cs:3865`）。它不是"失步告警"，而是
**"副本刚体位置只由 Reinitialize 对齐"这一设计的每帧工作量计账**：判据读取的是本帧刚写完的
`transform.position`，所以任何一帧位移 ≥ 0.5 px 的副本必然计一次，不存在"判为过期但实际没过期"的假阳性。
计数的**数值**不能靠修一个 bug 降下来；能降的是阈值（`src/EtgMultiplayerMod.cs:3945`）或每帧的调用成本（3863）。

## 1. 自增点：全仓库只有 1 处

`grep replicaBodyResyncs src/**.cs` 命中 3 行：声明、自增、打印。没有复位点（进程生命期累计）。

| file:line | 作用 |
| --- | --- |
| `src/EtgMultiplayerMod.cs:3943` | 声明 `private long replicaBodyResyncs, replicaForceUpdateCleared;` |
| `src/EtgMultiplayerMod.cs:3865` | **唯一自增** `else replicaBodyResyncs++;` |
| `src/EtgMultiplayerMod.cs:7223` | 打点 `.Append(":resync").Append(replicaBodyResyncs)...` |

同一次 `Reinitialize()` 的另一半计数在 3864（`replicaReinitializes`，本次跑 `reinit=70`）：
3821 / (3821+70) ≈ **98% 的 Reinitialize 调用属于"仅位置"这一支**。

进入该行的全部前置判据（按执行顺序，原文）：

| 行 | 判据原文 | 不满足时 |
| --- | --- | --- |
| 2797 / 2819-2820 | `else if (IsClient)` … `if (gm != null && !gm.IsLoadingLevel && !pendingStartSeen && followLoadTimer < 0f)` → `TickEnemyGhosts(dt);` | 整段不跑（只在客机的 Update，1423） |
| 3791 | `if (enemyStates.Count == 0) { TickReplicaBodyParts(); return; }` | 直接返回 |
| 3802 | `if (st.actor == null || st.actor.gameObject == null) { gone.Add(kv.Key); continue; }` | 跳过该副本 |
| 3804 | `if (Time.unscaledTime - lastSeen >= EnemySnapshotTimeout)` | 超时→停放或销毁 |
| 3813 | `if (st.lastPacket < -50f) continue; // no snapshot yet` | 跳过 |
| 3826 | `if (st.actor.specRigidbody != null && st.actor.specRigidbody.enabled)` | **整块跳过**（不计任何数） |
| 3854 | `bool collisionChanged = !st.collisionPrimed || st.collideWithOthers != st.hittable;` | 为真则走 3864 的 reinit 支，**不进 3865** |
| 3857-3858 | `bool bodyStale = Mathf.Abs(drawnAt.x - bodyAt.x) >= ReplicaBodyResyncEpsilon || Mathf.Abs(drawnAt.y - bodyAt.y) >= ReplicaBodyResyncEpsilon;` | 两支都为假则不调用 |
| 3859-3866 | `if (collisionChanged || bodyStale) { … body.Reinitialize(); if (collisionChanged) replicaReinitializes++; else replicaBodyResyncs++; }` | — |

未计入本计数、但同类的并行路径（供对照，不属于本题的 3821）：
`src/EtgMultiplayerReplicaParts.cs:237-238` 对每个 Boss 补件**每帧无条件** `Velocity = zero; Reinitialize();`。

## 2. 3821 / 一轮 换算

实跑依据：

| 项 | 值 | 指针 |
| --- | --- | --- |
| run 目录 | `build/gcpace-run5-20261019-0137` | — |
| 日志 | `build/gcpace-run5-20261019-0137/native/B/player.log`（B=客机，listen 18178） | 目标行 4799 / 4826 / 4862 |
| 进程启动 | `2026-10-19T01:35:05.84+08:00` | `native/B/launch.json` start |
| 日志最后写入 | `01:37:41.77` | 文件 mtime |
| 进程时长 | **155.9 s** | 上两行相减 |
| 累计帧数 | `frames=10523`（→ 平均 67.5 fps） | player.log:4798 `FRAME-STATS tag=B` |
| diag 周期 | 5 s（`LogInterval = 5`） | `native/B/BepInEx/config/com.local.etg.multiplayer.cfg:9` |
| 周期旁证 | 每窗口 `seq` +100（20 Hz）、`snap rx #` +50（`EnemySnapInterval = 0.1f`，`src/EtgMultiplayerMod.cs:144`） | player.log:4794/4799/4860 |
| 在驱副本数 | `enemy tick: driving` 59 → 27 | player.log:1572 … 4736（`src/EtgMultiplayerMod.cs:3793-3794`） |

换算：

| 口径 | 计算 | 结果 |
| --- | --- | --- |
| 整个 B 进程 | 3821 / 155.9 s | **24.5 次/秒** |
| 每渲染帧（同期） | 3821 / 10523 帧 | **0.36 次/帧** |
| 有敌人副本的区间 | 0（player.log:1447，seq=434）→ 3821（player.log:4725，seq=2104）= 83.5 s | **45.8 次/秒** |
| 每副本（该区间 27–59 个在驱） | 45.8 / 45 ≈ | **≈1.0 次/秒/副本**（区间 0.8–1.7） |
| 单窗口峰值 | player.log:3672→3885，Δ797 / 4.90 s | **162.7 次/秒** |
| 峰值每副本（该处 39–46 个） | 162.7 / 42 | **≈3.5–4.2 次/秒/副本** |
| 代码上限 | 每副本每帧至多 1 次（3865 在逐副本循环内且无内层循环） | 60–97 次/秒/副本 |

读数在 player.log:4725 之后 20 s 内保持 3821 不变（seq 2104→2502），说明计数只在该段战斗中增长。

## 3. 有没有"本可以避免却每帧为真"

| 怀疑 | 结论 | 代码依据 |
| --- | --- | --- |
| 判据用了本帧刚写完的坐标 | **是，结构性必然** | 3817-3825 先写 `transform.position`，3856 才 `Vector3 drawnAt = st.actor.transform.position;`；随后 3857-3858 比较 |
| 容差过小 | **是**（0.5 px），但已是最小可用值 | 3945 `private const float ReplicaBodyResyncEpsilon = 1f / 32f;`；1 unit = 16 px（`decompiled/Position.cs:41/80`）⇒ 1/32 unit = 0.5 px |
| 坐标精确相等比较 | **否（证伪）** | 没有浮点 ==；唯一的相等判断是 3854 的布尔 `st.collideWithOthers != st.hittable` |
| 帧序问题（物理每帧回写 m_position/transform） | **否（证伪），但因此判据恒真** | 3848 `body.Velocity = Vector2.zero;` + 3849-3853 清 `ForceAlwaysUpdate` ⇒ 引擎移动步短路 `decompiled/PhysicsEngine.cs:1263-1266`，回写 `transform.position` 的 1700/1706 不执行；`m_position` 只剩 `Reinitialize()` 一处赋值（`decompiled/SpeculativeRigidbody.cs:634`） |

结论：所谓"假阳性"不成立 —— 每帧位移 ≥ 0.5 px 的副本，其命中盒**确实**落后 0.5 px，必须对齐。
真正"可避免"的是**成本**：3863 走的是完整 `Reinitialize()`（写位置 + 重排 collider + `Register` + 大范围代理移动），
而 98% 的调用只需要"仅位置"那一半。

## 4. 最小改动点（建议，未改文件）

**A. 降计数（改阈值，1 行）**：`src/EtgMultiplayerMod.cs:3945`
`1f / 32f` → `1f / 16f`（1 px）。阈值只在 3857-3858 使用。
影响：本帧位移落在 [0.5 px, 1 px) 的帧不再计数 —— 对 30–60 px/s 的恒动副本几乎清零。
代价：命中盒允许落后到 1 px（当前 0.5 px）。因为 collider 位置本身按整像素取整
（`decompiled/Position.cs:63-74`、`SpeculativeRigidbody.cs:977-983`），这是"多差一个像素"，不是零风险。

**B. 降成本（不动计数，6 行）**：`src/EtgMultiplayerMod.cs:3859-3866` 拆两支，
位置支改用 `body.Position = new Position(drawnAt.x, drawnAt.y);`
—— 该 setter 就是 `m_position` + `UpdateColliderPositions()` + `PhysicsEngine.UpdatePosition()`
（`decompiled/SpeculativeRigidbody.cs:264-269`），与 `Reinitialize()`（627-642）只差一次
`PhysicsEngine.Register`（2436-2464，已注册时为 no-op）。如实说：**收益很小**，只是把语义拆清楚。

**C. 不改代码的现实口径**：Boss 补件路径（`src/EtgMultiplayerReplicaParts.cs:237-238`）本来就每帧无条件
`Reinitialize()` 且不计数，说明项目已按"每帧对齐可接受"实现；3821 应作为**性能读数**而非缺陷读数跟踪。

## 5. 会不会造成可见抖动

**证伪：这条路径不会。**

| 事实 | 依据 |
| --- | --- |
| `Reinitialize()` 不写 transform | `decompiled/SpeculativeRigidbody.cs:627-642` 只写 `m_position`、各 collider 位置、`Register`、`UpdatePosition` |
| 副本 transform 只有两个写点，都属插值 | `src/EtgMultiplayerMod.cs:3820`（落后 >8 units 时 snap）、`3824`（`Vector3.Lerp(cur, target, k)`）；全 src 中 `st.actor.transform.position =` 仅此两处 |
| 物理引擎不会把 transform 拽回旧点 | `decompiled/PhysicsEngine.cs:1263-1266`（零速且无 FAU ⇒ `TimeRemaining = 0`），回写在 1700/1706 |

即：resync 只改命中盒/宽相位代理，不改绘制位置；位置只由插值单调推进（`k = 1f - Mathf.Exp(-16f * dt)`，3796）。
**未验证**：每帧 `PhysicsEngine.UpdatePosition`（3238 的 `MoveProxy`）是否改变本端子弹对副本命中盒的判定结果 ——
本次没有对应读数，无法从代码判定。

## 6. 未验证 / 边界

- 3821 中"哪几个副本贡献了多少"：日志只给聚合值，**未验证**（需逐副本计数，本次未加）。
- 观测窗口内 `ghosts`（玩家幽灵）走另一条路径，不含此计数；本计数只覆盖敌人复制体（唯一自增点在 `TickEnemyGhosts`）。
- 本轮 B 端进程 155.9 s，配置的 progression 为 180 s（`launch.json` `-etgm-progression-seconds 180`），进程提前结束；不影响上述累计值的口径（计数器无复位）。
