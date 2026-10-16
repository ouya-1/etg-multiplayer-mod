# 业务决定（2026-10-17）—— #36 / #37 / #41

**来源**：用户本轮给定，逐条执行。本文件是该决定的落盘副本，供后续会话按此判定。

## 总则

- 不改「通过」语义以外的产品代码。
- **不关票，不自动恢复成通过。**
- 每条决定只在其票范围内生效，不得顺延到别的票。

---

## #36 —— 批准诊断计数

**批准**：在夹具**真正生成弹体**处记 `instanceSelfSpawned`，与网络 `total` **并列写入证据**。
**该计数不得写入通过判据。**

下一轮**只解释 0/5**：

| 条件 | 判定 |
| --- | --- |
| `selfSpawned=0` | `FAIL_HARNESS`，**不得称产品缺陷** |
| `selfSpawned>0 且 <5` | 夹具少射，**不作产品结论** |
| `selfSpawned>=5 且 total=0` | `FAIL_PRODUCT` |
| `selfSpawned>=5 且 total 达到期望` | 才按原关闭条件继续 |

**禁止**：给该夹具加玩家枪 `forceFire`；改走玩家 `BulletScriptSelector`；降级为只验收离线三角。

---

## #37 —— 批准改夹具判据，不改产品

- **`ended`** 改为：6 发的 `OnDestruction` 都写了**非 0 的 `endedAt`**。
  `terminations` 为空**不算失败**。
- **`unbound`** 改为：玩家弹没有 `0x77` / `localPlayerShots` 标识，**或**被敌方 `hostProjectileIds` 抢认领。
  **禁止**再因 `worldId==0` 按帧累加。

**不动**：运动段判据。
**不阻断**：`rowsDropped`。
**禁止**：改成 AI BulletScript 产线；把 `ended`/`unbound` **移出**关闭条件。

**跑法**：改完**只重跑 Motion**。
- 若 `endedAt` 与 `0x77` 已满足 → 据实判**通过**；
- 若不满足 → 再报**产品失败**。
- **Motion 未过不要跑 Performance。**

---

## #41 —— 继续只查夹具为什么没创建

**禁止**：另开同步票；换验收载体。
**验收载体仍是 `Yari` id 16 的原版 `RobotechProjectile`。**
`Comm4nd0` 只允许跑**一次对照**；只有"它能创建、`Yari` 不能"时，停下来写证据，
**不得**把载体改成 `Comm4nd0`。

**允许**夹具保留 `ClearCooldowns`、`ClearReloadData` 和跨帧脉冲，
但**不得**再把它们写成根因，**不得**只重复这两项实验。

**下一轮必须留下**：
1. Gun 射击函数是否进入；
2. 运行时 projectile prefab 是否为空；
3. 弹夹是否被扣。

**判据调整**：`PeakTrailBones>0` 不是关闭条件；
`sprite`/`material` 为空，只要 **prefab 引用存在**且后续锁定/反曲线成立，**就不失败**。

`created` 仍为 0 时，后面的锁定、直飞、反曲线**都记未覆盖**，
**不要**判产品同步失败。

---

## 本轮已派出的执行者

| 票 | worktree | 内容 |
| --- | --- | --- |
| #36 + #37 | `etgm-fix36-37` | `instanceSelfSpawned` 计数；`ended`/`unbound` 判据改写（仅夹具） |
| #41 | `etgm-fix41` | 只读插桩：gun 射击函数进入 / prefab 是否为空 / 弹夹是否被扣；放宽 trailBones 与 sprite 判据 |

三条均为**夹具/测试改动，不改产品**。
