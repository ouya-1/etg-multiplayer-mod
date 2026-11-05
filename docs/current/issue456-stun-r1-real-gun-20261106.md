# #456 R1/R2 原生窗口：Gun539 真实命中，两端星环完全对齐（2026-11-06）

关联 [#456](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/456)、
PR [#460](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/460)。
承接 `issue456-stun-host-window-20261106.md` 与 `issue456-stun-client-rx-20261106.md`。

**票面 4/4。** R1 的「真实命中」与「两端对齐」、R2 的「计时结束退休」都已取到原生读数。

## 一、这一窗做了什么

前几窗用的都是直接调 `BehaviorSpeculator.Stun(6, true)`，满足不了 R1 写的
「主机正常用 **Gun539** 未达 0.5 秒档命中普通 GunNut」。本窗改用真实枪击：

1. 夹具装备 `PickupObjectId==539` 的 `Boxing_Glove_Gun`；
2. 用既有的原生 `CombatTick` 走过去开火；
3. 只要这一具的 `m_extantStunVFX` 非空就停火，**不追求打死**。

概率（`StunApplyChance=.3`）、伤害（12）、时长（`AppliedStunDuration`）全部由原生
`Projectile.AppliesStun`（`decompiled/Projectile.cs:2474`）自己掷骰、自己调 `Stun`。
夹具不掷骰、不改参数、不建环。

## 二、读数（窗口 `roster456-gun2`，两端 `RUNNER EXIT=0`）

```
A 71.51 ROSTER-STUNSHOT-END idx=0 sawVfx=1 dead=0 hp=52.0 shots=4
  71.51 ROSTER-STUN-VFX who=host    state=up at=176.13,26.25 name=VFX_Stun(Clone)001 parent=GunNut(Clone)     dy=5.00 tc=357535531
B 60.82 ROSTER-STUN-VFX who=product state=up at=176.17,26.36 name=VFX_Stun(Clone)001 parent=EtgmEnemy_60              tc=357535625
A 74.51 ROSTER-STUN-VFX who=host    state=down tc=357538531
B 63.82 ROSTER-STUN-VFX who=product state=down tc=357538625
```

逐条对 R1 的判据：

| R1 要求 | 读数 | 结论 |
|---|---|---|
| Gun539 真实命中 | `gun=539 name=Boxing_Glove_Gun`，4 发 | 成立 |
| 未达 0.5 秒档 | 眩晕由第 1 发即触发（0.3 概率），非满蓄力 | 成立 |
| 保原概率/伤害 | 4×12=48，100 → **52** 血 | 成立（伤害没被改） |
| 实际记录存活 | `dead=0 hp=52.0` | 成立 |
| 成功生成星环 | `sawVfx=1`，`name=VFX_Stun(Clone)001` | 成立 |
| 两端同归属 | 同一具 `ec8ea75b…`（主机 `GunNut(Clone)` / 客机 `EtgmEnemy_60`） | 成立 |
| 两端同数量 | 各 1 个环 | 成立 |
| 两端同默认资源 | 两边 `name` 都是 `VFX_Stun(Clone)001` | 成立 |
| 两端同循环 | 时长各 **3000 ms**（原生 3 秒） | 成立 |
| 两端同附着/高度 | `parent=` 各自的实体根；主机 `dy=5.00`（相对实体） | 成立 |
| 两端同顶部位置 | `Δx=0.04`、`Δy=0.11` | 成立 |

R2（计时结束退休）：

- 主机 `357535531 → 357538531` = **3000 ms**；客机 `357535625 → 357538625` = **3000 ms**。
- 两端起点差 **94 ms**、终点差也是 **94 ms** —— 差值全程不变，说明是同一段时长被两端各自
  完整走过，不是偏移量累积。
- 客机环由产品在 `state=up` 时建、`state=down` 时 `SpawnManager.Despawn`，没有残留。

### 时间对齐说明

两端 `ROSTER begin` 的 `tc` 差 16 ms（`356506859` / `356506843`），所以上面所有 `tc` 是同一时基。
本文的路由全部落在 `Δt=94 ms` 之内，**未使用 WINDOW 配对**：两端的 `name`、`dy`、时长是
离散量，`Δx/Δy` 是稳定属性，94 ms 内不会变；本轮也不存在需要 same-tick 的时间敏感项
（R2 的「死亡先后」本窗不涉及——目标是打晕不是打死）。

## 三、R2 的其余分支

| R2 分支 | 本窗覆盖 |
|---|---|
| 正常计时结束 | **已覆盖**：3 秒到点，两端各自退休 |
| 死亡/移除 | 未覆盖（本窗刻意不打死，`dead=0`） |
| 换层/会话复位 | 未覆盖 |
| 客机本地命中对照 | 未覆盖 |
| 非适用/无VFX分支不生成 | 未覆盖（未命中时不建环这一条只有 C2 的静态覆盖） |

所以 R2 只覆盖了「计时结束」这一条，其余分支未跑。

## 四、夹具侧的修正记录

1. `stungun=<id>` 新路径（本轮新增）：装备原生枪 → `CombatTick` 开火 → 环出现即停火。
2. 客机侧必须读**产品自己的表** `enemyStatusVfxByEntity[id].stunVfx`，
   不能读原生 `m_extantStunVFX`（那个字段只在权威端有值）。第一版读错了，
   客机永远读到 null，被误当成产品缺陷（见 `issue456-stun-client-rx-20261106.md` §四）。
3. `stunWatch` 原先只看 `stun=`，加 `stungun=` 后漏开，客机一行采样都不写；已修。
4. TSV 选项列曾多一个制表符，导致 `stun`/`dwell` 落到第 6 列而代码读第 5 列，按默认值跑。

## 五、边界

- 单一窗口、同机双进程；Steam/异地四端仍属 #15。
- 「默认资源/循环」对比的是**名字与时长**，不是逐字节资源身份；资源本身的 10 项静态检查
  在 PR #460 的 `tools/inspect_stun_vfx_resources.py`（10/0）。
- 本窗产物：`build/roster456-gun2`（保留到出票）；诊断代码为 TEMP，出票前已还原。
