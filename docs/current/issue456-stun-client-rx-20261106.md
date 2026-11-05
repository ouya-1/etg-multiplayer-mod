# #456 R1 原生窗口（续）：主机读到环、客机收到 269 包但无一条建环（2026-11-06）

承接 `issue456-stun-host-window-20261106.md`。窗口 `roster456-fp4` 与诊断窗
`roster456-diag`（诊断代码为 TEMP，未提交、跑完还原）。

**票面不动，仍是 2/4。**

## 一、`-FullRun` 模式错误的更正（上一轮已定案，这里只补一句）

roster 调用点在 `tests/RealPlayFloorProgressionInstance.cs:2184`，只由 `-FloorProgression`
打开。本次三窗都用 `-FloorProgression -ProgressionFloors 2 -ProgressionSeconds 300`，
`ROSTER-GATE requested=1` 两端都出，路径与角色全对。**环境变量从来没有问题。**

## 二、主机侧：产品自己读到了环（这是新证据，比夹具读数强）

在 `EtgMultiplayerEnemyStatus.ReadEnemyStatus` 里临时加了一行
（`ExtantStunVfxField.GetValue` 的返回值，TEMP-DIAG，未提交）：

```
ETGM-STUN-DIAG actor=GunNut(Clone) spec=1 field=ok vfx=1     ← 出现在 stun 窗口内
ETGM-STUN-DIAG actor=BulletMan(Clone) spec=1 field=ok vfx=0
```

- `field=ok`：`AccessTools.Field(typeof(BehaviorSpeculator), "m_extantStunVFX")` 解析成功
  （离线反射也验过：`field=tk2dSpriteAnimator`）。
- `vfx=1` 共 270 行，全部落在 stun 那 6 秒里。

所以**产品这一侧真的看到了原生星环**，不是夹具自己读到了而产品瞎了。

## 三、客机侧：收到 269 个状态包，一条都没建环

两端同一窗口的计数器（产品自己的 `DescribeEnemyStatus`）：

```
主机 A  enemyStatus[sent=269:chg=269:got=0:applied=0:cleared=0:sync=0:...]
客机 B  enemyStatus[sent=0:chg=0:got=269:applied=0:cleared=0:sync=163:
                    miss=0:fail=0:defer=106:deferOk=0:deferGone=60:pending=46:
                    flashNative=0:flashLocal=81:flashDone=81]
```

逐项读：

| 字段 | 值 | 含义 |
|---|---|---|
| `sent/chg` | 269/269 | 主机检测到 269 次状态变化，全部发出 |
| `got` | 269 | 客机一个不少地收到 |
| `sync` | 163 | 163 条走到 `ApplyEnemyStatusToActor` → `SyncEnemyStatusVfx` |
| `defer` | 106 | 106 条因「本端没有这个 id」进了待定队列 |
| `deferOk` | **0** | 待定记录**一条都没有被应用过** |
| `deferGone/pending` | 60/46 | 60 条过期丢弃，46 条仍悬着 |

`269 = 163 + 106`，两个分支正好分完。

**`deferOk=0` 本身是一个独立缺陷候选**：`ApplyPendingEnemyStatus` 只在
`EtgMultiplayerMod.cs:2820` 建镜像时调用，而待定记录只活 6 秒
（`EnemyStatusPendingSeconds=6f`）。客机上大量 id 的定义比状态晚到，等定义到的时候
记录已经过期。`pending=46` 是窗口末尾仍在等的那批。

## 四、`roster456-diag2`/`diag3` 的追加结果：客机确实建出了环

窗口 `diag2`（诊断 `ETGM-STUN-RX`，只在 `(flags & 0x20) != 0` 时打印）：

```
ETGM-STUN-RX id=60 actor=EtgmEnemy_60 flags=32 have=0
```

`flags=32` 就是 0x20：**客机收到了眩晕位**，`have=0` 表示那一刻手上没有环，于是进了建环分支。
整窗只有这一条，因为主机只在 `flags` 变化时发包，0x20 只发一次。

窗口 `diag3`（换了正确的量具，见下）客机侧第一次读到环：

```
B  59.13 ROSTER-STUN-VFX who=product role=B id=60 state=up   at=176.59,24.56
   65.11 ROSTER-STUN-VFX who=product role=B id=60 state=down
A  69.76 ROSTER-STUN-VFX who=host      idx=0 state=up   at=176.59,24.88
   75.76 ROSTER-STUN-VFX who=host      idx=0 state=down
```

**量具修正**：产品在客机建的环是 `enemyStatusVfxByEntity[id].stunVfx`
（`EtgMultiplayerEnemyStatus.cs:578` 的 `PlayEffectOnActor("Global VFX/VFX_Stun")`），
**不是**原生 `m_extantStunVFX` —— 那个字段只在权威端有值。第一版夹具读原生字段，
客机侧永远读到 null；这是**夹具错位**，不是产品缺陷。改成读产品自己的表之后立刻读到了。

位置差：两处 x 同为 `176.59`，y 差 **0.32**（`24.56` vs `24.88`）。
两端时钟起点不同，`ROSTER begin` 的 `tc` 相差 16ms（`356506859` vs `356506843`），
所以这两个观测点是可比的；本轮补了 `tc` 输出，下一窗给精确差值。

## 五、K1/K2 的界定（`deferOk=0`）

`deferOk=0` 是一个**独立现象**：`ApplyPendingEnemyStatus` 只在 `EtgMultiplayerMod.cs:2820`
建镜像时调用，而待定记录只活 6 秒（`EnemyStatusPendingSeconds=6f`）。客机上大量 id 的
定义比状态晚到，等定义到的时候记录已经过期。`pending=46` 是窗口末尾仍在等的那批。

**本轮不把它写进票面当缺陷**：它和星环是两条路径（`defer` 那 106 条从未走到
`SyncEnemyStatusVfx`），而星环这一条已经实测走通了。若要单独追，应另开票。

## 七、R1 还差的那一条：真实命中

R1 写的是「主机正常用 **Gun539**（= `Boxing_Glove_Gun`，`PickupObjectId==539`）未达
0.5 秒档命中普通 GunNut」。本轮之前所有窗口用的都是**直接调 `Stun(6,true)`**，
不是枪击，所以即使客机侧读到了环，R1 也**不能勾**。

为此在 roster 里加了 `stungun=<id>` 路径：装备该枪 → 用原生 `CombatTick` 走过去开火 →
直到这一具的 `m_extantStunVFX` 非空就停火。概率（`StunApplyChance=.3`）、伤害（12）、
时长（3s）全部由原生 `Projectile.AppliesStun` 决定，夹具不掷骰、不改参数。
窗口 `roster456-gun` 正在跑。

## 五、本轮不能声称的

- R1 的「两端核同归属、数量、默认资源/循环、附着/高度及顶部位置」：**客机侧仍无读数**。
- R1 的「Gun539 未达 0.5 秒档真实命中」：本轮仍是直接调 `Stun(6, true)`，不是枪击。
- R2：一个分支都没跑。
- 「产品有缺陷」：目前只有「客机没建环」这一个现象，**归因未定**，不写进票面。

## 六、清理

`build/roster456-fp`/`fp2`/`fp3`/`fp4`/`gate`/`stun` 六窗共约 1.2 GB 已删；
保留 `build/keep-evidence/` 下四份日志（fp4 的两端 realplay + 两端 etgm）
与活跃诊断窗 `roster456-diag`/`diag2`。诊断代码是 TEMP，落票前必须还原。
