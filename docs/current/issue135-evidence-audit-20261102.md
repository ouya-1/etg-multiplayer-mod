# #370 #135 死灵书：判据 1 有读数，判据 2 的时序证据在现存产物里不存在（2026-11-02 复核）

关联 [#370](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/370) 的 #135
（`book-bound` / AngryBook 四色，死亡：头盔脱落与碎片）。本文件**只做证据复核**，
不改产品、不改判据、不改阈值、不勾任何子项。

## 票面两条判据的参考点不同

#135 原文：

> 1. 主机…客机在**主机进入该相位后** 30 帧或 500ms 内对应 clip 名一致，frame 差不超过 2。
> 2. 主机**死亡相位触发 SpawnShardsOnDeath 的 shardClusters 碎片时**，客机在 30 帧或 500ms 内
>    可见同一碎片簇；数量与时序以票面资源卡为准。

- 判据 1 的参考点 = **进入死亡相位**（`OnPreDeath`）。
- 判据 2 的参考点 = **主机触发碎片**那一刻，不是 `OnPreDeath`。

`issue370-death-stage-20261031.md` 把两条都按 `OnPreDeath` 起算（该文件 `:42` 明确定义
「『进入该相位』= 主机那一具自己的 `OnPreDeath` 时标」），于是死灵书的 1141 ms 被算成判据 2 的延迟。
**其中 1125 ms 是它自己的原生 `die` 剪辑**（9 帧 @ 8 fps）——主机也要等这么久才触发碎片
（`SpawnShardsOnDeath` 是 `deathType=1`，在 `HealthHaver.FinalizeDeath` 触发）。
按票面原文，这段共同前置不属于「主机触发 → 客机可见」的延迟。

## 判据 1：有读数，成立

`native-370w` 的原始日志仍在（`build/goal-20261031/issue370-native/native-370w-{A,B}_realplay.log.gz`）。
死灵书 `216fd3dfb9da439d9bd7ba53e1c76462`：

| 端 | 行 | `tc` |
|---|---|---|
| 主机 | `ROSTER-KILL idx=7 … tc=647645359 dead=1` | 647645359 |
| 客机 | `ROSTER-ROOT-STATE … clip=die frameIndex=0 … tc=647645390` | 647645390 |

两端 `tc` 同源（`Environment.TickCount`），可直接相减：**31 ms**，帧差 **0**（第 0 帧对第 0 帧）。
判据 1 的门限是 30 帧 / 500 ms ⇒ 远在门限内。

客机侧 `die` 一路播到第 8 帧才 `animEnabled=0`（`tc=647646406`，距第 0 帧 1016 ms），
与 9 帧 @ 8 fps 的原生剪辑长度吻合——说明它播的是同一条原生剪辑，不是替身。

## 判据 2：时序证据不在现存产物里

`issue370-death-stage-20261031.md` 记的「碎片 tx / 客机 rx 137 / 137，配对时差 max 16 ms，
越 500 ms 门限 0」来自 `tests/analyze_enemy_death_drop_trace.py`，而该分析器**只读**
`[death-drop]` / `[shard]` 逐条日志。

这两类日志都由环境变量开关控制，默认关闭：

- `src/EtgMultiplayerEnemyDeathDrop.cs:52-72`：`ETGM_DEATH_DROP_TRACE=1` 才打 `[death-drop]`；
- `src/EtgMultiplayerEnemyShardFx.cs:92-107`：`ETGM_SHARD_TRACE=1` 才打 `[shard]`。

现存 6 个窗口（`native-370m/n/o/p/u/w` 的 A、B 两端）逐个数过：

```
370m A=0 B=0    370n A=0 B=0    370o A=0 B=0
370p A=0 B=0    370u A=0 B=0    370w A=0 B=0
```

**一条都没有。** 所以那 137/137 与 max 16 ms 的原始输入已经不在现存产物里，
按规则不能当作当前可复核的读数。

现存产物里能直接读到的碎片事实只有 `ROSTER-SHARD` 的**累计计数**（不含逐条时标）：

```
370w 主机：idx=4 AngryBook      bursts=0  sent=0  recv=0 replay=0 missing=0
          idx=5 AngryBook_Blue  bursts=9  sent=9  recv=0 replay=0 missing=0
          idx=6 AngryBook_Green bursts=19 sent=19 recv=0 replay=0 missing=0
          idx=7 Necronomicon    bursts=29 sent=29 recv=0 replay=0 missing=0
```

宿主侧有爆发、有发送；客机侧这一行不在客机进程打印（`grep ROSTER-SHARD` 在 B 端 0 条，
B 端共 5599 条 ROSTER 行），所以**计数层面的两端对照也不成立**。

## 结论（不勾，也不判失败）

- **判据 1**：有原始日志、同源 `tc`、31 ms / 帧差 0 —— **成立**。
- **判据 2**：票面要求的是「主机触发碎片 → 客机 500 ms 内可见」，这个时序在当前产物里
  **没有可复核的测量**。可能是量具没开（trace 环境变量），也可能是原窗口的日志已按清理规则退役。
  无论哪种，都**不能记为通过，也不能记为失败**——记为**缺证**。

因此 #135 维持不勾，但原因要改写成准确的这一条：**不是"死灵书 1141 ms 超时"**
（那是把原生剪辑算进了通道延迟），而是**判据 2 的时序量具在本轮可用证据里没有数据**。

## 下一步（要补什么）

一次开启 `ETGM_DEATH_DROP_TRACE=1` 与 `ETGM_SHARD_TRACE=1` 的 `roster-370-root.tsv` 窗口，
用 `analyze_enemy_death_drop_trace.py` 复算，按票面把**主机 `[shard] tx` 的本地时刻**与
**客机 `[shard] rx` 的本地时刻**相减（两端同机可用 `tc` 直接比），逐具给 `Δms`。
这样判据 2 才有可复核读数。

## 未使用 WINDOW

本条全部是同一窗口内的同源 `tc` 相减与累计计数直读，没有跨序号/跨时间窗口配对。
