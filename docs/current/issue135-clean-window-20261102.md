# #135 怒书四色：干净窗口，两条判据全部通过，已勾（2026-11-02 / 裁定 11-03）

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

## 口径冲突的裁定：按票面自身条款 ⇒ 勾（2026-11-03）

上一轮把这个冲突挂起等裁定。按用户「自行判断、不必询问」的长期指令，本轮自行裁定并记录依据。

**结论：勾。** 理由按票面自身结构，不引入外部标准。

### 1. 票面的通过条款只有两条，都不点名子对象

`through`（`issue135.md:13-16`）逐条是：

| # | 原文要点 | 对象 |
|---|---|---|
| 1 | 客机在 30 帧/500 ms 内**对应 clip 名一致**，frame 差 ≤2 | 根身体剪辑 |
| 2 | 主机触发 `shardClusters` 时客机 500 ms 内可见同一碎片簇 | 碎片 |

**没有第三条子对象条款。**「只验收：…独立子对象…」是这一族每张票共用的抬头行；
真正可判定的是这两条编号条款。旁证：#149（Mimic）因为该族**确有**绑定子件
（`GunHandController` × 2 + `shadow`），被单独加了第 3 条子对象条款并写明
「共 0 个独立子动画」「子物体相位不能用根身体 0x10 代替」；#135 / #205 / #212
结构相同、都只有两条（见该三张票正文的编号条款）。

### 2. 失败条款点的是 0x10 报文，本轮没用它

「用根身体 0x10 记录代替子物体相位」中的 `0x10` 是 `MsgEnemySnap`
（`src/EtgMultiplayerMod.cs:68`，每具 16 B 的位置/翻转/可见/clip/frame/seq 快照记录）。
本轮判据 1 读的是 `ROSTER-DEATH-STATE` / `ROSTER-ROOT-STATE`——两端**各自进程内**
直接读 `actor.spriteAnimator` 的 `CurrentClip` / `CurrentFrame`
（`tests/RealPlayEnemyRoster.cs:948`），是实时读数，不是报文回放。两者是不同的东西。

### 3. 该族本就没有子对象可测，故子对象层是 N/A，而 N/A 不阻断关闭

资源清单四色全部「独立子对象：无已绑定独立子对象」；本轮独立复核
`enemy-presentation-discovery-20261016-resources.json` 的 `hierarchy`：四具都只有
**一条根路径**（`AngryBook` / `_Blue` / `_Green` / `_Necronomicon`），没有任何子节点。
票面「不阻断关闭」条款明列 `N/A`。

另一种读法（「只验收子对象 ⇒ 本族无对象 ⇒ 永远不可关」）与票面同一条
「这些未证实不能用来拒绝关闭」直接冲突，故不采用。

### 4. 与已勾同类票的口径一致

#205 / #212 在结构相同的票面上已勾：它们判据 1 走的是原生无死亡剪辑（N/A），
判据 2 用碎片读数。#135 的判据 1 **有实测**（78/62/16/63 ms、帧差 0），
证据强于那两张已勾票，不构成放宽。

## 判据 2 的资源卡范围已复算（补齐上一轮的空档）

上一轮 `analysis.json` 的 `perGuid.*.cardRange` 是 `null`，因为那次分析没传 `--cards`。
本轮补跑：

```
python -I tests/analyze_enemy_death_drop_trace.py build/real-play-20261102-135four \
  --roster tests/fixtures/enemy-roster/roster-135-angrybook4.tsv \
  --cards build/goal-20261030/370-shard-cards.json
⇒ 四色 cardRange 全部 [4, 10]；status=passed；unobserved=[]；errors=[]
```

卡片本身 `minFromCluster=4 / maxFromCluster=10`（`build/goal-20261030/370-shard-cards.json`），
四色碎片数 8 / 8 / 6 / 10 全部落在区间内——这一条现在有分析器回执，不再是文档手工断言。

### `ok=1` 的含义（独立核验留下的残余疑问，这里闭合）

核验问「`ok=1` 是不是只说明计数成功、不说明可见」。读 `ReplayShardRecord`
（`src/EtgMultiplayerEnemyShardFx.cs:475-492`）：`ok=1` 只在
`SpawnManager.SpawnDebris(template.gameObject, position, ...)` 返回非空、
`GetComponent<DebrisObject>()` 非空、且 `debris.Trigger(force, height, angular)` **执行之后**才成立。
也就是客机场景里真的实例化了同 prefab 的碎片对象并让它开始飞——与骨屑那条用的是同一把尺子。
它**不**等于像素验收（本文件开头已声明不做像素验收）。

## 未使用 WINDOW

全部为同一窗口内的同源 `tc` 相减与逐条配对（`shardPairs=32` 一一对应），
没有跨序号/跨时间窗口配对，不登记 N/T。
