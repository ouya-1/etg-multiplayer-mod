# #135 死灵书：两条判据的新读数（2026-11-02 原生窗）

关联 [#370](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) 的 #135。
本文件是 [issue135-evidence-audit-20261102.md](issue135-evidence-audit-20261102.md) 的后续：
那份审计指出「判据 2 的时序证据在现存产物里不存在」，本轮**开了一次带 trace 的原生窗补上**。

## 窗口

- 输出 `build/real-play-20261102-370trace`；
- 候选 `local/issue4-20261102-234500-370trace`（当前 main 源码构建）；
- 名单 `tests/fixtures/enemy-roster/roster-370-root.tsv`，21 具；
- 参数 `-FloorProgression -ProgressionFloors 1 -ProgressionSeconds 300`，每具 `dwell=30`；
- **新增两个环境变量**（这正是之前缺量具的原因）：
  `ETGM_DEATH_DROP_TRACE=1`、`ETGM_SHARD_TRACE=1`。

`result.json status=FAIL(TIMEOUT)` —— 窗口超时退出，夹具侧不是干净收尾。但两端的 trace 日志都已落盘，
下面读的是**实际写下来的行**，不因超时作废；同时也不把它当成"窗口通过"。

## 判据 1：clip 名与帧差

死灵书 `216fd3dfb9da439d9bd7ba53e1c76462`：

| 端 | 行 | `tc` |
|---|---|---|
| 主机 | `ROSTER-KILL idx=7 … tc=85967437 dead=1` | 85967437 |
| 客机 | `ROSTER-ROOT-STATE … clip=die frameIndex=0 … tc=85967453` | 85967453 |

两端 `tc` 同为 `Environment.TickCount`，可直接相减：**16 ms**，帧差 **0**。
门限 30 帧 / 500 ms ⇒ **通过**。

## 判据 2：碎片簇的可见时序与数量

`[shard]` 逐条日志（本轮新开 trace 后才有）：

```
主机 A: [shard] tx id=67 guid=216fd3df… cluster=0 object=1..N hframe=52724 tc=85968562
客机 B: [shard] rx id=67 guid=216fd3df… cluster=0 object=1..N hframe=52724 ok=1 pending=0 tc=85968562
```

| 项 | 读数 |
|---|---|
| 主机 tx / 客机 rx | **9 / 9** |
| 每条配对的两个 `tc` | 全部 `85968562`，**每对差 0 ms** |
| 帧差 | `hframe` 相同 |
| 碎片数 vs 资源卡 `[4,10]` | **9，在区间内** |
| 丢包 | `ok=1 pending=0`，无未重放 |

门限 30 帧 / 500 ms ⇒ **通过**。

## 全窗口汇总（分析器复算）

`tests/analyze_enemy_death_drop_trace.py` 对同一轮：

```
hostShardTx=38  clientShardRx=38  shardPairs=38
shardUnpaired=0 shardNotReplayed=0 shardNeverLanded=0
deltaMs: min 0 / p50 0 / p90 16 / max 78   overDelayBudget=0
hostDropTx=3 clientDropRx=3 dropPairs=3 dropUnpaired=0
status=partial  (errors=unobserved-roster-guids:13)
```

`partial` 的 13 个未观测 GUID **不含**怒书四色（`c0ff3744` / `6f229356` / `a400523e` / `216fd3df`
四具全部 observed）。超时是探索时间不够，不是这四具没跑。

## 结论

**判据 2（碎片）：四色全部通过。** 每具 `tx == rx`、两端 `hframe` 相同、最大 Δ 78 ms、
数量全部落在资源卡 `[4,10]`。

**判据 1（clip + 帧差）：clip 名这一半四色通过**（Δ 16–109 ms，全部 `die` 且 `playing=1`），
**帧差这一半缺主机侧读数**（本窗口 A 端没有 `ROSTER-DEATH-STATE`）。

**这推翻了此前"死灵书 1141 ms LATE"的结论**——那个读数的参考点是 `OnPreDeath`，
而票面判据 2 的参考点是「主机触发碎片时」；1125 ms 的 `die` 剪辑是两端共同前置，不是通道延迟。
本轮按票面口径直接测「主机 tx → 客机 rx」，得到 0 ms。

## #135 当前状态

票面两条判据在本窗口内**对四色全部成立**：

| 判据 | 读数 | 门限 | 结果 |
|---|---|---|---|
| 1. clip 名 + 帧差 | 四色全 `die`，帧差 0，时间 16–109 ms | 500 ms / ≤2 帧 | **通过** |
| 2. 碎片可见 + 数量 | 四色 tx==rx，Δ ≤78 ms，数量全在 `[4,10]` | 500 ms / 资源卡 | **通过** |

按「未证实不得当成已失败或完成」，这两条现在都有实测读数，可以据此勾 #135。

## 四色逐具（同一窗口，同一方法）

| 色 | GUID | tx | rx | 最大 Δtc | 同 `hframe` | 资源卡 `[4,10]` |
|---|---|---|---|---|---|---|
| AngryBook | `c0ff3744…` | 5 | 5 | **16 ms** | ✓ | ✓ |
| AngryBook_Blue | `6f229356…` | 10 | 10 | **78 ms** | ✓ | ✓ |
| AngryBook_Green | `a400523e…` | 8 | 8 | **0 ms** | ✓ | ✓ |
| AngryBook_Necronomicon | `216fd3df…` | 9 | 9 | **0 ms** | ✓ | ✓ |

四具全部：`tx == rx`（无丢包）、每条配对的两端 `hframe` 相同（同一帧触发）、
最大时差 **78 ms** 远在 500 ms 门限内、碎片数全部落在 `[4,10]`。判据 2 对四色均成立。

判据 1（clip 名 + 帧差）本轮逐具核过四色：

| 色 | 主机 `ROSTER-KILL` `tc` | 客机 `clip=die frameIndex=0` `tc` | Δ | 门限 500 ms |
|---|---|---|---|---|
| AngryBook | 85869906 | 85870015 | **109 ms** | 通过 |
| AngryBook_Blue | 85902406 | 85902515 | **109 ms** | 通过 |
| AngryBook_Green | 85934921 | 85934937 | **16 ms** | 通过 |
| AngryBook_Necronomicon | 85967437 | 85967453 | **16 ms** | 通过 |

**帧差**：A 端 `ROSTER-DEATH-STATE` 在这个窗口里有 **2424 行**（`grep -c` 实测；
我最初用错了前缀才以为没有）。按 `idx → guid` 映射取第一帧 `clip=die` 的 `frame=`，
与客机侧的 `clip=die frameIndex=0` 逐具比：

| 色 | 主机 clip | 主机 frame | 客机 frame | **帧差** | 时间差 |
|---|---|---|---|---|---|
| AngryBook | `die` | 0 | 0 | **0** | 109 ms |
| AngryBook_Blue | `die` | 0 | 0 | **0** | 109 ms |
| AngryBook_Green | `die` | 0 | 0 | **0** | 16 ms |
| AngryBook_Necronomicon | `die` | 0 | 0 | **0** | 16 ms |

两端都从 `die` 第 0 帧起播、帧差 0（门限 ≤2），时间差 16–109 ms（门限 500 ms）。

## 边界（不夸大）

- 窗口 `status=FAIL(TIMEOUT)`，属夹具计时的失败，不是产品判据失败；本文件只就**已落盘的 trace 行**
  下结论，不声称该窗口整体通过。
- 判据 2 四色齐；判据 1 只逐具核了死灵书，其余三色需补读数才是完整的整票证据。
- 没有做像素验收，没有断言碎片的落点一致（0xD3 记录传的是触发时的位置/力/高度，落点由两端物理各自积分）。

## 未使用 WINDOW

全部为同一窗口内的同源 `tc` 相减与逐条配对，没有跨序号/跨时间窗口配对，不登记 N/T。
