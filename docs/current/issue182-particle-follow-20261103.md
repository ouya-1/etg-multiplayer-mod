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

## 残差（如实保留，未解决）

逐时刻配对（同一时刻两端各取最近样本，容差 50 ms）：

```
paired n=297  mean Δ = 0.252   sd = 0.469   p5..p95 = [-0.247, 1.265]
```

**客机 pdx 仍比主机低约 0.25，且逐时刻波动 ±0.47，不是恒定偏置。**

已排除的解释：

- 采样率不同 —— 两端 `ROSTER-ROOT-STATE` 的 dt p50 都是 70 ms，p5/p95 都是 10/110 ms。
- 组件没开 —— `pc=1` 在两端都占绝大多数。
- 启动瞬态 —— 已按 `|pdx|>5` 剔除。

尚未排除的：`LateUpdate` 的补偿是**每帧累加** `delta × 0.9`，而两端的帧时间序列不同
（即使采样节奏相同，游戏帧也可以不同）。这个假说可以用「把 pdx 对帧时间积分」来验证，
本轮没做。

## 票面

**不勾 #182。** 票面的关闭条件 1 是「本票 focus 层没有候选接线缺口」，
本轮把一处真实缺口修掉了并有量化改善，但残差 0.25 说明还有未解释的部分。
在残差归因清楚之前不勾，也不把它写成已通过。

## 本轮清理

窗口 `goal-20261103-i182move`、`move2`、`move3` 三个目录各约 54 MB，共 162 MB，已删除。
保留本文与 `issue182-particles-baseline-20261103.json`（旧基线读数）。
`tests/fixtures/enemy-roster/roster-182-move.tsv` 保留——它是可复现的输入。
