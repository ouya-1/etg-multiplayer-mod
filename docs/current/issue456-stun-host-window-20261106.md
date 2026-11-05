# #456 R1 原生窗口：主机侧星环生成与退休已实测；客机进程帧冻结，客机侧未取到（2026-11-06）

关联 [#456](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/456)、
PR [#460](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/460)。

**结论先说：R1 只拿到主机侧一半，R2 没跑。票面仍是 2/4，不改。**

上一轮 `issue456-roster-gauge-20261106.md` 记的「roster 阶段没跑到」根因已查明，
**不是环境变量，也不是夹具**：是窗口选错模式。

## 一、上一轮为什么到不了 roster（已定案）

`tests/RealPlayFloorProgressionInstance.cs:2184` 的 roster 调用点只在这条路径里，
而这条路径由 `-FloorProgression` 打开。前三轮用的全是 `-FullRun`，它走
`tests/RealPlayFullRun.cs` 的 `FullRunCrossPits`，**根本不编译进那条协程**。
所以「`ROSTER-GATE` 0 行」不是环境变量没到，是那段代码从没被执行。

本轮用 `-FloorProgression -ProgressionFloors 2 -ProgressionSeconds 300` 重跑，
两端第一行就是：

```
A  68.49 ROSTER-GATE requested=1 path=...\roster-456-stun.tsv role=A
B  53.69 ROSTER-GATE requested=1 path=...\roster-456-stun.tsv role=B
```

环境变量、路径、角色全对。**「环境变量没传到」这个假设被证伪。**

同时修掉一个夹具缺陷：TSV 选项列多了一个制表符，`stun`/`dwell` 落在第 6 列而代码读第 5 列，
第一窗因此按默认 `dwell=9` 跑、一次 Stun 都没施加。修正后 `ROSTER-OPTIONS idx=0 dwell=14.0`、
`ROSTER-STUN result=applied duration=6.00` 都读到了。

## 二、拿到的读数（主机进程 A，窗口 `roster456-fp2`）

```
65.20 ROSTER-OPTIONS idx=0 dwell=14.0 ghost=0 ghosted=0 steps=0 nounseal=0
68.70 ROSTER-STUN idx=0 result=applied duration=6.00 tc=354055921
68.70 ROSTER-STUN-VFX who=host   idx=0 guid=ec8ea75b... state=up   at=175.94,24.06
68.70 ROSTER-STUN-VFX who=client id=60 guid=ec8ea75b... state=up   at=175.94,24.06
74.70 ROSTER-STUN-VFX who=host   idx=0 guid=ec8ea75b... state=down
74.70 ROSTER-STUN-VFX who=client id=60 guid=ec8ea75b... state=down
81.71 ROSTER end role=A entries=1 spawned=1 missing=0 killed=1 erased=0
```

`duration=6.00` 到 `state=down` 正好 6.00 秒，是原生 `UpdateStunVFX`
（`decompiled/BehaviorSpeculator.cs:361-372`）自己在计时结束时退的，夹具没碰计时器。

### 这两行 `who=` 各是什么

- `who=host`：主机自己那具 AIActor 的 `m_extantStunVFX`。
- `who=client`：**主机进程内产品副本表 `enemyStates` 里 id=60 那具副本**的同一字段。
  它不是客机进程。客机进程 B 的日志里 `ROSTER-STUN` **一行都没有**。

这一点很重要：它证明「主机侧把星环状态算进了副本」，**不证明客机看到了**。

## 三、客机侧为什么没取到

`B` 在 `53.69 ROSTER begin` 之后 0.1 秒就停止写日志，最后一帧 `frame=5154`。
runner 判：

```
REJECTED FRAME_HEARTBEAT_STALLED B heartbeatStale=90.2s frame=5154
         lastFrameSeconds=53.696 lastProbe="53.81 MUSIC-TRACE ... NotifyEnteredNewRoom"
```

客机进程在第 5154 帧冻结 90 秒。主机那侧 `A-enemy-roster-done.ok` 在 02:04:17 正常写出、
A 也正常走完 roster，所以**不是夹具在等一个永远不来的信号**。

冻结发生在 `NotifyEnteredNewRoom` 之后、roster 客机循环的第一帧里。这一轮**不能判断**是：
产品换房路径、roster 客机循环、还是别的进程问题。没有做定位，不猜。

## 四、这一轮能声称与不能声称的

**能**（主机侧，单一窗口）：
- 原生 `BehaviorSpeculator.Stun(6, true)` 在 GunNut 上真的生成了 `m_extantStunVFX`，
  位置 `175.94,24.06`。
- 主机进程内的产品副本（id=60）**在同一个采样点**处于 `state=up`、**同一坐标**。
- 计时到点后两端（主机实体与产品副本）同一采样点一起变 `state=down`，没有残留。

**不能**：
- R1 要求的「**两端**核同归属、数量、默认资源/循环、附着/高度及顶部位置」——
  客机进程一行读数都没有，**不成立**。
- R1 要求的「Gun539 未达 0.5 秒档**真实命中**」——本轮用的是直接调 `Stun(6, true)`，
  不是枪击命中，**不成立**。
- R2（计时结束/死亡/移除/换层/会话复位、客机本地命中对照）——本轮只覆盖了「计时结束」
  一个分支，且只在主机进程内，**不成立**。
- 星环的默认资源名、循环、附着高度——量具只读了字段存在性与位置，没读资源/循环/高度。

## 五、下一步

1. 先查客机进程在第 5154 帧冻结的原因（这是本轮唯一阻塞项）。`MUSIC-TRACE
   NotifyEnteredNewRoom` 是最后一条，从换房路径入手。
2. 冻结解决后重跑同一窗口，拿客机侧 `ROSTER-STUN-VFX`。
3. 再用 Gun539 真实命中替换直接调用 `Stun`，才够 R1 的「真实命中」那一条。

窗口产物 `build/roster456-fp2` 保留到冻结原因查明；`build/roster456-fp`（第一窗，TSV 未修正）
可删。候选 worktree `etgm-456-cand` 保留。
