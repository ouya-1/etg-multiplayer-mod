# #77 客机侧 R2/R3 红的根因：主机不再广播 Boss 帧（2026-11-02）

## 结论先说

`build/real-play-20261102-bulletking-r13` 与 `-r14` 两轮原生窗，客机 `client.introSeen` /
`client.introReleased` 在 R2/R3 都红。**不是夹具读到了被 `ClearBossState()` 清空的 `bossFrames`**
——那是上一轮的猜测，本轮用只读计数器证伪了。

真实链条：**主机的 `BroadcastBossState` 在 R1 结束后再没有为任何 Boss 生成过一帧**。
客机侧收到的 10Hz 包一直是空帧表，所以 `bossFrames` 一直为空，`TickBossSync` 的 `loop` 冻结。

## 证据（全部来自 r13/r14 两端 player 日志，不推算）

主机 `[diag]` 的 `bossRx=` 行：

| 时刻 | `introMat`（主机已发通用入场素材帧数） | `sendCand`（`BroadcastBossState` 遍历条目数） | `sendNoBar` |
|---|---|---|---|
| 22:20:05.0 | 1 | 4 | 2 |
| 22:20:10.0 | 45 | 92 | 46 |
| 22:20:15.0 | **73（封顶）** | 164 | 90 |
| 22:21:05.1 | 73 | **571（此后完全不再增长）** | 497 |
| 22:22:00+ | 73 | 571 | 497 |

- `introMat` 停在 73：R1 的子弹王一共被广播了 73 帧（`flags=29`、`sprite=93`），之后**再没有第二个 Boss 进入帧组装**。
- `sendCand` 从 0 涨到 571 后冻结：`BroadcastBossState` 在这 65 秒里被正常调用（0.1s 一次），
  但遍历到的条目数不再变化。
- `sendNoBar` 增量恒等于 `sendCand` 增量（4→92 涨 88，noBar 2→46 涨 44；不是严格 1:1，因为 R1 期间
  子弹王与侍从同时在表里）：**每一次遍历都撞在 `!actor.healthHaver.HasHealthBar` 上**。
- `sendDead:0` 全程为 0：不是死亡过滤。

客机 `[diag]` 的对应读数（同一轮）：

| 时刻 | `acc` | `loop` |
|---|---|---|
| 22:20:32 | 40 | 0 |
| 22:20:47 | 173 | **510（此后冻结）** |
| 22:21:05 | 304 | 510 |
| 22:22:00+ | 1600+ | **510** |

`acc` 一直以 10Hz 上涨 ⇒ 主机的包在到；`loop` 冻结 ⇒ `bossFrames` 一直为空。

## 被证伪的旧假设

上一轮 `docs/current/PROJECT_STATUS.md` 写的是：

> 客机侧 R1 已全绿，R2/R3 仍红：探针读会被 `ClearBossState` 清空的 `bossFrames`，产品清表是正确行为

**这条被证伪。** 若只是探针读表时机问题，客机 `bossFrames` 在 R2/R3 的入场期间应该有帧、
`loop` 应该上涨。实测 `loop` 从 R1 结束（22:20:47）起就没有再动过。`ClearBossState()` 清表只能解释
**某一刻**读到空，解释不了**整段 R2/R3 一次都没涨**。

## 缺口的准确形状

R2 里主机确实 Spawn 了新的子弹王，并给它分配了新的 wire id=2：

```
22:20:53.510 ENEMY-HEALTH key=2 host=950 local=950 max=950 src=spawn
22:20:53.528 boss children mapped id=2 guid=ffca09398635467da3b1f4a54bcfda80 count=1 valid=True
```

`TickEnemyHealth` 和 `BroadcastBossChildren` 都遍历同一个 `enemyStates`、都能看到 id=2，
**只有 `BroadcastBossState` 看不到**。它的过滤是六条串联：

```csharp
if (actor == null || actor.healthHaver == null || !actor.healthHaver.HasHealthBar
    || actor.healthHaver.IsDead || actor.ParentRoom == null || actor.sprite == null) continue;
```

`sendDead:0` 排除了死亡分支，`sendNoActor/NoHealth/NoRoom/NoSprite` 全为 0，
唯一有数的是 `sendNoBar`。所以 id=2 的那一具在 `BroadcastBossState` 眼里
`healthHaver.bossHealthBar` 不是 Boss 血条类型。

R1 的同一 prefab（`ffca09398635467da3b1f4a54bcfda80`）通过了（`introMat` 涨到 73），
所以这不是 prefab 静态配置的问题，而是**第二具的 `bossHealthBar` 在运行时与第一具不同**。

## 这归谁

- 夹具侧：`BossPresentationCleanupHost()`（`tests/RealPlayBossPresentationBulletKing.cs:1578-1601`）
  在每轮末尾 `Destroy` 掉上一轮的国王与侍从，但**没有**把它们的 `EnemyState` 从 `enemyStates` 移除；
  产品靠自己的 `IsDead`/`actor==null` 剪枝收尾。R2 的 `AIActor.Spawn` 走的是 `AIActorDummy.realPrefab`
  或 prefab 本身——需要确认第二具拿到的 `HealthHaver` 是否真的带上了 `bossHealthBar`。
- 产品侧：`BroadcastBossState` 的 `HasHealthBar` 判据本身没有错（原生 `HealthHaver.cs:304`），
  但「只有带血条的才是 Boss」这个前提**在客机重放链里不成立**——R2 的 id=2 明明被
  `BroadcastBossChildren` 和 `TickEnemyHealth` 当成有效 Boss 实体对待。

## R2/R3 的子弹王从未通过血条判据（r15 用 `sendPass` 定位）

r15（`build/real-play-20261102-bulletking-r15`，候选 `local/issue4-20261102-222500-332sendpass`）
新增 `sendPass`（通过全部六条过滤、真正进入帧组装的条目数）。读数：

| 时刻 | `cand` | `noBar` | `pass` |
|---|---|---|---|
| 22:25:40 | 146 | 73 | **73** |
| 22:25:45 | 191 | 117 | **74（此后整窗冻结）** |
| 22:28:05 | 613 | 539 | 74 |
| 22:29:40 | 646 | 572 | 74 |

R2 的子弹王在 **22:28:00.912** 生成（`ENEMY-HEALTH key=4 host=950 max=950 src=spawn`）。
从那一刻到窗口结束的 100 秒里，`pass` 一直是 74，`cand` 与 `noBar` 的增量**完全相等**
（572→646 涨 74，498→572 涨 74）——那一具一次都没有漏过血条判据。

所以结论是确定的：**R2/R3 重新 Spawn 的子弹王，在 `BroadcastBossState` 眼里
`HealthHaver.HasHealthBar == false`。** 不是探针读表时机，不是包丢失，不是客机侧问题。

`HealthHaver.bossHealthBar` 在原生里没有任何运行时写点（`grep -rn "bossHealthBar =" decompiled/`
只命中测试夹具），它只是 prefab 上的序列化字段 ⇒ 需要下一轮窗口直接读那一具的实际枚举值。

## r16 直接读枚举值：子弹王根本没进那个循环

r16（`build/real-play-20261102-bulletking-r16`，候选 `local/issue4-20261102-224500-332nobar`）
在每个 id 首次被血条判据挡下时打一条 `BOSS-SEND-NOBAR`（带原生 `bossHealthBar` 枚举值）。
整窗只打出 **3 条**，全部是侍从：

```
22:31:44.671 BOSS-SEND-NOBAR id=1 bar=None guid=b5e699a0abb94666bda567ab23bd91c4 boss=你反应真慢
22:32:33.920 BOSS-SEND-NOBAR id=3 bar=None guid=b5e699a0abb94666bda567ab23bd91c4 boss=你反应真慢
22:34:13.988 BOSS-SEND-NOBAR id=5 bar=None guid=b5e699a0abb94666bda567ab23bd91c4 boss=你反应真慢
```

**没有一条是子弹王**（guid `ffca09398635467da3b1f4a54bcfda80`）。它既没有通过过滤，
也没有在血条判据被挡下——它**没有出现在 `BroadcastBossState` 的遍历里**。

对照同一轮 `TickEnemyHealth` 的读数：

```
22:32:33.887 ENEMY-HEALTH key=3 host=1    local=1    max=1000 src=spawn
22:32:33.887 ENEMY-HEALTH key=2 host=0    local=0    max=950  src=spawn   ← 子弹王，生成即死
22:34:14.020 ENEMY-HEALTH key=5 host=1    local=1    max=1000 src=spawn
```

R2 的子弹王确实被登记进了 `enemyStates`（`TickEnemyHealth` 读得到），但**首次被看到时血量已经是 0**
（`host=0 max=950`）。`hostPruned` 整窗恒为 0，说明它没有被剪枝移出。

两个函数读同一张 `enemyStates`，结论却不一致：`TickEnemyHealth` 看得到，
`BroadcastBossState` 的遍历计数（`dCand` 与 `dNoBar` 每个间隔都相等、且恰为侍从那一个条目）
说明它在那个循环里一次都没被枚举到。

## 已确定的事实与未确定的机制

**已确定**（三轮原生窗一致的读数）：

1. 主机的 `BroadcastBossState` 在 R1 之后再也没有为子弹王生成任何一帧（`sendPass` 冻在 74）。
2. 客机的 `bossFrames` 在 R2/R3 因此一直为空（`loop` 冻在 510，`acc` 持续以 10Hz 上涨）。
3. `client.introSeen` / `client.introReleased` 在 R2/R3 红是这个事实的直接后果。
4. R1 主机侧全绿（`passed=True checks=29`，连续 6 轮）。

**未确定**（下一轮修的目标）：为什么 R2 的子弹王在 `BroadcastBossState` 的枚举里不出现。
两个候选解释都需要一次带 id 列表的窗口来区分：

- **A**：它被 `TickEnemySync` 的某条路径在本帧稍后移除，早于 `BroadcastBossState`；
- **B**：它 Enter 的是另一条表（例如作为 `BossChildren`/侍从之外的实体走别的注册路径）。

`BOSS-SEND-NOBAR` 已经把 A 排除了一半——被移除的条目不会被 `TickEnemyHealth` 的 `src=spawn` 首读看到，
除非两者在同一帧内的先后恰好如此。下一轮应把 `BroadcastBossState` 遍历到的**全部 id**
（不只是被挡下的）打一次，即可分辨。

## r17 用 `BOSS-SEND-SET` 钉死机制：R2/R3 的子弹王生成后几毫秒就死了

r17（`build/real-play-20261102-bulletking-r17`，候选 `local/issue4-20261102-230000-332sendset`）
在 `enemyStates` 的 id 集合每次变化时打一条 `BOSS-SEND-SET`，带每具的原生 `bossHealthBar` /
`IsDead` / guid / 名字。整窗 8 条，说明表内容变过 8 次：

```
22:42:49.926 n=2  id=0:bar=MainBar/dead=0/guid=ffca…80/子弹王   id=1:bar=None/dead=0/侍从
22:42:58.354 n=1  id=1:bar=None/dead=0/侍从                      ← R1 国王死亡，被移出
22:43:38.497 n=0                                                  ← 侍从也死，表空
22:43:38.613 n=1  id=3:bar=None/dead=0/侍从                      ← R2 侍从生成
22:43:47.476 n=0                                                  ← R2 侍从死
22:45:18.649 n=2  id=4:bar=MainBar/dead=0/子弹王  id=5:bar=None/dead=0/侍从   ← R3
22:45:18.749 n=1  id=5:bar=None/dead=0/侍从                      ← R3 国王 100ms 后就没
22:45:27.667 n=0
```

**关键：R2 的子弹王（应该是 id=2）从来没有单独成为过一条 `BOSS-SEND-SET`。**
它只在 22:43:38.530 被 `TickEnemyHealth` 采到一次（`key=2 host=950 max=950`），
18 毫秒后（22:43:38.548）就 `STATS-DEATH … participant=00000000000000000000000000000000`。
表在 22:43:38.497 还是空的，到 .613 时已经只剩侍从——中间那段它进来又出去了。

**空 participant** 是判据：这个死亡没有归属玩家（`totalCredited=False`），
与 R1 里带 `participant=…0001 totalCredited=True` 的正常击杀形成对照。
即：它死在**没有归属的伤害源**上，而不是夹具的 `ApplyDamage`。

R3 更直接——同一具进来时 `BOSS-SEND-SET` 记的是 `bar=MainBar/dead=0`（健康、有 Boss 血条），
100 毫秒后就不在了；`ENEMY-HEALTH key=4` 首次被采时已经是 `host=0`。

## 死因：上一轮原生死亡秀的爆炸 VFX 还在场上

R2 与 R3 的 Spawn 都紧跟着一条 `boss music host ended stops=N` + `STATS-ROOM-DEATH`：

| 轮 | 生成 | 同刻的 Boss 音乐结束 | 间隔 |
|---|---|---|---|
| R2 | 22:43:38.530 | 22:43:38.548 | **18 ms** |
| R3 | 22:45:18.649 | 22:45:18.649 | **0 ms** |

`BulletKingDeathController` 的死亡秀要跑 19.4 秒并生成 15 个爆炸 VFX 实例；夹具的
`BossPresentationCleanupHost()` 只销毁它自己记账的 `bossPresentationLightObjects` /
`SpawnObjects` / `ThroneObjects` 与国王/侍从本体，**不含原生死亡秀自己实例化的爆炸 VFX**。
那些 VFX 在下一轮 Spawn 时仍在场内，把新生成的子弹王打死了。

## 因此

- 这**不是产品缺陷**：主机侧 `BroadcastBossState` 的六条过滤（含 `HasHealthBar`）在 r17 里
  全部工作正常，R3 那一具被正确识别为 `bar=MainBar/dead=0`。
- 客户端的 `loop` 冻结是「主机没有可播的 Boss」的直接后果，不是它自己读错了表。
- 夹具的修法是轮次之间等原生死亡秀的 VFX 真正清空，而不是只看自己记账的那些物体。

## r18：残留判据无效，死因改判

r18 在 `BossPresentationCleanupHost()` 之后加了一段等待（`BossPresentationNativeBossResidue`：
`GameManager.IsBossIntro` 或场上还有存活的敌方 Boss 就继续等，上限 8 s）。**整窗一条
`BOSSINTRO-RESIDUE` 都没打**，`BOSS-SEND-SET` 的 8 条与 r17 完全同形——说明判据在
R2/R3 Spawn 前就已经返回 0，上一轮确实清干净了。**残留假说不成立，已撤回**。

同一轮提供了更硬的新读数（`[主机的 Damage credit]`，不是推断）：

| 轮 | 伤害事件 | 结果 |
|---|---|---|
| R1 | `events=1 amount=1 fatal=False` → `events=2 amount=950 fatal=True` | 正常：1 点给侍从，950 点杀国王 |
| R2 | **只有** `events=3 amount=1 fatal=True` | 没有任何 950 点伤害 |
| R3 | **只有** `events=4 amount=1 fatal=True` | 没有任何 950 点伤害 |

`BossPresentationKillKing()` 是每 0.5 s 打 `Mathf.Max(1, GetCurrentHealth())`，若它真的打到国王，
一定会留下一条 `amount≈950`。**R2/R3 的国王不是夹具打死的**——它们在夹具的击杀协程跑去打
那 950 点之前就已经是死的了（R2 的国王在伤害账 `events=3` 之前 8 秒就已 `STATS-DEATH`）。

同时确认 `GetCurrentHealth()` 直接返回 `currentHealth` 字段（`decompiled/HealthHaver.cs:356-359`），
所以 `ENEMY-HEALTH key=2 host=950` 那次读到的确实是满血，它不是"出生即死"。

**结论**：R2/R3 的国王在「Spawn 成功、入场触发、17 ms 后」这个窗口里死于**不是本夹具伤害链**
的某条路径。本轮没有把那条路径定死，把它作为夹具侧开放问题如实记录，不冒充已解决。

## 本轮没有再往下推的原因

已连续 4 轮（r14–r18）把范围收窄到「R2/R3 的国王在入场刚开始的十几毫秒内死亡」，但每轮新增的
只读计数都只排除了一个候选（不是包丢失、不是探针读表时机、不是血条过滤、不是上一轮残留）。
剩下要分辨的是 `GenericIntroDoer.TriggerSequence` 与 `BulletKingIntroDoer` 在这 17 ms 里对
`healthHaver` 做了什么——那需要给这两个原生类的 `OnPreDeath` / `Die` 加钩子读调用栈，
是另一次带完整前置设计的窗口，不在本轮继续追加。

## 未使用 WINDOW

全部读数是同一窗口内按时刻排序的日志事件，没有跨序号/跨时间窗口配对。
