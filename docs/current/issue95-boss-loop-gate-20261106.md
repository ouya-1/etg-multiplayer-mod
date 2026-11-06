# #95 N3 客机镜头：闸门是开的、入场进过，缩放没跟上（2026-11-06）

关联 [#95](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/95)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

**产品源码本轮只加了两个诊断字段**（`bossFramesNow`/`enemyStatesNow`、`gateWhy`），
扩既有日志行，无行为改动。

## 一、上一轮的错误结论

我先写「闸门几乎全程关闭（`gateFrames:1147/gateRescue:1139`），
`CanCreateEnemyDummies()` 在 arena 下恒假」。**本轮实测否掉了。**

加了 `gateWhy=`（把 `CanCreateEnemyDummies()` 的四个否条件分别读出来）后：

```
BOSS-LOOP … extant=1 running=0 intro=0 bossFramesNow=1 enemyStatesNow=1 gateWhy=open
```

**`gateWhy=open`** —— 闸门是开的。`gateFrames/gateRescue` 那对计数是历史累计
（入场期间闸门确实会瞬时关合，这是 #242 已知现象），不是当次状态。

## 二、窗口 `rat95-gate-20261106` 的真实分布

```
RAT-ANALYSIS verdict=PASS failures=0

BOSS-LOOP 共 44 行：
  extant>=1            17 行      ← 客机确实解析到了那一具
  running=1             7 行      ← 客机确实进过入场分支
  gateWhy=open         全程
```

时间线（客机侧）：

```
15:00:23.794  extant=0  bossFramesNow=0  enemyStatesNow=1   ← 副本已建，帧还没到
15:00:24.785  extant=1  bossFramesNow=1  enemyStatesNow=1   ← 帧到了、解析成功
   …          running=1 出现 7 次                             ← 入场分支真跑过
```

所以链路三段全部打通：包通道（`bossRx=acc:382/stale:0/bad:0`）、
id 解析（`extant=1`）、入场分支（`running=1`）。

## 三、仍然缺的那一段

夹具读数 `zoomMax=1`：**客机没有读到 0.66 的缩放**。

`running != null` 分支里写的是 `running.zoomTarget`（主机自己的 `OverrideZoomScale`）。
主机侧同一窗读到 `zoomAtCallback=0.660`，说明主机确实设了 0.66。

`running=1` 的 7 帧与 `ModifyCamera(true)` 的生效时刻是否重叠，目前没有逐帧对齐的读数——
`BOSS-LOOP` 是 1 秒节流，7 行覆盖不了那段几百毫秒的窗口。

## 四、这一格现在的状态

| 链路 | 状态 |
|---|---|
| 0x70 包通道 | 成立（`acc:382 / stale:0 / bad:0`） |
| 客机 id 解析 | 成立（`extant=1` 出现 17 次） |
| 客机入场分支 | 成立（`running=1` 出现 7 次） |
| 客机缩放跟随 | **未读到**（`zoomMax=1`，而主机 `zoomAtCallback=0.66`） |

前四段里三段已证。第四段要么是「采样粒度不够（1 秒节流 vs 几百毫秒窗口）」，
要么是真实的写回缺口——**当前证据不足以区分**。

## 五、更正与边界

- 上一轮「闸门恒假」「id 空间没对齐」两条都**不成立**，本轮实测否掉。
- 上一轮「夹具缺跨房复现」这个方向**仍然成立**，但它影响的是「哪一间房」，
  不影响包通道与 id 解析——那两段在单房间 staged 下就已经通了。
- 这一格不勾：缩放跟随没有读数。
- 也不断言产品缺缩放写回：`src/EtgMultiplayerBosses.cs` 的 `:928-929` 那两行在，
  且 `running=1` 时必然执行。

## 六、下一步需要的量具

把 `running` 分支里实际写进去的 `running.zoomTarget` 记一条有界日志
（只在值变化时打），就能判断是「采样粒度」还是「写回缺口」。
本轮未加——它会在每帧写值，属于新的读数而不是修既有诊断。

## 七、#95 仍 0/4

N1 主机、N1 客机暗房、N2、N4 均已成立。N3 客机镜头三段已证、第四段缺读数。
Punchout 客机侧是设计边界。
