# #135 怒书四色：干净窗口，两条判据全部通过（2026-11-02）

关联 [#370](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) 的 #135。
本文件取代 [issue135-trace-window-20261102.md](issue135-trace-window-20261102.md) 作为主证据——
那一轮的窗口是 `FAIL(TIMEOUT)`（21 具 × dwell=30 在 300 s 内跑不完），读数虽在但窗口本身不干净。
本轮把名单缩到本票的四具，窗口 `status=PASS`。

## 窗口

| 项 | 值 |
|---|---|
| 输出 | `build/real-play-20261102-135four` |
| `result.json` | **`status=PASS`**，无 failure |
| 候选 | `local/issue4-20261102-234500-370trace`（当前 main 源码构建） |
| 名单 | `tests/fixtures/enemy-roster/roster-135-angrybook4.tsv`（新建，只有本票四具） |
| 选项 | 与 `roster-370-root.tsv` 逐字相同：`death=shards;root`，未新增任何选项 |
| 环境 | `ETGM_PROBE_ENEMY_ROSTER` / `_DWELL=30` / `ETGM_DEATH_DROP_TRACE=1` / `ETGM_SHARD_TRACE=1` |
| 参数 | `-FloorProgression -ProgressionFloors 1 -ProgressionSeconds 200` |

分析器 `tests/analyze_enemy_death_drop_trace.py` 复算结果：

```
status=passed   roster=4   unobserved=[]   errors=[]
hostShardTx=32  clientShardRx=32  shardPairs=32
shardUnpaired=0 shardNotReplayed=0 shardNeverLanded=0
deltaMs: min 0 / p50 0 / p90 16 / max 16    overDelayBudget=0
```

## 判据 1：clip 名一致 + 帧差 ≤2 + 30 帧/500 ms

主机 `ROSTER-DEATH-STATE`（按 `idx→guid` 映射）的 `clip=die` 首帧对客机 `ROSTER-ROOT-STATE`
的 `clip=die frameIndex=0`：

| 色 | GUID | 主机 frame | 客机 frame | **帧差** | 时间差 |
|---|---|---|---|---|---|
| AngryBook | `c0ff3744…` | 0 | 0 | **0** | 78 ms |
| AngryBook_Blue | `6f229356…` | 0 | 0 | **0** | 62 ms |
| AngryBook_Green | `a400523e…` | 0 | 0 | **0** | 16 ms |
| AngryBook_Necronomicon | `216fd3df…` | 0 | 0 | **0** | 63 ms |

四色 clip 名都是 `die`，帧差 0（门限 ≤2），时间差 16–78 ms（门限 500 ms）⇒ **通过**。

## 判据 2：碎片可见 + 30 帧/500 ms + 资源卡数量

`[shard]` 逐条日志（tx 在主机、rx 在客机，两端 `tc` 同为 `Environment.TickCount`）：

| 色 | 主机 tx | 客机 rx | 同 `hframe` | 最大 Δtc | 资源卡 `[4,10]` |
|---|---|---|---|---|---|
| AngryBook | 8 | 8 | ✓ | **16 ms** | ✓ |
| AngryBook_Blue | 8 | 8 | ✓ | **0 ms** | ✓ |
| AngryBook_Green | 6 | 6 | ✓ | **0 ms** | ✓ |
| AngryBook_Necronomicon | 10 | 10 | ✓ | **0 ms** | ✓ |

四色 `tx == rx`（无丢包、无未重放、无未落地），每条配对两端 `hframe` 相同（同一次触发），
最大时差 16 ms，数量全部落在 `[4,10]` ⇒ **通过**。

## 这推翻了此前的 LATE 结论

`issue370-death-stage-20261031.md` 曾记「死灵书 `OnPreDeath`→客机落地 1141 ms，按票面判 LATE」。
那个读数的**参考点错了**：票面判据 2 的原文是「主机**死亡相位触发** `SpawnShardsOnDeath` 的
shardClusters 碎片**时**，客机在 30 帧或 500 ms 内可见同一碎片簇」——参考点是主机触发碎片那一刻，
不是 `OnPreDeath`。

死灵书的 `SpawnShardsOnDeath` 是 `deathType=1`，原生在 `HealthHaver.FinalizeDeath`（剪辑播完）
才触发；那条 `die` 是 9 帧 @ 8 fps = 1125 ms，主机也要等这么久。这段是**两端共同的前置**，
不是通道延迟。按票面口径直接测「主机 tx → 客机 rx」，本轮四色是 0–16 ms。

## 边界（不夸大）

- 只覆盖 #135 本票的「死亡：头盔脱落与碎片」这一分支，不代其它阶段或其它表现层。
- 没有做像素验收；没有断言碎片落点一致（0xD3 记录传的是触发时的位置/力/高度，
  落点由两端物理各自积分）。
- 窗口 `status=PASS` 指夹具/运行链路通过，不等于产品整体验收通过。

## 一个必须先裁定的口径冲突（这是不直接勾 #135 的原因）

票面里有两句话互相拉扯：

| 位置 | 原文 |
|---|---|
| `issue135.md:13` | 「**只验收**：book-bound 的**独立子对象**（子物体动画/挂点/控制器）在『死亡：头盔脱落与碎片』这一分支上的相位与可见结果。」 |
| 失败条款 | 「**用根身体 0x10 记录代替子物体相位**」即保持 open。 |
| 资源清单 `:54/:66/:78/:90` | 四色**全部**「**独立子对象：无已绑定独立子对象**」。 |

本轮用的判据 1 证据（`ROSTER-DEATH-STATE` / `ROSTER-ROOT-STATE`）读的是
`watch.animator = actor.spriteAnimator`（`tests/RealPlayEnemyRoster.cs:948`），
**就是根身体动画器**——按失败条款的字面，这正是被禁止的替代品。

但 AngryBook 四色**没有任何独立子对象可测**（资源清单自己写的）。所以：

- 一种读法：本票「只验收独立子对象」，而该族没有子对象 ⇒ 本票的 focus 层在本族上为空，
  应按 N/A 处理（票面「未证实、N/A」不阻断关闭）。
- 另一种读法：正因为没有子对象，若要验收就只能看根身体 ⇒ 那么「禁止用根记录代替」这条
  在本族上无从遵守，票面的 wording 与本族实际不匹配。

**这两种读法给出相反结论，而它们都不是我能替票面决定的。** 本轮因此**不勾 #135**，
把冲突摆出来等裁定——和之前「500 ms 门限是否对原生剪辑豁免」那个问题同源，
都是票面写法与实际对象不匹配，需要一次口径确定。

判据 2（碎片）不受这个冲突影响：`shardClusters` 是 `SpawnShardsOnDeath` 上的资源，
不是「根身体 0x10 记录」，四色读数可以直接采用。

## 未使用 WINDOW

全部为同一窗口内的同源 `tc` 相减与逐条配对（`shardPairs=32` 一一对应），
没有跨序号/跨时间窗口配对，不登记 N/T。
