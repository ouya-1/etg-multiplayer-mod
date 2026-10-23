# #312 客机副本 `enabled=false` 受击判定（2026-10-24 第二轮）

## 范围

本轮只做一件事：判定「客机弹丸副本在 `Projectile.enabled=false`、`specRigidbody` 保留」这一候选形态下，
**本地受击与伤害是否仍然发生**。产品开关已经存在：`ETGM_REPLICA_NO_PROJECTILE=1`
（`src/EtgMultiplayerProjectiles.cs:1660-1661`）在 `projectile.Start()` 之后于 `1840` 置
`projectile.enabled=false`，而 `specRigidbody` 保持启用。

只改测试侧：近距齐射 6 发、远距 3 发只作 coverage、命中时记录组件状态、显式 `-Candidate enabled-false`
只把开关注入客机进程、只读回执做三态判定。**未改 `src/`、未改碰撞/伤害/权限、未改
`ETGM_REPLICA_VISUAL_ONLY`、未改正式角色配置、未开性能窗、未接线 PerfArms。**

非目标（未做）：远距未命中成因、更多距离/弹种/敌人/房间、性能测量、协程内部细节。

## 一、夹具加固（任务 1）

### 形状

| 项 | 本轮值 |
| --- | --- |
| 近距桶（判据） | 6 发，同一 `(-1,0)` 方向，每 8 帧 1 发，真实 `AIBulletBank` / 真实 prefab |
| 远距桶（仅 coverage） | 3 发 `(-3, y)`，`y in {-0.2,0,+0.2}`，不进入任何判据 |
| 窗口 | 12 s，A/B 屏障结构不变 |
| 观察 | `Projectile.HandleDamage` 只读钩子 + `remoteProjectileIds` 身份 + 真实 `HealthHaver` |
| 命中行 | 增加 `bucket`、`enabled`、`specRigidbodyEnabled`、`active` |
| 候选开关 | `tests/test_replica_hit_native.ps1 -Candidate enabled-false`；runner 只在 B 角色启动时注入 `ETGM_REPLICA_NO_PROJECTILE=1` |
| 回执 | `tests/test_replica_hit_receipt.ps1` 两模式：窗口回执 + 跨臂三态 |

### 两处夹具几何/时序修正（都由上一次窗口的原始日志逼出来）

1. **弹速 8 -> 0.5。** run1：客机首次观测到 6 发近距副本时，它们已在玩家右侧
   （`B/realplay.log`：`REPLICA-HIT remote id=1 ... pos=39.0437126,46.125` … `id=6 ... pos=36.2408,46.125`，
   玩家 `center=35.75,46.125`）。1 unit 的点距在客户端副本出现前就被越过，6 发全 miss。
   0.5 u/s 让同一 1 unit 近距通道需要 2 s 穿越，客户端副本来得及出现在玩家左侧。
2. **瞄准 `PlayerHitBox` 中心，而不是 body 中心。** run2（0.5 u/s、body 中心）近距副本确实在玩家左侧
   （`x=34.82..34.99`）并穿过，但 6 发全 miss，同窗只有 `y=+0.2` 的 far 弹命中。run3 的碰撞体清单给出原因：

   ```text
   REPLICA-HIT player-collider role=B index=0 layer=PlayerCollider center=35.75,46.125 size=14x4
   REPLICA-HIT player-collider role=B index=1 layer=PlayerHitBox   center=35.6875,46.625 size=8x10
   REPLICA-HIT aim-center role=B body=35.75,46.125 hit=35.6875,46.625 source=player-hit-box
   ```

   真正可受伤的盒子比身体中心高 0.5 unit；之前所有 `y=0` 近距弹都从它下方穿过。夹具现在只读地
   取 `PlayerHitBox` 的 `UnitCenter` 作为瞄准点，不移动/缩放任何碰撞体。

> 两者都是测试侧输入，基线臂与候选臂共用同一份夹具、同一距离集合、同一窗口结构。

## 二、三次原生启动（硬上限 3 次内）

| # | 目录 | 配置 | 结果 | 单一、可核对的失败原因 |
| --- | --- | --- | --- | --- |
| 1 | `build/issue312-arm-baseline-20261024-0230` | 基线，speed 8，body 中心 | `nearHits=0`，`farHits=1` | 客机首次观测时近距副本已在玩家右侧（`B/realplay.log` 的 `remote id=1..6` 位置 x=36.24..39.04，玩家 35.75） |
| 2 | `build/issue312-arm-baseline-20261024-0235` | 基线，speed 0.5，body 中心 | `nearHits=0`，`farHits=1` | 可受伤的 `PlayerHitBox` 中心比 body 高 0.5，`y=0` 近距弹从下方穿过（run3 的碰撞体清单） |
| 3 | `build/issue312-arm-baseline-20261024-0240` | 基线，speed 0.5，`PlayerHitBox` 中心 | **`nearHits=2`**，`farHits=2`，`damageObserved=true`，`1000 -> 1.5` | —— **有效基线** |

三次都不是同一配置的盲重跑：每次先给出上表右列的唯一原因，再改一处夹具输入。

补充：run1、run2 的 wrapper 在回执脚本阶段还各暴露一个 PowerShell 脚本 bug（run1 多行续行缺
行尾 `+`；run2 把 `if` 当表达式写在 `()` 里）。两者都已修复并用同一窗口离线复核，**没有为脚本 bug
另开窗口**。

## 三、run3 基线关键数字

- 主机：`created=9`、`nearCreated=6`、`farCreated=3`、`hostWorldIds=[1..9]`；
  prefab `8x8_enemy_projectile_dark`，`collidesPlayer=true`，`damage=0.5`，夹具速度 `0.5`。
- 客机：`remoteWorldIds=[1..9]`，`expectedWorldIds=[1..9]`；`nearWorldIds=[1..6]`、`farWorldIds=[7..9]`。
- 命中事件（`bucket` 来自主机写出的 worldId->bucket 表）：

| worldId | bucket | frame | 命中时 health | enabled | specRigidbody |
| --- | --- | --- | --- | --- | --- |
| 1 | near | 2620 | 1000.0 | true | true |
| 3 | near | 2868 | 3.0 | true | true |
| 7 | far（y=-0.2） | 3487 | 2.5 | true | true |
| 8 | far（y=0） | 3731 | 2.0 | true | true |

- `nearHitEvents=2`（>=1）、`farHitEvents=2`（coverage）、`remoteHitEvents=4`、`allHitEvents=4`、
  `damageObserved=true`、`healthBefore=1000.0 -> healthAfter=1.5`、`hitIdsInRemote=true`。
- 基线开关状态：两端 `player.log` 均 **0 条** `REPLICA-AUDIT`（没有 `ETGM_REPLICA_NO_PROJECTILE`），
  `hitProjectileDisabledEvents=0`、`hitSpecRigidbodyEnabledEvents=4`。这正是基线应有的形状。
- 记录器：`ALLOC-RECORDER role=host|client mode=heavy ... heavy=enabled ... gapRing=1`；
  回执 `rows=11`、`calls=29`、`gap=15`、host/client `projectileMs` 存储行最大值都是 0.0
  （heavy 只存 top 帧，不是分位数；本轮不据此做性能判断）。
- **1000 -> 1.5 只证明“真实 HealthHaver 确实下降”**，不反推伤害量；游戏在首次受伤后会钳回正常上限，
  且本窗口里 1000->3 的一步是钳位/护甲行为，不是弹丸伤害。

## 四、判定（三态）

- 基线臂：**成立**（近距桶 2 >= 1、`damageObserved=true`、真实血量下降、worldId 属于
  `remoteProjectileIds`）。
- 候选臂：**未运行**。3 次启动硬上限被两次夹具缺陷基线用尽；没有 `ETGM_REPLICA_NO_PROJECTILE` 窗口，
  开关从未被观测，`REPLICA-AUDIT noProjectile=1` 行不存在。
- 本轮判定：**UNVERIFIABLE(engine-semantics)**。缺项写清：
  1. 候选臂未执行（缺少 `-Candidate enabled-false` 的 A/B 窗口）；
  2. 没有客机 `REPLICA-AUDIT noProjectile=1` 生效证据；
  3. 没有候选臂的 `nearHitEvents / damageObserved / healthBefore->After`。

  这不是 PASS，也不是 FAIL(hit-regression)；没有为了让性能假设成立而放宽判据。
- 若候选臂将来出现“有命中但伤害路径与基线不同”，回执会记 `DIFF(damage-path)`（本轮回执已实现该分支，未触发）。

## 五、必须回答的两句

1. **arm C 的受击前提目前是「未验证」。** 基线近距受击已成立，但候选形态
   （`Projectile.enabled=false`、`specRigidbody` 保留）一次也没有在本轮窗口里运行过。
   任何“已成立”或“已否证”的写法都不符合本轮证据。
2. **不值得为它再开性能窗。** 本轮窗口使用的是一枚普通 `Projectile` prefab
   （`8x8_enemy_projectile_dark`），不是 `override Update` 的子类副本
   （mechRocket / RobotechProjectile 一类）；#312 现有记录里这类子类副本也只有代码级引用，
   没有窗口内出现次数或驻留帧统计。按票面自己的重界定，`ETGM_REPLICA_NO_PROJECTILE` 的剩余收益
   只在子类副本上，且上限受窗口内此类副本数量约束，预期远小于 10%。
   因此性能方向建议按 **`NOT_DETECTABLE(subclass-replica-only, below-MDE)`** 收口，不再排期性能窗。
   若票面仍要求补完“候选受击”语义，则下一步是**一次**受击窗口（不是性能窗）：
   `tests/test_replica_hit_native.ps1 -Candidate enabled-false`，基线数字已由 run3 提供。

## 六、离线门

| 门 | 结果 | 证据 |
| --- | --- | --- |
| 本夹具 options | `REPLICA-HIT-OPTIONS PASS checks=52`，`exit 0` | `gates/options.txt` |
| compile-only | `exit 0`，末行 `COMPILE-ONLY NOT-LAUNCHED` | `gates/compile-gate.txt` |
| 旧 arena 合同 | `FAIL_CONTRACT checks=154 failed=3` | `gates/arena-old-summary.txt` |

旧 arena 的 3 个失败里，两个内部断言是 `runner-arena-wrong-instance-rejected`、
`runner-arena-argument-gated`：它们比较的是**旧 runner 门形状**，上一轮 #312 记录同样失败，
**非本轮引入**；未修改该无关合同。产品 DLL 未重编、未部署（哈希 `3A77179C...97A0`，HEAD `2ade0fa`）。

## 七、未覆盖 / 限制

- **候选臂完全未观测**，enabled=false 的引擎语义仍是未知项；这是本轮最大缺口。
- 近距 6 发只有 2 发命中；其余 4 发未命中原因未查（i-frame、护甲、单发碰撞异常均未排除），
  按本轮非目标不追。远距 3 发也只有 2 发命中，同样只作 coverage。
- 没有做持续/多房间/多敌人/多弹种；一只 `BulletMan`、9 发、12 s 窗口。
- 没有性能测量；heavy 记录器只存 top 帧，`projectileMs` 最大值 0.0 不是总体分位数。
- 没有子类副本样本（mechRocket / RobotechProjectile），因此性能收益无法在本轮量化。
- Unity Analytics `ArchivedEvents/config/values` 轮转触发存档审计 3 项失败；`formalChanged` 为空，
  **不把整窗记成 FAIL_NATIVE**，按排除项处理。

## 八、清理

- 清理前 `build`：见 `build/issue312-enabled-false-20261024/gates/cleanup-result.json` 的 before/after 字节。
- 删除：`build/issue312-arm-baseline-20261024-0230/0235/0240` 三个运行副本、
  `build/issue312-compile-20261024-gate{,2,3}`、`build/issue312-compile-final-20261024`、
  `build/issue312-arena-gate-20261024` 以及本轮临时 helper。
- 保留：`build/issue312-enabled-false-20261024/`（轻量证据）、`build/EtgMultiplayerMod.dll`（未部署）。
- 未触碰 `.codegraph`、正式插件、游戏资源、存档、正式角色配置。

## 九、关键文件

- 夹具：`tests/RealPlayReplicaHitInstance.cs`、`tests/projectile-instances/replica-hit-regression.json`
- 入口：`tests/test_replica_hit_native.ps1`（`-Candidate enabled-false`）、`tests/run_real_play_probe.ps1`（`-ReplicaNoProjectileClient`）
- 回执：`tests/test_replica_hit_receipt.ps1`（窗口回执 + 跨臂三态）
- 离线门：`tests/test_replica_hit_options.ps1`
- 证据：`build/issue312-enabled-false-20261024/`
