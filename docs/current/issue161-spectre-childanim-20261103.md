# #161 Spectre 子动画：原生双端窗实测，判据 2 未达标（2026-11-03）

## 结论

**#161 不勾。** 判据 2 要求「客机播放同一子物体 clip、frame 差不超过 2」，
本轮严格同 `seq` 配对实测**最大帧差 5**，有 4 处超出。判据 1 与 clip 名这一半成立。

## 窗口

| 项 | 值 |
|---|---|
| 输出 | `build/goal-20261103-i161` |
| 入口 | `tests/run_real_play_probe.ps1 -LaunchGame -UserAuthorizedLive -SaveProtectionWaived -FloorProgression -ProgressionFloors 1 -ProgressionSeconds 200` |
| 名单 | `tests/fixtures/enemy-roster/roster-161-spectre.tsv`（本票单具，`dwell=40`） |
| 环境 | `ETGM_ENEMY_CHILD_TRACE=1`（默认关闭的只读逐条日志） |
| 同机 | Direct / seed 892748981 / HP100 诊断 |

`ROSTER begin role=A entries=1 dwell=40.0` →
`ROSTER-SPAWN idx=0 guid=56f5a0f2… label=161:Spectre`。

## 槽位表与票面点名一致

主机侧产品自己打出：

```
[enemy-child] table guid=56f5a0f2 slots=2 excluded=- paths=Spectre%20Copy#0|Spectre%20Copy#1
[enemy-child] ent id=60 guid=56f5a0f2 slots=2
```

票面判据 2 点名的两组 `Spectre/Spectre Copy`（各带 `tk2dSpriteAnimator` + `AIAnimator`）
正是这两个槽位；产品按 `name[ordinal]` 正确区分了同名兄弟，没有把它们并成一个。

## 判据 2 的读数（`tools/enemy_child_analyze.py`）

```
| issue | name    | guid     | id | slot | path            | clips | switches | missed | delay max | frame diff max | <=2      | mismatch | verdict |
| 161   | Spectre | 56f5a0f2 | 60 | 0    | Spectre%20Copy#0 | 6     | 10       | -      | 32        | 12             | 965/966  | 0        | FAIL    |
| 161   | Spectre | 56f5a0f2 | 60 | 1    | Spectre%20Copy#1 | 5     | 10       | -      | 32        | 12             | 965/966  | 0        | FAIL    |
```

**成立的部分：**

- `switches=10`、`missed=[]`——10 次 clip 切换全部被客机观测到，一次没漏。
- `delayMs` median **0**、p95 32、max **32**——切换延迟远在 500 ms 门限内。
- `mismatch=0`——每一处比对 clip 名都一致。
- 实际出现的 clip：`die`、`idle_front_left`、`idle_front_right`、`teleport_in_attack`、`teleport_out`，
  全是 Spectre 自己的原生剪辑。

**不成立的部分：** `frameDiff.max = 12`，门限 ≤2。

## 严格同 seq 复核（不依赖分析器的对齐算法）

按产品自己的 `seq`（主机全局单调计数，客机逐槽位只收更新的一条）直接配对 `obs` 行的
`clip` + `frame`：

```
paired seq: 422   host-only: 6   client-only: 3
same clip but frame>2: 4

  seq 1067  host ('idle_front_left', 5)   client ('idle_front_left', 0)
  seq 1145  host ('idle_front_left', 5)   client ('idle_front_left', 0)
  seq 2159  host ('idle_front_right', 0)  client ('idle_front_right', 5)
  seq 2165  host ('idle_front_right', 0)  client ('idle_front_right', 5)
```

四处**都是循环剪辑 `idle_front_*` 上的相位差 5 帧**，clip 名正确。
非循环的 `teleport_in_attack` / `teleport_out` / `die` 全部逐 seq 一致。

`host-only: 6 / client-only: 3` 是采样间隔（`obsIntervalMs=47`）造成的单边观测，
不是丢包：客机 `rx` 记录数（34）与主机 `tx`（46）的差同样来自采样点位置，
分析器的 `missed=[]` 已经说明没有任何一次切换被漏掉。

## 为什么这不是夹具问题

- 产品自己打出槽位表与实体登记（`slots=2`、`ent id=60`），Spectre 确实被生成、被联网。
- 客机确实收到了记录（`rx` 34 条）并应用了（`rxResults: play=22 / hold=12`）。
- 同一个窗口里 `GunNut_Chain`（#159）的两个槽位是 `PAIRED`、`frameDiff.max=0`，
  说明量具本身在该窗口内正常工作。

## 机制（一句话）

产品对子动画器的相位纠偏是**限流**的：`EnemyChildTrace` 注释写明
「相位差到 2 帧才 `SetFrame` 纠偏（限流）」，其余让副本自己的动画器按本帧率走
（`src/EtgMultiplayerEnemyChildAnimator.cs` 头注释）。循环剪辑在两次纠偏之间
可以漂到 5 帧。这是设计使然，但票面判据 2 要的是 **frame 差 ≤2**，所以按票面**不达标**。

## 下一步（要改才可能达标）

不是改夹具、不是改阈值。要么把纠偏门槛从「差 2 帧」收紧到「差 1 帧」并去掉限流，
要么在循环剪辑的回绕点做一次强制对齐。两者都改产品行为，需要先明确代价
（每帧 `SetFrame` 的开销、以及和 #369 已收口口径的关系），本轮**不动**。

## 未使用 WINDOW

同 `seq` 直读配对（422 对），没有跨序号/跨时间窗口的近似匹配，不登记 N/T。
