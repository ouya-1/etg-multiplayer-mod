# #432 R1 原生窗口：722 绿火弹命中后客机点亮绿火、两股余数独立推进（2026-11-06）

关联 [#432](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/432)、PR #424 族。
分支 `fix/432-green-fire`，候选 `a74dace4`，协议 155。

## 一、入口分两路，本窗走的是"直接 722"那一路

票面 R1 写的是「正常草叉337协同→722火弹命中」。原生确实有这条链：
`TransformGunSynergyProcessor`（在 336 上，`SynergyToCheck=337 PITCHPERFECT`、
`SynergyGunId=722`）在 `HasActiveBonusSynergy` 成立时 `TransformToTargetGun(722)`。

**这条协同比夹具做不出来**：原生 `AdvancedSynergyDatabase.RebuildSynergies` 每次按
`PlayerHasPickup` 重列 `ActiveExtraSynergies`，夹具手动加进 `ActiveCustomSynergies` 的
337 会被下一次 `RecalculateStats` 清掉。两窗实测（`green432-r2`、`r3`）5 秒等待后
`CurrentGun` 仍是 `336 Pitchfork`，`green=0`。

所以本窗改用 `greenfire=direct`：**直接装备 722**（`Pitchfork_Synergy`），
绕开协同入口，只回答「绿火这一路通不通」。这不是自造演出——722 是原生枪，
它自己的弹体带 inline `fireEffect`。

**静态佐证**（UnityPy 直读 722 的弹体）：

```
inline fireEffect keys: [AffectsEnemies, AffectsPlayers, AppliesDeathTint, AppliesOutlineTint,
                         AppliesTint, DamagePerSecondToEnemies, DeathTintColor, FlameVfx, ...]
IsGreenFire: 1
```

## 二、读数（窗口 `green432-d2`）

主机侧 `ROSTER-GREENSHOT`：

```
71.82 BEGIN    gun336=722 current=722 synergy=1 actorHp=100.0
71.82 TRANSFORM gun=722 name=Pitchfork_Synergy
77.71 END      green=0 dead=1 hp=0.0 shots=20
```

主机侧 `green=0` **是产品设计，不是缺陷**：`SyncEnemyStatusVfx`（建绿火位与火苗）只在
接收端走 `ApplyEnemyStatusToActor` 时被调用，权威端本来就有原生绿火，不需要自建。

客机侧（`statusCrystalClient` 那套表对应的 `enemyStatusVfxByEntity`）：

```
54.78  red=False green=False greenEmber=0        greenFlame=0        redEmber=0 redFlame=0
60.70  red=False green=True  greenEmber=0.258702 greenFlame=0.1897148 redEmber=0 redFlame=0
60.71  red=False green=True  greenEmber=0.525867 greenFlame=0.3856358 redEmber=0 redFlame=0
60.72  red=False green=True  greenEmber=0.757179 greenFlame=0.5552646 redEmber=0 redFlame=0
60.73  red=False green=True  greenEmber=0.259385 greenFlame=0.923549  redEmber=0 redFlame=0
```

- `green=True` 是产品按原生 `GetEffect("green_fire")` 得到的位（`EtgMultiplayerEnemyStatus.cs:161`），
  不是夹具猜的。
- `greenEmber` 与 `greenFlame` 两个余数**各自独立推进**（0.258→0.525→0.757→0.018 与
  0.189→0.385→0.555→0.746→0.923），符合 S2 写的"分别用独立余数驱动两股火苗"。
- `redEmber=0 redFlame=0`：纯绿时红火不动，**不互斥、不共用余数**。
- 整窗 `red=True` 出现 **0 次**，与 722 弹体只有 `IsGreenFire:1` 的静态事实一致。
- 共 593 条 `green=True` 采样。

## 二·补、`green432-d3`/`d4`：命中即停火，绿火起来之后两端一直同步

`d3` 把开火改成「这一具身上出现原生 `GetEffect("green_fire")` 就停」，结果 `shots=1`、
`hp=95.9`、`dead=0`（目标活着）。`d4` 加了主机侧原生 effect 的量具：

```
A 66.02 ROSTER-GREEN-HOST idx=0 none          hp=100.0 tc=361866234
A 78.15 ROSTER-GREEN-HOST idx=0 present green=1 hp=95.9 tc=361878359
B 91.03 ROSTER-GREEN  red=False green=True greenEmber=0.477 greenFlame=0.617 redEmber=0 redFlame=0
```

主机侧 `present green=1` 从命中一直持续到窗口结束，**客机 `green=True` 与它同步**——
所以两窗看到的"客机绿火不灭"不是产品缺陷，是主机端的原生 effect 本身还在
（`ROSTER end` 时 `killed=0`，目标活着，effect 跟着目标一起被清走）。

**"自然结束"仍未观测到**：整窗里主机的原生 effect 就没结束过，所以没有可以对照的终点。

## 三、这一窗没覆盖的

- **自然结束**：`d2` 打死了目标（绿火跟着目标没了），`d3`/`d4` 改成命中即停火后，
  主机端的原生 effect 在整窗里**始终没结束**，所以「绿火自己烧完之后客机停止」**仍未读到**。
- **红绿共存**（R2）：本窗只有纯绿，`red=True` 一次都没出现，R2 未跑。
- **协同入口**：`336+337→722` 那条原生链**没有打通**，两窗实测都没变身。这不等于产品有缺陷——
  夹具没有真的让玩家"同时持有触发协同的两把枪"，`RebuildSynergies` 按 `PlayerHasPickup`
  重列时得不到 337。R1 里"协同"这四个字的覆盖**因此不成立**。

## 四、边界

- 单一窗口、同机双进程；Steam/异地四端属 #15。
- 协议 155 的双端联通本窗走到了（`got` 有值、客机读到了位），但**拒混连**未验证。
- 绿火的实际像素/粒子外观没有截图比对，本窗只读产品自己的位与余数计数。

窗口产物 `build/green432-d2` 保留到出票。
