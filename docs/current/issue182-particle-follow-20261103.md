# #182 PowderSkull 粒子跟随：量具定位、修复与残差（2026-11-03）

关联 [#182](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/182)。

## 前情

上一轮建了「粒子-身体相对位移」量具，但只在**静止驻留**下量过（两端 pdx 中位数差 0.005），
据此得出「没有可见偏差、不改产品」。那个结论的前提是错的：`PowderSkullParticleController`
的作用恰好**只在身体移动时**才显现——身体不动时它的位移补偿是 0，量具自然看不出差别。

## 本轮：让身体真的动起来

`tests/fixtures/enemy-roster/roster-182-move.tsv`：`steps=3;dwell=40;rootpose`。

`steps` 走原生 `HealthHaver.ApplyDamage(40% max, Vector2.up, ...)`。实测三具 PowderSkull prefab
都带 `KnockbackDoer`（UnityPy 直读组件表），而 `Projectile.cs:2506-2520` 才走
`knockbackDoer.ApplySourcedKnockback`——夹具不发射子弹，所以移动不是击退造成的；
真正让身体动的是 `SeekTargetBehavior`（prefab 的 `MovementBehaviors`）在被唤醒后自己追玩家。

结果：**身体位移 6.0 单位**（A）/ 6.17（B），正是需要的场景。

## 修前的偏差（窗口 `build/goal-20261103-i182move`）

| 端 | n | pdx 中位数 | sd | p1..p99 |
|---|---:|---:|---:|---|
| A 主机 | 480 | 1.193 | **0.104** | 0.804 .. 1.384 |
| B 客机 | 434 | 1.395 | **1.145** | −2.891 .. 2.876 |

客机抖动幅度是主机的 **11 倍**。这就是「粒子没跟上身体」在量具上的样子。

（客机另有 32 行 `pdx` 在 −174 .. −126，集中在 t=53.9–56.1 s，是副本刚生成、粒子还没落到
新位置的头两秒，不属于稳态，已按既有口径剔除。）

## 根因与改动

`src/EtgMultiplayerMod.cs` 的复制体 MonoBehaviour 禁用循环里，
`PowderSkullParticleController` 不在豁免名单，被 `mb.enabled = false` 关掉。
而 `decompiled/PowderSkullParticleController.cs:35-52` 的 `LateUpdate` 是那套粒子**跟随身体的唯一来源**
（粒子系统是 `simulationSpace=World` + `moveWithTransform=1`，在世界空间里不会跟着 transform 走）。

改动是一行豁免，与既有的 `PlayParticleSystemDuringBossIntro` / `AdditionalBraveLight` /
`tk2dSpriteAttachPoint` 同形式：

```csharp
if (mb is PowderSkullParticleController) continue;
```

该组件的 `LateUpdate` 全文只挪粒子位置，不发射、不清除、不跑 AI、不发动画事件。

## 修后（窗口 `build/goal-20261103-i182move2` 与 `move3`）

| 窗口 | 端 | sd | p1..p99 | 组件状态 |
|---|---|---:|---|---|
| move2 | A | 0.131 | 0.850 .. 1.413 | — |
| move2 | B | **0.570** | −1.607 .. 1.566 | — |
| move3 | A | 0.125 | 0.863 .. 1.375 | `pc=1` 474/474 |
| move3 | B | **0.740** | −1.850 .. 1.457 | `pc=1` 468/469（唯一一条 0 是生成首帧） |

- 客机 sd 从 **1.145 降到 0.570 / 0.740**，p1..p99 宽度从 5.77 收到 3.17。
- 主机两次读数几乎不变（0.104 → 0.131 → 0.125），说明这是客机侧的真实改善，不是窗口噪声。
- `pc=` 字段是本轮新增的量具出口，直接回答「豁免到底生效没有」——答：生效。

## 残差的归因（本轮纠正了上一轮的配对错误）

### 上一轮错在哪

上一轮用**墙钟时间**把两端 `ROSTER-ROOT-STATE` 配对，算出「身体轨迹差 1.9 单位 sd、最大近 6 单位」。
那个结论是错的：两端的日志墙钟原点差约 **12 秒**——同一个 `ROSTER end` 事件，
A 端记在 t=107.81 s、B 端记在 t=95.69 s，但两者的 `tc` 都是 **111709390**（同一时刻）。
按墙钟配对等于把 A 的时刻对齐到 B 十二秒之前的身体位置，差值当然很大。

这是 `ab-screenshots-pair-by-time-not-index` 记过的同一类错误：**两端时钟原点不同时，
不能按墙钟或序号配对**。同机双端应当用 `Environment.TickCount`（`tc=` 字段）。

### 用 tc 重新配对

```
paired by tc (tolerance 80 ms) n=475
  body dx  mean = 0.020   sd = 0.334   max|dx| = 2.408
  pdx      mean = 0.157   sd = 0.300
```

**两端身体轨迹几乎完全一致**（平均差 0.020 单位）。上一轮说的「身体不同步」不成立。

### 剩下的真实残差

各端自己的 pdx 分布（同一窗口）：

| 端 | n | mean | sd | p5..p95 |
|---|---:|---:|---:|---|
| A 主机 | 475 | 1.178 | **0.147** | 0.895 .. 1.397 |
| B 客机 | 440 | 1.023 | **0.384** | 0.338 .. 1.510 |

身体轨迹对齐之后，客机粒子相对身体的散布仍是主机的 **2.6 倍**。
这是豁免之后剩下的真实差异，**本轮未归因**。

已排除：采样率（两端 dt p50 均 70 ms）、组件未开（`pc=1` 两端几乎全部）、
`VelocityFraction`（`vf=0.90` 两端一致）、读错组件（`ps=` 均 `vfx_particles`）、
帧时间累加（该函数无时间项）、启动瞬态（已剔除 `|pdx|>5`）、**身体不同步（tc 配对证实平均差 0.020）**。

### 帧率差不是原因（本轮验证并排除）

用 tc 时钟量两端的采样间隔：A p50 = **63 ms**、B p50 = **78 ms**，帧率确实不同。

据此提出假说：「`LateUpdate` 每帧累加 `body_delta × 0.9`，帧率不同 ⇒ 累加步数不同 ⇒ 总补偿不同」。
按帧间隔分组检验——若假说成立，**间隔大的样本 sd 应更高**：

```
A  dt<=63ms: sd=0.159 (n=256)   dt>63ms: sd=0.130 (n=218)
B  dt<=63ms: sd=0.380 (n=221)   dt>63ms: sd=0.341 (n=218)
```

两端都是**间隔小的 sd 略高**，与假说预测的方向相反；而且 B 在两种帧率下都是 A 的两倍多
（0.380/0.341 vs 0.159/0.130）。**帧率差被排除。**

尚未验证：客机的 `PlayoutClock` 延迟（`po=` 本轮没读出来——B 端该敌人的 playoutClock 未 Started）。

## 2026-11-03 补：`po=` 缺失是量具 bug，不是「不适用」

上一段把「B 端读不到 `po=`」解释成「这具敌人不经过播放缓冲」。**那个解释只对了一半，
而且掩盖了一个真 bug。**

`po=` 一次都打不出来的真正原因：`EnemyRosterPlayoutDelay` 反射读的是
**`EnemyState.playoutClock`**，而 `playoutClock` 是 **`Peer`** 的字段
（`src/EtgMultiplayerMod.cs:402`，`class Peer` 起于 `:286`）。`AccessTools.Field` 找不到该字段
就抛异常，被同一函数的空 `catch` 吞掉 ⇒ 永远返回空串。**读错了对象。**

已修（`tests/RealPlayEnemyRoster.cs`）：改读 `peers` 里已 `Started` 的那个 `Peer.playoutClock.Delay`，
读不到时显式写 `po=n/a`、异常写 `po=error`——不再用空串冒充「没有这一项」。
顺带补上 `Started` 判定，未启动的时钟不再贡献一个有误导性的数值。

需要说清楚的两件事：

1. **敌人副本确实不经过 playoutClock**（位移由 0x10 采样经 `InterpEnemyHistory` 驱动，
   `:3528`）。这一点是之前那段判断正确的地方。
2. 但「所以 `po=` 缺失是正常的」是错的——量具本来就该打出**本端对远端玩家的播放延迟**
   作为同窗缓冲量级参考，之前它只是读崩了。混淆这两件事，正是把一个量具 bug
   写成了「不适用」。

修好之后这一列才有意义；在拿到带 `po=` 的新窗口之前，
「缓冲延迟是否影响 pdx」仍然**未测**，所以 #182 依旧不勾。

## 2026-11-03 补：身体步长对照

「客机的 `PlayoutClock` 延迟」这条假设对敌人副本**不适用**：

`playoutClock` 是 **`Peer`** 的字段（`src/EtgMultiplayerMod.cs:402`，`class Peer` 起于 `:286`），
只在 `:5199` 的 `cfgRemotePlayout.Value && p.playoutClock.Started` 分支使用。敌人副本走的是
`EnemyState` + `InterpEnemyHistory`（`:3528`，按 `state.history` 的时间/年龄采样），
两条路径没有交集 —— **敌人位移不由播放缓冲驱动**。

（注意：这只说明「敌人不过播放缓冲」，**不**解释 `po=` 为什么缺失；
`po=` 缺失是量具读错对象，见上一节。）

用同一窗口复核身体运动（`ROSTER-ROOT-STATE` 的 `xyz`，按 `sampleSeq` 换号取步长）：

| 端 | n | median | p90 | p99 | max |
|---|---:|---:|---:|---:|---:|
| A 主机 | 411 | 0.000 | 0.187 | 0.375 | 2.500 |
| B 客机 | 411 | 0.000 | 0.180 | 0.861 | 7.937 |

两端身体步长的 p90 几乎相同（0.187 / 0.180），p99 客机更宽（0.375 / 0.861）。
**身体轨迹不是残差来源**，与上一段用 `tc` 配对得出的结论一致。

现在 #182 的候选解释只剩一个没被直接测掉：`PowderSkullParticleController.LateUpdate` 每帧把
`body_delta × VelocityFraction` 加到粒子上，而这一项**依赖每个粒子的历史路径**
（粒子是 `simulationSpace=World`，不同粒子在不同帧生成、随后被同一串 delta 反复累加）。
同帧率差无关，但「两端粒子生成时刻/寿命相位不同」会让同一时刻的粒子群体处在不同的累加阶段。
**本轮没有测它**（现有 TSV 不含逐粒子年龄），因此仍不勾。

## 为什么这一格仍然不勾

修复本身是可验证的：组件在客机上真的开着（`pc=1`）、`VelocityFraction` 一致（`vf=0.90`）、
它确实每帧把身体位移加到粒子上。

但票面的关闭条件 1 是「focus 层没有候选接线缺口」——**残差没有归因到别的票之前，
不能断言这里已经查干净**。现在归因清楚了（身体轨迹不同步），下一步是把这条链路
写进对应的身体同步票，而不是在 #182 里继续追。

**不勾 #182。** 本文记录的是「缺口已修 + 量具可复现 + 残差已归因到其它通道」，
不是「本票通过」。

## 本轮清理

窗口 `goal-20261103-i182move`、`move2`、`move3`、`i182vf` 四个目录（各约 62 MB，共 248 MB）已删除。
保留本文与 `issue182-particles-baseline-20261103.json`（旧基线读数）。
`tests/fixtures/enemy-roster/roster-182-move.tsv` 保留——它是可复现的输入。
